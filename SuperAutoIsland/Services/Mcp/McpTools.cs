using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Automation;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared;
using Microsoft.Extensions.DependencyInjection;
using SuperAutoIsland.Enums;
using SuperAutoIsland.Interface.Metadata;
using SuperAutoIsland.Interface.Services.Automations;
using SuperAutoIsland.Models;
using SuperAutoIsland.Shared;
using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Services.Mcp;

/// <summary>
///     内置 MCP 工具集。
/// </summary>
public static class McpTools
{
    private static readonly SemaphoreSlim RunLock = new(1, 1);

    /// <summary>sai_run_js 单次回传的日志条数；更多日志用 sai_get_logs 按 offset 拉取。</summary>
    private const int LogsPerPage = 200;

    /// <summary>sai_get_logs 单页上限。</summary>
    private const int MaxLogsPerPage = 1000;

    /// <summary>最近几次运行的日志（增量拉取用）。</summary>
    private static readonly RunLogStore RunLogs = new();

    /// <summary>元素设置 schema 缓存（key: kind:id），避免每次调用都重新反射。</summary>
    private static readonly ConcurrentDictionary<string, JsonObject> ElementInfoCache = new(StringComparer.Ordinal);

    /// <summary>
    ///     构造全部工具。
    /// </summary>
    public static IEnumerable<McpTool> Build(McpToolContext context)
    {
        yield return new McpTool(
            "sai_status",
            "查看 SuperAutoIsland / ClassIsland 的运行状态：插件版本、服务器地址、行动/触发器/规则/积木数量。",
            Schema(new JsonObject()),
            (_, _) => Task.FromResult(Status(context)));

        yield return new McpTool(
            "sai_list_elements",
            "列出自动化元素。kind 取 action（行动）、trigger（触发器）、rule（规则）、block（SAI 积木）。可用 query 按 id/名称做不区分大小写的过滤。" +
            "这些元素都是插件在代码里注册的零件（行动/触发器用特性 + DI 注册，规则进注册表），不是用户创建的对象；用户在 ClassIsland 自动化编辑界面里编辑的是「工作流」（规则集：触发器 + 条件 + 行动项的组合），本服务器只负责查询/单跑零件，不读写用户的工作流。" +
            "选能力时优先列 block：SAI 积木封装了 ClassIsland 的行动/规则/数据，带 description；block 里没有时再列 action/rule。kind=trigger 只是供用户选择要挂到自动化上的触发器，不修改 ClassIsland 的自动化档案。",
            Schema(new JsonObject
            {
                ["kind"] = Prop("string", "元素类型", Choices("action", "trigger", "rule", "block")),
                ["query"] = Prop("string", "按 id 或名称过滤的关键字（可省略）"),
                ["limit"] = Prop("integer", "最多返回多少条，默认 100，上限 1000")
            }),
            async (args, _) =>
            {
                var kind = args?["kind"]?.GetValue<string>() ?? "action";
                var query = args?["query"]?.GetValue<string>();
                var limit = Math.Clamp(args?["limit"]?.GetValue<int>() ?? 100, 1, 1000);
                return await ListElementsAsync(kind, query, limit);
            });

        yield return new McpTool(
            "sai_element_info",
            "查看一个自动化元素的设置 schema（属性名、类型、默认值、枚举取值、集合元素类型）；kind=block 时返回 SAI 积木的字段定义（输入名、类型、check、shadow 块类型、默认选项）以及 blockKind/tooltip/description/dataOutput。" +
            "注意：被查的行动/触发器/规则都是插件在代码里注册的零件，不是用户创建的对象；用户在 ClassIsland 自动化编辑界面里编辑的是「工作流」（规则集：触发器 + 条件 + 行动项的组合），元素 schema 描述的是这个零件的参数，不是某个用户配置实例。" +
            "优先用 kind=\"block\"：SAI 积木封装了 ClassIsland 的行动/规则/数据，block.description 就是给 agent 看的用法说明，block.fields 里的键就是 sai_get_data / callAction / getRuleState 里 settings 的字段名；block 里找不到对应能力时，再用 kind=\"action\"（或 \"rule\"）查 ClassIsland 原生元素。" +
            "行动/触发器/规则：先 list 再 info，然后用 sai_run_action 传同名字段验证，设置 JSON 的属性名必须与 schema 中的 C# 属性名完全一致（通常是 PascalCase）。" +
            "sai_run_action 既可以传 ClassIsland 的行动 id，也可以传 blockKind=Action 的积木 id（积木会经 Wrapper 转换到真实行动）。" +
            "kind=\"trigger\" 只用于查触发器信息、让用户选择要挂到自动化上的触发器；本服务器不实现 ClassIsland 自动化档案的修改（不改规则集、不增删触发器/行动项）。",
            Schema(new JsonObject
            {
                ["kind"] = Prop("string", "元素类型", Choices("action", "trigger", "rule", "block")),
                ["id"] = Prop("string", "元素 id，如 classisland.app.quit")
            }, "kind", "id"),
            async (args, ct) =>
            {
                var kind = args?["kind"]?.GetValue<string>() ?? throw new McpToolException("缺少 kind");
                var id = args?["id"]?.GetValue<string>() ?? throw new McpToolException("缺少 id");
                return await ElementInfoAsync(kind, id, ct);
            });

        yield return new McpTool(
            "sai_run_js",
            "在 ClassIsland 的 Jint 运行时里执行一段 JavaScript。" +
            "执行策略：先按原文直接执行，所以可以直接写顶层 await 和 return（脚本模式不支持时运行时会自动回退到 async IIFE 包装）；" +
            "脚本结束时会等待异步工作完成——若最后一条语句是 Promise（例如你自己写的 (async () => { ... })()），同样会等它 settle。" +
            "脚本的完成值（return 的值或最后一条表达式的值）放在返回值的 result 字段。" +
            "保存成 SAI 的 JavaScript 项目后行为一致：项目存的也是原文，运行时同样先原文再回退包装，不需要自己再包 async IIFE。" +
            "可用全局对象：logger（logger.info/warn/error/debug）、callAction(id, data) 运行行动、getRuleState(id, data) 判断规则、getData(id, data) 取数据积木结果（三者都返回 Promise）；" +
            "同时开放 console、fetch、localStorage 等 Web API（IndexedDb 除外）。" +
            "console.* 与 logger.* 的输出都会进 logs（本次只回前 200 条，logCount 是总数）；更多日志用 sai_get_logs(runId, offset, limit) 按页拉取。" +
            "单次运行最多保留 20000 条，超出部分丢弃并记在 droppedLogs。脚本不落盘；验证好的代码可以用 sai_save_javascript_project 保存成项目。",
            Schema(new JsonObject
            {
                ["code"] = Prop("string", "要执行的 JavaScript 源码"),
                ["timeoutMs"] = Prop("integer", "执行超时毫秒数，默认 15000，范围 1000~120000")
            }, "code"),
            (args, ct) =>
            {
                var code = args?["code"]?.GetValue<string>() ?? throw new McpToolException("缺少 code");
                var timeout = Math.Clamp(args?["timeoutMs"]?.GetValue<int>() ?? 15000, 1000, 120000);
                return RunJavaScriptAsync(context, code, timeout, ct);
            });

        yield return new McpTool(
            "sai_run_action",
            "立即运行一个行动（等价于在 ClassIsland 里手动触发行动项）。settings 按 sai_element_info 给出的 schema 传；缺省字段使用设置类型默认值。注意：行动内部若阻塞，本调用会一直等到它结束。",
            Schema(new JsonObject
            {
                ["id"] = Prop("string", "行动 id"),
                ["settings"] = Prop("object", "行动设置，字段名与 schema 一致；可省略")
            }, "id"),
            async (args, _) =>
            {
                var id = args?["id"]?.GetValue<string>() ?? throw new McpToolException("缺少 id");
                var settings = args?["settings"] as JsonObject ?? new JsonObject();
                return await RunActionAsync(context, id, settings);
            });

        yield return new McpTool(
            "sai_run_rule",
            "判断一条规则（等价于在 ClassIsland 规则集里单测这一条规则）。返回 result（true/false）。settings 按 sai_element_info(kind=\"rule\") 的 schema 传；无设置的规则可省略 settings。",
            Schema(new JsonObject
            {
                ["id"] = Prop("string", "规则 id"),
                ["settings"] = Prop("object", "规则设置，字段名与 schema 一致；可省略")
            }, "id"),
            async (args, _) =>
            {
                var id = args?["id"]?.GetValue<string>() ?? throw new McpToolException("缺少 id");
                var settings = args?["settings"] as JsonObject ?? new JsonObject();
                return await RunRuleAsync(context, id, settings);
            });

        yield return new McpTool(
            "sai_get_data",
            "运行一个数据积木并取它的值（例如 sai.data.getDynamicText 取动态文本）。result 可能是字符串/数字/对象；取不到值时是 \"???\"。数据积木用 sai_list_elements(kind=\"block\") 查（blockKind=Data 的那些）。",
            Schema(new JsonObject
            {
                ["id"] = Prop("string", "数据积木 id"),
                ["settings"] = Prop("object", "积木设置，字段名与 schema 一致；可省略")
            }, "id"),
            async (args, _) =>
            {
                var id = args?["id"]?.GetValue<string>() ?? throw new McpToolException("缺少 id");
                var settings = args?["settings"] as JsonObject ?? new JsonObject();
                return await RunDataAsync(context, id, settings);
            });

        yield return new McpTool(
            "sai_get_logs",
            "按 offset 增量拉取一次 sai_run_js 的日志（长脚本日志超过 200 条时用）。runId 来自 sai_run_js 的返回值；只保留最近 8 次运行，进程重启后清空，找不到时重新运行一次即可。",
            Schema(new JsonObject
            {
                ["runId"] = Prop("string", "sai_run_js 返回的 runId"),
                ["offset"] = Prop("integer", "从第几条开始，默认 0"),
                ["limit"] = Prop("integer", "本次最多取多少条，默认 200，上限 1000")
            }, "runId"),
            async (args, _) =>
            {
                var runId = args?["runId"]?.GetValue<string>() ?? throw new McpToolException("缺少 runId");
                var offset = Math.Max(0, args?["offset"]?.GetValue<int>() ?? 0);
                var limit = Math.Clamp(args?["limit"]?.GetValue<int>() ?? LogsPerPage, 1, MaxLogsPerPage);
                return GetLogs(runId, offset, limit);
            });

        yield return new McpTool(
            "sai_list_projects",
            "列出 SAI 里已有的项目。type 取 blockly（Blockly 行动）、javascript（JavaScript 行动）、ruleset（可复用的规则集）、actionSet（可复用的行动组）。id 是项目 Guid，sai_save_javascript_project / sai_run_project 都用它。",
            Schema(new JsonObject()),
            (_, _) => Task.FromResult(ListProjects()));

        yield return new McpTool(
            "sai_save_javascript_project",
            "把一段 JavaScript 保存成 SAI 的 JavaScript 项目（ClassIsland 的「运行 JavaScript」行动可以选它，也能用 sai_run_project 直接跑）。" +
            "不传 id 时新建项目（需要 name），传 id 时覆盖已有项目。项目保存的是原文，运行策略与 sai_run_js 相同（可直接用顶层 await / return）；要改已保存的代码可以先用 sai_get_project_code 读回来。" +
            "保存不会自动格式化代码：想整理排版可以先 sai_format_js(code=...) 拿格式化结果再保存，或保存后用 sai_format_js(id=...) 原地格式化。",
            Schema(new JsonObject
            {
                ["name"] = Prop("string", "项目名称；新建时必填，覆盖已有项目时忽略"),
                ["code"] = Prop("string", "JavaScript 源码"),
                ["id"] = Prop("string", "要覆盖的项目 Guid；省略则新建项目")
            }, "code"),
            async (args, _) =>
            {
                var code = args?["code"]?.GetValue<string>() ?? throw new McpToolException("缺少 code");
                var name = args?["name"]?.GetValue<string>();
                var projectId = args?["id"]?.GetValue<string>();
                return await SaveJavaScriptProjectAsync(name, code, projectId);
            });

        yield return new McpTool(
            "sai_run_project",
            "运行 SAI 里已保存的项目（JavaScript 行动或 Blockly 行动），返回运行日志与结果（脚本的完成值在 result 字段，没有值时省略）。" +
            "执行策略与 sai_run_js 相同：会等待脚本自己的异步工作，elapsedMs 反映真实耗时。用的是保存时的代码；日志同样可以用 sai_get_logs(runId, offset, limit) 翻页。",
            Schema(new JsonObject
            {
                ["id"] = Prop("string", "项目 Guid（见 sai_list_projects）"),
                ["timeoutMs"] = Prop("integer", "执行超时毫秒数，默认 30000，范围 1000~120000")
            }, "id"),
            async (args, ct) =>
            {
                var projectId = args?["id"]?.GetValue<string>() ?? throw new McpToolException("缺少 id");
                var timeout = Math.Clamp(args?["timeoutMs"]?.GetValue<int>() ?? 30000, 1000, 120000);
                return await RunProjectAsync(context, projectId, timeout, ct);
            });

        yield return new McpTool(
            "sai_get_project_code",
            "读回已保存项目的代码（JavaScript 项目是 .js 原文；Blockly 项目是前端生成的 .js），不需要访问文件系统。" +
            "配合 sai_save_javascript_project(id=...) 可以做「读出来 → 改一处 → 写回去」。Blockly 项目的真身是 workspace.json，这里给的是它生成的代码，写回去不会改 Blocks 结构。",
            Schema(new JsonObject
            {
                ["id"] = Prop("string", "项目 Guid（见 sai_list_projects）")
            }, "id"),
            (args, _) =>
            {
                var projectId = args?["id"]?.GetValue<string>() ?? throw new McpToolException("缺少 id");
                return Task.FromResult(GetProjectCode(projectId));
            });

        yield return new McpTool(
            "sai_format_js",
            "用 prettier 格式化 JavaScript，供保存成项目前整理代码。风格固定为 semi、singleQuote、trailingComma=all、parser=babel、80 列（与插件前端生成 Blockly 代码时一致）。" +
            "两种用法，code 与 id 二选一：传 code 只返回格式化后的文本（不落盘，写不写回由你自己决定）；传 id 会把该 JavaScript 项目的脚本原地格式化并写回文件。" +
            "格式化完全可选，SAI 运行未格式化的代码没有任何问题，只在你想让代码更好读时才用。" +
            "格式化失败（语法错误、函数外的 return 等 prettier 解析不了的结构）会返回 prettier 的原始报错和行列位置，脚本内容不会被改动。",
            Schema(new JsonObject
            {
                ["code"] = Prop("string", "要格式化的脚本文本；只返回结果，不写文件"),
                ["id"] = Prop("string", "要原地格式化的已保存 JavaScript 项目 Guid（见 sai_list_projects）")
            }),
            async (args, _) =>
            {
                var code = args?["code"]?.GetValue<string>();
                var projectId = args?["id"]?.GetValue<string>();
                return await FormatJavaScriptAsync(code, projectId);
            });

        yield return new McpTool(
            "sai_dynamic_options",
            "取一个动态下拉框的候选项（value/label 对），例如 sai.actions.runBlockly.options。用于给行动/规则设置里的动态字段选值。",
            Schema(new JsonObject
            {
                ["id"] = Prop("string", "动态下拉框 id，如 sai.actions.runActionSet.options")
            }, "id"),
            async (args, _) =>
            {
                var id = args?["id"]?.GetValue<string>() ?? throw new McpToolException("缺少 id");
                return await DynamicOptionsAsync(id);
            });
    }

