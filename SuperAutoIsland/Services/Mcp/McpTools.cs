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
            "列出自动化元素。kind 取 action（行动）、trigger（触发器）、rule（规则）、block（SAI 积木）。可用 query 按 id/名称做不区分大小写的过滤。",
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
            "查看一个自动化元素的设置 schema（属性名、类型、默认值、枚举取值、集合元素类型）。先 list 再 info，然后用 sai_run_action 传同名字段验证。设置 JSON 的属性名必须与 schema 中的 C# 属性名完全一致（通常是 PascalCase）。",
            Schema(new JsonObject
            {
                ["kind"] = Prop("string", "元素类型", Choices("action", "trigger", "rule")),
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
            "代码会被自动包进 (async () => { ... })() 并等待它结束，所以可以直接用 await；脚本的完成值放在返回值的 result 字段。" +
            "注意：自动包装只发生在本工具里。同一段代码若要保存成 SAI 的 JavaScript 项目（项目保存的是原文，运行时不会替你包装），必须自己包成 (async () => { ... })() 才能用顶层 await 或 return，否则会报 \"await is only valid in async functions and the top level bodies of modules\"。" +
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
            "不传 id 时新建项目（需要 name），传 id 时覆盖已有项目。项目保存的是原文、运行时不会替你包 async IIFE；要用顶层 await 或 return 就自己包成 (async () => { ... })()。",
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
            "运行 SAI 里已保存的项目（JavaScript 行动或 Blockly 行动），返回运行日志与结果。用的是保存时的代码；日志同样可以用 sai_get_logs(runId, offset, limit) 翻页。",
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
            ["serverUrl"] = $"http://localhost:{port}/",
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

        return Task.FromResult(Json(result));
    }

    private static async Task<McpToolResult> ElementInfoAsync(string kind, string id, CancellationToken ct)
    {
        // 设置类型的反射结果在进程内不会变（插件类型已加载完），缓存住避免 agent 每次查 schema 都重跑 DI + 反射。
        var cacheKey = kind + ":" + id;
        if (ElementInfoCache.TryGetValue(cacheKey, out var cached))
            return Json((JsonObject)cached.DeepClone());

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
                throw new McpToolException($"kind 只能是 action/trigger/rule，而不是 {kind}");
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

        // Jint 的 EvaluateAsync 会等到顶层 Promise resolve，所以把代码包进 async IIFE 就能顶层用 await，
        // 也能让 setTimeout/fetch 这类异步工作跑完；否则脚本一返回就收尾，异步回调里的日志全丢。
        var script = WrapForAwait(code);

        try
        {
            object? returnValue;
            await RunLock.WaitAsync(cts.Token);
            try
            {
                returnValue = await context.BlocklyRunner.RunJavaScript(script, cts.Token,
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

    /// <summary>
    ///     把用户脚本包成 async IIFE，让顶层 await 可用，并让宿主等到整个异步链结束。
    /// </summary>
    private static string WrapForAwait(string code)
    {
        return "(async () => {\n" + code + "\n})()";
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
        if (!IActionService.ActionInfos.ContainsKey(id))
        {
            throw new McpToolException(
                $"找不到行动 {id}。先用 sai_list_elements(kind=\"action\") 确认 id，再用 sai_element_info 看设置字段。");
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
            await RunLock.WaitAsync(cts.Token);
            try
            {
                void Sink(string level, string message) =>
                    run.Add(level, message, stopwatch.ElapsedMilliseconds);

                if (project.Type is ProjectsType.JavaScriptAction)
                    await context.BlocklyRunner.RunJavaScriptProject(project, cts.Token, Sink);
                else
                    await context.BlocklyRunner.RunBlocklyProject(project, cts.Token, Sink);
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