    private static McpToolResult Status(McpToolContext context)
    {
        var config = GlobalConstants.Configs.MainConfig?.Data;
        var port = config?.ServerPort ?? "?";
        // 宿主内由 SaiMcpServer 写入实际状态；宿主外单独构造时退回读配置
        var live = context.Status;
        var mcpEnabled = live?.Enabled ?? config?.EnableMcpServer ?? false;
        var mcpPort = live?.Port ?? config?.McpServerPort ?? "?";
        var mcpEndpoint = live?.Endpoint ?? (mcpEnabled ? $"http://localhost:{mcpPort}/mcp" : null);
        var result = new JsonObject
        {
            ["plugin"] = SafeDisplayVersion(),
            ["ports"] = new JsonObject
            {
                ["sai_frontend"] = port,
                ["mcp"] = mcpPort
            },
            ["serverUrl"] = $"http://localhost:{port}/",
            ["portNote"] = "serverUrl / ports.sai_frontend 是 SAI 前端的 WebSocket 端口，mcpEndpoint / ports.mcp 是 MCP 端口，两者独立，别混用。",
            ["mcpEnabled"] = mcpEnabled,
            ["mcpRunning"] = live?.Running ?? false,
            ["mcpPort"] = mcpPort,
            ["mcpEndpoint"] = mcpEndpoint,
            ["protocolVersion"] = McpServer.LatestProtocolVersion,
            ["counts"] = new JsonObject
            {
                ["actions"] = IActionService.ActionInfos.Count,
                ["triggers"] = IAutomationService.RegisteredTriggers.Count,
                ["rules"] = IRulesetService.Rules.Count,
                ["saiBlocks"] = SaiBlocksRegistry.Blocks.Count,
                ["dynamicDropdowns"] = SaiBlocksRegistry.DynamicDropdowns.Count,
                ["categories"] = SaiBlocksRegistry.Categories.Count
            }
        };

        return Json(result);
    }

    private static Task<McpToolResult> ListElementsAsync(string kind, string? query, int limit)
    {
        var items = new JsonArray();
        var total = 0;

        void Add(JsonObject item)
        {
            total++;
            if (items.Count < limit) items.Add(item);
        }

        bool Matches(string id, string name)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            return id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                   name.Contains(query, StringComparison.OrdinalIgnoreCase);
        }

        switch (kind)
        {
            case "action":
                foreach (var (id, info) in IActionService.ActionInfos)
                {
                    if (!Matches(id, info.Name)) continue;
                    Add(new JsonObject
                    {
                        ["id"] = id,
                        ["name"] = info.Name,
                        ["kind"] = "action",
                        ["isRevertable"] = info.IsRevertable
                    });
                }

                break;

            case "trigger":
                foreach (var info in IAutomationService.RegisteredTriggers)
                {
                    if (!Matches(info.Id, info.Name)) continue;
                    Add(new JsonObject
                    {
                        ["id"] = info.Id,
                        ["name"] = info.Name,
                        ["kind"] = "trigger"
                    });
                }

                break;

            case "rule":
                foreach (var (id, info) in IRulesetService.Rules)
                {
                    if (!Matches(id, info.Name)) continue;
                    Add(new JsonObject
                    {
                        ["id"] = id,
                        ["name"] = info.Name,
                        ["kind"] = "rule"
                    });
                }

                break;

            case "block":
                foreach (var block in SaiBlocksRegistry.Blocks.Values)
                {
                    if (!Matches(block.Id, block.Name)) continue;
                    Add(new JsonObject
                    {
                        ["id"] = block.Id,
                        ["name"] = block.Name,
                        ["kind"] = "block",
                        ["blockKind"] = block.Kind.ToString(),
                        ["tooltip"] = block.Tooltip
                    });
                }

                break;

            default:
                throw new McpToolException($"kind 只能是 action/trigger/rule/block，而不是 {kind}");
        }

        var result = new JsonObject
        {
            ["kind"] = kind,
            ["count"] = items.Count,
            ["total"] = total,
            ["truncated"] = total > items.Count,
            ["items"] = items
        };

        if (kind != "block")
        {
            result["note"] =
                "列表里的每一项都是插件在代码里注册的零件，不是用户创建的对象；用户在 ClassIsland 自动化编辑界面里编辑的是把这些零件组合起来的「工作流」（规则集：触发器 + 条件 + 行动项），本服务器不读写工作流。";
        }

        return Task.FromResult(Json(result));
    }

    private static async Task<McpToolResult> ElementInfoAsync(string kind, string id, CancellationToken ct)
    {
        // 设置类型的反射结果在进程内不会变（插件类型已加载完），缓存住避免 agent 每次查 schema 都重跑 DI + 反射。
        var cacheKey = kind + ":" + id;
        if (ElementInfoCache.TryGetValue(cacheKey, out var cached))
            return Json((JsonObject)cached.DeepClone());

        if (kind == "block")
        {
            var blockInfo = DescribeBlock(id);
            ElementInfoCache[cacheKey] = (JsonObject)blockInfo.DeepClone();
            return Json(blockInfo);
        }

        Type? settingsType;
        string name;

        switch (kind)
        {
            case "action":
            {
                if (!IActionService.ActionInfos.TryGetValue(id, out var info))
                    throw new McpToolException($"找不到行动 {id}");

                name = info.Name;
                settingsType = await ResolveActionSettingsTypeAsync(id, ct);
                break;
            }

            case "trigger":
            {
                var info = IAutomationService.RegisteredTriggers.FirstOrDefault(t => t.Id == id)
                           ?? throw new McpToolException($"找不到触发器 {id}");

                name = info.Name;
                settingsType = FindGenericBase(info.TriggerType, typeof(TriggerBase<>));
                break;
            }

            case "rule":
            {
                if (!IRulesetService.Rules.TryGetValue(id, out var info))
                    throw new McpToolException($"找不到规则 {id}");

                name = info.Name;
                settingsType = info.SettingsType;
                break;
            }

            default:
                throw new McpToolException($"kind 只能是 action/trigger/rule/block，而不是 {kind}");
        }

        var kindName = kind switch
        {
            "action"  => "行动",
            "trigger" => "触发器",
            _         => "规则"
        };

        var result = new JsonObject
        {
            ["kind"] = kind,
            ["id"] = id,
            ["name"] = name,
            ["hasSettings"] = settingsType is not null,
            ["settingsType"] = settingsType?.FullName
        };

        result["origin"] =
            $"代码注册：这个{kindName}是插件在代码里注册的零件（不是用户创建的对象），settings 就是注册时声明的设置类型；" +
            "用户在 ClassIsland 自动化编辑界面里编辑的是「工作流」（规则集：触发器 + 条件 + 行动项的组合），本服务器只查/单跑零件，不读写工作流。";

        if (kind == "trigger")
        {
            result["purpose"] =
                "触发器信息供用户选择要挂到自动化上的触发器；本服务器不修改 ClassIsland 的自动化档案（规则集、触发器/行动项配置）。";
        }

        if (settingsType is not null)
        {
            result["schema"] = TypeSchema.Describe(settingsType);
        }
        else
        {
            result["schema"] = null;
            result["note"] = kind == "rule"
                                 ? $"该{kindName}没有设置（SettingsType 为空），settings 可以省略。"
                                 : $"该{kindName}没有设置：它的类型链里没有 ActionBase<T>/TriggerBase<T> 泛型声明，settings 可以省略。";
        }

        ElementInfoCache[cacheKey] = (JsonObject)result.DeepClone();
        return Json(result);
    }

    /// <summary>
    ///     积木的字段定义：Blockly 输入名、输入类型、类型检查、shadow 块类型、默认选项。
    /// </summary>
    private static JsonObject DescribeBlock(string id)
    {
        // 字段定义只存在于分类里的 BlockMetadata，SaiBlocksRegistry.Blocks 里是运行实例（没有 Fields）
        var metadata = SaiBlocksRegistry.Categories.Values
            .SelectMany(category => category.Blocks)
            .FirstOrDefault(block => block.Id == id);

        if (metadata is null)
        {
            if (!SaiBlocksRegistry.Blocks.TryGetValue(id, out var runtime))
                throw new McpToolException($"找不到积木 {id}。先用 sai_list_elements(kind=\"block\") 查 id，再查字段。");

            // 只注册了运行实例、没有元数据的积木：给出能拿到的信息，字段标记为未知
            return new JsonObject
            {
                ["kind"] = "block",
                ["id"] = runtime.Id,
                ["name"] = runtime.Name,
                ["blockKind"] = runtime.Kind.ToString(),
                ["tooltip"] = runtime.Tooltip,
                ["description"] = runtime.Description,
                ["fieldCount"] = 0,
                ["fields"] = new JsonArray(),
                ["note"] = "该积木只注册了运行实例，没有导出字段定义；settings 需要参考 tooltip 或源码。"
            };
        }

        var result = new JsonObject
        {
            ["kind"] = "block",
            ["id"] = metadata.Id,
            ["name"] = metadata.Name,
            ["blockKind"] = metadata.Kind.ToString(),
            ["tooltip"] = metadata.Tooltip,
            ["description"] = metadata.Description,
            ["inlineBlock"] = metadata.InlineBlock,
            ["inlineField"] = metadata.InlineField
        };

        switch (metadata.Kind)
        {
            case BlockKind.Data:
                result["dataOutput"] = metadata.DataOutput;
                result["note"] = "数据积木：用 sai_get_data(id, settings) 取值；fields 里的键就是 settings 的字段名。";
                break;
            case BlockKind.Action:
                result["note"] = "行动积木：callAction / sai_run_action 可以直接传这个积木 id（运行前会经 Wrapper 转换到真实行动），" +
                                 "fields 里的键就是 settings 的字段名；也可以用对应的 ClassIsland 行动 id + 该行动的 settings（见 kind=\"action\"）。";
                break;
        }

        var fields = new JsonArray();
        var settingsKeys = new JsonArray();
        foreach (var (key, field) in metadata.Fields)
        {
            // AddDummy 生成的分组标签（key 形如 dummy_xxxxxxxx）只是 Blockly 的排版，不是 settings 字段
            var isPlaceholder = field.Type == "input_dummy";
            var item = new JsonObject
            {
                ["name"] = string.IsNullOrEmpty(field.Name) ? key : field.Name,
                ["key"] = key,
                ["type"] = field.Type
            };

            if (isPlaceholder)
                item["isPlaceholder"] = true;
            else
                settingsKeys.Add(key);

            if (field is InputField input)
            {
                item["check"] = input.Check;
                item["shadowBlockType"] = input.ShadowBlockType;
            }

            if (field.Options.Count > 0)
            {
                var options = new JsonObject();
                foreach (var (optionKey, value) in field.Options)
                    options[optionKey] = ToJsonNode(value);
                item["options"] = options;
            }

            fields.Add(item);
        }

        result["fieldCount"] = fields.Count;
        result["settingsKeys"] = settingsKeys;
        result["fields"] = fields;

        if (settingsKeys.Count != fields.Count)
        {
            const string hint = "fields 里 isPlaceholder=true（type=input_dummy、key 以 dummy_ 开头）的条目是 Blockly 分组标签，" +
                                "不要放进 settings；settings 只传 settingsKeys 里的键。";
            var existing = result["note"]?.GetValue<string>();
            result["note"] = string.IsNullOrEmpty(existing) ? hint : existing + " " + hint;
        }

        return result;
    }

    private static async Task<Type?> ResolveActionSettingsTypeAsync(string id, CancellationToken ct)
    {
        ActionBase? provider = null;

        try
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                provider = IAppHost.Host?.Services.GetKeyedService<ActionBase>(id);
            });
        }
        catch
        {
            // UI 线程不可用时直接解析（插件通常已经加载完，DI 容器是线程安全的）
        }

        provider ??= IAppHost.Host?.Services.GetKeyedService<ActionBase>(id);
        return FindGenericBase(provider?.GetType(), typeof(ActionBase<>));
    }

    private static Type? FindGenericBase(Type? type, Type genericDefinition)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == genericDefinition)
                return current.GetGenericArguments()[0];
        }

        return null;
    }

    private static async Task<McpToolResult> RunJavaScriptAsync(McpToolContext context, string code, int timeoutMs,
                                                                CancellationToken outerToken)
    {
        var run = RunLogs.Create("sai_run_js");
        var stopwatch = Stopwatch.StartNew();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(outerToken);
        cts.CancelAfter(timeoutMs);

        // 包装策略在 BlocklyRunner 里统一处理（原文优先、解析失败再回退 async IIFE）：
        // 这里不能再包一层，否则脚本自带的 IIFE 会变成被丢弃的表达式语句，异步日志与返回值都拿不到。
        try
        {
            object? returnValue;
            await RunLock.WaitAsync(cts.Token);
            try
            {
                returnValue = await context.BlocklyRunner.RunJavaScript(code, cts.Token,
                    (level, message) => run.Add(level, message, stopwatch.ElapsedMilliseconds));
            }
            finally
            {
                RunLock.Release();
            }

            run.Complete("ok", stopwatch.ElapsedMilliseconds);
            var result = new JsonObject
            {
                ["ok"] = true,
                ["elapsedMs"] = stopwatch.ElapsedMilliseconds
            };
            AppendLogPage(result, run);
            if (returnValue is not null) result["result"] = ToJsonNode(returnValue);

            return Json(result);
        }
        catch (Exception) when (cts.IsCancellationRequested && !outerToken.IsCancellationRequested)
        {
            var message = $"脚本执行超过 {timeoutMs}ms，已中断";
            run.Complete("timedOut", stopwatch.ElapsedMilliseconds, message);
            var result = new JsonObject
            {
                ["ok"] = false,
                ["timedOut"] = true,
                ["elapsedMs"] = stopwatch.ElapsedMilliseconds,
                ["error"] = message
            };
            AppendLogPage(result, run);
            return Json(result);
        }
        catch (Exception e)
        {
            var message = DescribeRunError(e, stopwatch.ElapsedMilliseconds, timeoutMs);
            run.Complete("error", stopwatch.ElapsedMilliseconds, message);
            var result = new JsonObject
            {
                ["ok"] = false,
                ["elapsedMs"] = stopwatch.ElapsedMilliseconds,
                ["error"] = message
            };
            AppendLogPage(result, run);
            return Json(result);
        }
    }

    private static JsonNode? ToJsonNode(object? value)
    {
        try
        {
            return JsonSerializer.SerializeToNode(value);
        }
        catch
        {
            // 取不出通用 JSON 表示的对象（自定义类型、循环引用）退回字符串，别让回显失败
            return value?.ToString();
        }
    }

    /// <summary>
    ///     把 Jint 的原始报错翻译成对调用方有意义的说明。
    /// </summary>
    private static string DescribeRunError(Exception e, long elapsedMs, int timeoutMs)
    {
        if (e.Message.Contains("maximum number of statements", StringComparison.OrdinalIgnoreCase))
        {
            return $"脚本在 {elapsedMs}ms 内用完了语句预算（{BlocklyRunner.BlocklyRunner.DefaultMaxStatements} 条），" +
                   $"通常是死循环或计算量过大；timeoutMs={timeoutMs} 还没到就已中止。";
        }

        return e.Message;
    }

    private static void AppendLogPage(JsonObject result, ScriptRun run)
    {
        var (page, total) = run.Page(0, LogsPerPage);
        result["runId"] = run.RunId;
        result["logs"] = LogsToJson(page);
        result["logCount"] = total;
        result["hasMoreLogs"] = page.Count < total;
        if (run.DroppedLogs > 0) result["droppedLogs"] = run.DroppedLogs;
    }

    private static JsonArray LogsToJson(IEnumerable<RunLogEntry> logs)
    {
        var array = new JsonArray();
        foreach (var entry in logs)
        {
            array.Add(new JsonObject
            {
                ["level"] = entry.Level,
                ["message"] = entry.Message,
                ["atMs"] = entry.AtMs
            });
        }

        return array;
    }

    private static async Task<McpToolResult> RunActionAsync(McpToolContext context, string id, JsonObject settings)
    {
        // SaiBlockRunner.RunAction 既接受 ClassIsland 原生的行动 id，也接受 SAI 行动积木的 id
        // （积木会在运行前经 ActionBlockBase.Wrapper 转换到真实行动），两边的 id 并不重合，校验要同时认。
        if (!IActionService.ActionInfos.ContainsKey(id)
            && SaiBlocksRegistry.Blocks.GetValueOrDefault(id) is not ActionBlockBase)
        {
            throw new McpToolException(
                $"找不到行动 {id}。先用 sai_list_elements(kind=\"action\") 确认行动 id（kind=\"block\" 且 blockKind=Action 的是积木 id），" +
                "再用 sai_element_info 看设置字段。");
        }

        var stopwatch = Stopwatch.StartNew();
        var settingsElement = JsonSerializer.SerializeToElement(settings);

        try
        {
            await context.Runner.RunAction(id, settingsElement);
        }
        catch (Exception e) when (IsSettingsError(e))
        {
            throw new McpToolException(
                $"行动 {id} 的设置与它声明的类型不匹配：{e.Message}\n" +
                "对照 sai_element_info 的 schema：字段名用 C# 属性名（通常是 PascalCase）；" +
                "枚举按 acceptsString 决定传字符串还是数字；数字/布尔/时间按 hint 里的写法传。");
        }

        var result = new JsonObject
        {
            ["ok"] = true,
            ["id"] = id,
            ["elapsedMs"] = stopwatch.ElapsedMilliseconds
        };

        return Json(result);
    }

    /// <summary>
    ///     判断异常是不是设置反序列化失败（可能是 JsonException，也可能被包在引用块的异常链里）。
    /// </summary>
    private static bool IsSettingsError(Exception e)
    {
        for (var current = e; current is not null; current = current.InnerException)
        {
            if (current is JsonException) return true;
            if (current.Message.Contains("could not be converted", StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    private static McpToolResult GetLogs(string runId, int offset, int limit)
    {
        if (!RunLogs.TryGet(runId, out var run))
        {
            throw new McpToolException(
                $"找不到运行记录 {runId}。只保留最近 {RunLogStore.MaxRetainedRuns} 次运行，进程重启后清空；重新运行一次 sai_run_js 拿新的 runId 即可。");
        }

        var (page, total) = run.Page(offset, limit);
        var result = new JsonObject
        {
            ["runId"] = run.RunId,
            ["tool"] = run.Tool,
            ["state"] = run.State,
            ["offset"] = offset,
            ["count"] = page.Count,
            ["logCount"] = total,
            ["hasMoreLogs"] = offset + page.Count < total,
            ["logs"] = LogsToJson(page)
        };

        if (run.ElapsedMs > 0) result["elapsedMs"] = run.ElapsedMs;
        if (run.Error is not null) result["error"] = run.Error;
        if (run.DroppedLogs > 0) result["droppedLogs"] = run.DroppedLogs;

        return Json(result);
    }

    private static async Task<McpToolResult> RunRuleAsync(McpToolContext context, string id, JsonObject settings)
    {
        if (!IRulesetService.Rules.ContainsKey(id))
        {
            throw new McpToolException(
                $"找不到规则 {id}。先用 sai_list_elements(kind=\"rule\") 确认 id，再用 sai_element_info(kind=\"rule\", id) 看设置字段。");
        }

        var stopwatch = Stopwatch.StartNew();
        var settingsElement = JsonSerializer.SerializeToElement(settings);

        bool result;
        try
        {
            result = await context.Runner.RunRule(id, settingsElement);
        }
        catch (Exception e) when (IsSettingsError(e))
        {
            throw new McpToolException(
                $"规则 {id} 的设置与它声明的类型不匹配：{e.Message}\n" +
                "对照 sai_element_info 的 schema：字段名用 C# 属性名（通常是 PascalCase）；" +
                "枚举按 acceptsString 决定传字符串还是数字。");
        }

        return Json(new JsonObject
        {
            ["ok"] = true,
            ["id"] = id,
            ["result"] = result,
            ["elapsedMs"] = stopwatch.ElapsedMilliseconds
        });
    }

    private static async Task<McpToolResult> RunDataAsync(McpToolContext context, string id, JsonObject settings)
    {
        var block = SaiBlocksRegistry.Blocks.GetValueOrDefault(id);
        if (block is not DataBlockBase && SaiBlocksRegistry.ResolvePrefixHandler(id) is null)
        {
            var reason = block is null
                ? $"找不到积木 {id}。先用 sai_list_elements(kind=\"block\") 确认 id。"
                : $"积木 {id} 是 {block.Kind} 类型，不是数据积木（Data）。数据积木的 blockKind 为 Data。";
            throw new McpToolException(reason);
        }

        var stopwatch = Stopwatch.StartNew();
        var settingsElement = JsonSerializer.SerializeToElement(settings);
        var value = await context.Runner.RunData(id, settingsElement);

        var result = new JsonObject
        {
            ["ok"] = true,
            ["id"] = id,
            ["elapsedMs"] = stopwatch.ElapsedMilliseconds,
            ["result"] = ToJsonNode(value)
        };

        if (value is string text && text == "???")
            result["note"] = "取不到值：积木未注册，或设置与它声明的类型不匹配（详情见 ClassIsland 日志）。";
        else if (value is null)
            result["note"] = "数据积木返回了 null。";

        return Json(result);
    }

    private static McpToolResult ListProjects()
    {
        var projects = GlobalConstants.Configs.ProjectConfig?.Data.Projects
                       ?? throw new McpToolException("项目配置还没加载完，稍后再试。");

        var items = new JsonArray();
        foreach (var project in projects)
        {
            var item = new JsonObject
            {
                ["id"] = project.Id.ToString(),
                ["name"] = project.Name,
                ["type"] = ProjectTypeName(project.Type)
            };

            if (project.Type is ProjectsType.JavaScriptAction) item["jsId"] = project.JsId;
            items.Add(item);
        }

        return Json(new JsonObject
        {
            ["count"] = items.Count,
            ["projects"] = items
        });
    }

    private static async Task<McpToolResult> SaveJavaScriptProjectAsync(string? name, string code, string? idText)
    {
        var projects = GlobalConstants.Configs.ProjectConfig?.Data.Projects
                       ?? throw new McpToolException("项目配置还没加载完，稍后再试。");

        Guid? id = null;
        if (!string.IsNullOrWhiteSpace(idText))
        {
            if (!Guid.TryParse(idText, out var parsed))
                throw new McpToolException($"id 不是合法的 Guid：{idText}");
            id = parsed;
        }

        Project project;
        var created = false;

        if (id is { } existingId)
        {
            project = projects.FirstOrDefault(p => p.Id == existingId)
                      ?? throw new McpToolException($"找不到项目 {existingId}。先用 sai_list_projects 确认 id。");
            if (project.Type is not ProjectsType.JavaScriptAction)
                throw new McpToolException(
                    $"项目 {project.Name} 的类型是 {ProjectTypeName(project.Type)}，只有 JavaScript 行动项目能用这个工具保存。");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new McpToolException("新建项目时缺少 name。");

            project = await Dispatcher.UIThread.InvokeAsync(() =>
                ProjectsConfigManager.CreateProject(ProjectsType.JavaScriptAction, name!));
            created = true;
        }

        await Dispatcher.UIThread.InvokeAsync(() => ProjectsConfigManager.SaveJavaScriptProject(project, code));

        return Json(new JsonObject
        {
            ["ok"] = true,
            ["created"] = created,
            ["id"] = project.Id.ToString(),
            ["name"] = project.Name,
            ["type"] = ProjectTypeName(project.Type),
            ["scriptPath"] = ProjectsConfigManager.GetJavaScriptProjectScriptPath(project),
            ["chars"] = code.Length
        });
    }

    private static McpToolResult GetProjectCode(string idText)
    {
        if (!Guid.TryParse(idText, out var id))
            throw new McpToolException($"id 不是合法的 Guid：{idText}");

        var project = GlobalConstants.Configs.ProjectConfig?.Data.Projects?.FirstOrDefault(p => p.Id == id)
                      ?? throw new McpToolException($"找不到项目 {idText}。先用 sai_list_projects 确认 id。");

        string code;
        string path;

        switch (project.Type)
        {
            case ProjectsType.JavaScriptAction:
                code = ProjectsConfigManager.LoadJavaScriptProjectJs(project);
                path = ProjectsConfigManager.GetJavaScriptProjectScriptPath(project);
                break;
            case ProjectsType.BlocklyAction:
                code = ProjectsConfigManager.LoadBlocklyProjectJs(project);
                path = ProjectsConfigManager.GetBlocklyProjectJsPath(project);
                break;
            default:
                throw new McpToolException(
                    $"项目 {project.Name} 的类型是 {ProjectTypeName(project.Type)}，没有可读的脚本代码（只有 JavaScript / Blockly 行动项目有）。");
        }

        var result = new JsonObject
        {
            ["id"] = project.Id.ToString(),
            ["name"] = project.Name,
            ["type"] = ProjectTypeName(project.Type),
            ["path"] = path,
            ["chars"] = code.Length,
            ["code"] = code
        };

        if (project.Type is ProjectsType.JavaScriptAction) result["jsId"] = project.JsId;
        if (project.Type is ProjectsType.BlocklyAction)
        {
            result["note"] = "Blockly 项目保存的是 workspace.json，这里是前端由积木生成的 .js；改这段文字不会改积木结构。";
        }

        return Json(result);
    }

    /// <summary>
    ///     prettier 格式化器。只缓存三个 bundle 的文本；每次格式化仍然新建 Jint Engine（见 <see cref="PrettierFormatter" />）。
    /// </summary>
    private static readonly Lazy<PrettierFormatter> Formatter = new(() => new PrettierFormatter(
        Path.Combine(GlobalConstants.PluginFolder!, "Assets", "wwwroot", "prettier")));

    /// <summary>
    ///     格式化 JavaScript：传 code 只返回结果，传 id 则原地写回项目脚本。
    /// </summary>
    /// <param name="code">要格式化的代码文本</param>
    /// <param name="idText">已保存项目的 Guid</param>
    /// <exception cref="McpToolException">参数不合法、项目不存在、或 prettier 报错时抛出（脚本不会被改动）</exception>
    private static async Task<McpToolResult> FormatJavaScriptAsync(string? code, string? idText)
    {
        var hasCode = !string.IsNullOrEmpty(code);
        var hasId = !string.IsNullOrWhiteSpace(idText);
        if (hasCode == hasId)
            throw new McpToolException(
                "code 和 id 必须二选一：code 是要格式化的脚本文本（不落盘），id 是要原地格式化的已保存 JavaScript 项目。");

        Project? project = null;
        string source;

        if (hasCode)
        {
            source = code!;
        }
        else
        {
            if (!Guid.TryParse(idText, out var id)) throw new McpToolException($"id 不是合法的 Guid：{idText}");

            project = GlobalConstants.Configs.ProjectConfig?.Data.Projects?.FirstOrDefault(p => p.Id == id)
                      ?? throw new McpToolException($"找不到项目 {idText}。先用 sai_list_projects 确认 id。");

            if (project.Type is not ProjectsType.JavaScriptAction)
                throw new McpToolException(
                    $"项目 {project.Name} 的类型是 {ProjectTypeName(project.Type)}，只有 JavaScript 行动项目的脚本能格式化" +
                    "（Blockly 项目的代码是前端由积木生成的，格式化它没有意义）。");

            source = ProjectsConfigManager.LoadJavaScriptProjectJs(project);
        }

        var stopwatch = Stopwatch.StartNew();
        string formatted;
        try
        {
            formatted = await Formatter.Value.FormatAsync(source);
        }
        catch (FormatException e)
        {
            // 让 agent 看见 prettier 的原始报错（消息里带行列和出错处的代码片段），并说明可以跳过格式化
            throw new McpToolException(
                $"格式化失败，脚本没有改动。prettier 报错：{e.Message}。" +
                "格式化是可选的：SAI 能正常运行未格式化的代码，跳过它即可；若要格式化，需要先把 prettier 解析不了的结构改掉" +
                "（例如函数外的 return、顶层 await 之外的非法语法）。");
        }

        var changed = !string.Equals(formatted, source, StringComparison.Ordinal);
        var result = new JsonObject
        {
            ["ok"] = true,
            ["changed"] = changed,
            ["charsBefore"] = source.Length,
            ["charsAfter"] = formatted.Length,
            ["elapsedMs"] = stopwatch.ElapsedMilliseconds
        };

        if (project is null)
        {
            // code 模式：只回结果，写不写回由 agent 决定
            result["code"] = formatted;
            return Json(result);
        }

        result["id"] = project.Id.ToString();
        result["name"] = project.Name;
        result["path"] = ProjectsConfigManager.GetJavaScriptProjectScriptPath(project);

        if (!changed)
        {
            result["written"] = false;
            result["note"] = "脚本已经是 prettier 格式，没有改动。";
            return Json(result);
        }

        try
        {
            ProjectsConfigManager.SaveJavaScriptProject(project, formatted);
        }
        catch (Exception e)
        {
            throw new McpToolException($"格式化完成但写回项目失败：{e.Message}");
        }

        result["written"] = true;
        return Json(result);
    }

    private static async Task<McpToolResult> RunProjectAsync(McpToolContext context, string idText, int timeoutMs,
                                                             CancellationToken outerToken)
    {
        if (!Guid.TryParse(idText, out var id))
            throw new McpToolException($"id 不是合法的 Guid：{idText}");

        var project = GlobalConstants.Configs.ProjectConfig?.Data.Projects?.FirstOrDefault(p => p.Id == id)
                      ?? throw new McpToolException($"找不到项目 {idText}。先用 sai_list_projects 确认 id。");

        if (project.Type is not (ProjectsType.JavaScriptAction or ProjectsType.BlocklyAction))
            throw new McpToolException(
                $"项目 {project.Name} 的类型是 {ProjectTypeName(project.Type)}，只有 JavaScript / Blockly 行动项目能运行。");

        var run = RunLogs.Create("sai_run_project");
        var stopwatch = Stopwatch.StartNew();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(outerToken);
        cts.CancelAfter(timeoutMs);

        try
        {
            object? returnValue;
            await RunLock.WaitAsync(cts.Token);
            try
            {
                void Sink(string level, string message) =>
                    run.Add(level, message, stopwatch.ElapsedMilliseconds);

                returnValue = project.Type is ProjectsType.JavaScriptAction
                                   ? await context.BlocklyRunner.RunJavaScriptProject(project, cts.Token, Sink)
                                   : await context.BlocklyRunner.RunBlocklyProject(project, cts.Token, Sink);
            }
            finally
            {
                RunLock.Release();
            }

            run.Complete("ok", stopwatch.ElapsedMilliseconds);
            var result = new JsonObject
            {
                ["ok"] = true,
                ["id"] = project.Id.ToString(),
                ["name"] = project.Name,
                ["type"] = ProjectTypeName(project.Type),
                ["elapsedMs"] = stopwatch.ElapsedMilliseconds
            };
            AppendLogPage(result, run);
            if (returnValue is not null) result["result"] = ToJsonNode(returnValue);
            return Json(result);
        }
        catch (Exception) when (cts.IsCancellationRequested && !outerToken.IsCancellationRequested)
        {
            var message = $"项目执行超过 {timeoutMs}ms，已中断";
            run.Complete("timedOut", stopwatch.ElapsedMilliseconds, message);
            var result = new JsonObject
            {
                ["ok"] = false,
                ["timedOut"] = true,
                ["id"] = project.Id.ToString(),
                ["elapsedMs"] = stopwatch.ElapsedMilliseconds,
                ["error"] = message
            };
            AppendLogPage(result, run);
            return Json(result);
        }
        catch (Exception e)
        {
            var message = DescribeRunError(e, stopwatch.ElapsedMilliseconds, timeoutMs);
            run.Complete("error", stopwatch.ElapsedMilliseconds, message);
            var result = new JsonObject
            {
                ["ok"] = false,
                ["id"] = project.Id.ToString(),
                ["elapsedMs"] = stopwatch.ElapsedMilliseconds,
                ["error"] = message
            };
            AppendLogPage(result, run);
            return Json(result);
        }
    }

    private static string ProjectTypeName(ProjectsType type) => type switch
    {
        ProjectsType.BlocklyAction => "blockly",
        ProjectsType.JavaScriptAction => "javascript",
        ProjectsType.CiRuleset => "ruleset",
        ProjectsType.CiActionSet => "actionSet",
        _ => type.ToString()
    };

    private static async Task<McpToolResult> DynamicOptionsAsync(string id)
    {
        if (!SaiBlocksRegistry.DynamicDropdowns.TryGetValue(id, out var getter))
        {
            var available = string.Join(", ", SaiBlocksRegistry.DynamicDropdowns.Keys.Take(20));
            throw new McpToolException($"找不到动态下拉框 {id}。已注册的：{available}");
        }

        var options = await getter();
        var items = new JsonArray();
        foreach (var (value, label) in options)
        {
            items.Add(new JsonObject { ["value"] = value, ["label"] = label });
        }

        return Json(new JsonObject
        {
            ["id"] = id,
            ["count"] = items.Count,
            ["options"] = items
        });
    }

    private static McpToolResult Json(JsonObject value)
    {
        return new McpToolResult(McpJson.Serialize(value), false, value);
    }

    private static string SafeDisplayVersion()
    {
        try
        {
            return GlobalConstants.DisplayVersion;
        }
        catch
        {
            return "unknown";
        }
    }

    private static JsonObject Schema(JsonObject properties, params string[] required)
    {
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties
        };

        if (required.Length > 0)
        {
            var requiredArray = new JsonArray();
            foreach (var name in required) requiredArray.Add(name);
            schema["required"] = requiredArray;
        }

        return schema;
    }

    private static JsonObject Prop(string type, string description, JsonArray? @enum = null)
    {
        var property = new JsonObject
        {
            ["type"] = type,
            ["description"] = description
        };

        if (@enum is not null) property["enum"] = @enum;
        return property;
    }

    private static JsonArray Choices(params string[] values)
    {
        var array = new JsonArray();
        foreach (var value in values) array.Add(value);
        return array;
    }
}
