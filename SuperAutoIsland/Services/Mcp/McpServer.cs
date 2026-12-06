using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using SuperAutoIsland.Shared;
using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Services.Mcp;

/// <summary>
///     内嵌 MCP 服务器。
/// </summary>
/// <remarks>
///     由 <see cref="SaiMcpServer" /> 持有，挂在 <see cref="McpHost" /> 的独立端口上，路径 <c>/mcp</c>：
///     POST 一个 JSON-RPC 2.0 消息，回一个 JSON 结果（MCP Streamable HTTP 的
///     <c>application/json</c> 简化分支；本服务器不主动向客户端推消息，所以不实现
///     SSE 流和 GET 通道）。
///     手写而不用官方 C# SDK：插件要加载进 ClassIsland 宿主进程，少一个 ASP.NET Core
///     依赖就少一类版本冲突。
/// </remarks>
public sealed class McpServer : IDisposable
{
    /// <summary>当前实现对应的最新 MCP 协议版本。</summary>
    public const string LatestProtocolVersion = "2025-06-18";

    private const int MaxBodyBytes = 8 * 1024 * 1024;
    private const int ToolCallTimeoutSeconds = 300;

    private static readonly string[] SupportedVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    private readonly Logger _logger;
    private readonly ConcurrentDictionary<string, DateTime> _sessions = new();
    private readonly McpToolContext _context;
    private readonly McpToolRegistry _tools;

    /// <summary>
    ///     创建 MCP 服务器。
    /// </summary>
    /// <param name="runner">行动/规则/数据运行器</param>
    /// <param name="blocklyRunner">JavaScript 运行器</param>
    /// <param name="logger">日志</param>
    public McpServer(SaiBlockRunner runner, BlocklyRunner.BlocklyRunner blocklyRunner, Logger logger)
    {
        _logger = logger;
        _context = new McpToolContext(runner, blocklyRunner, logger);
        _tools = new McpToolRegistry(_context);
    }

    /// <summary>已注册的工具名，调试用。</summary>
    public IEnumerable<string> ToolNames => _tools.Names;

    /// <summary>已注册的工具，调试界面用。</summary>
    public IEnumerable<McpTool> Tools => _tools.Values;

    /// <summary>
    ///     直接调用一个工具（设置页的调试界面用，不经过 HTTP 端点）。
    ///     与 <c>tools/call</c> 的区别：这里把工具业务错误留在 <see cref="McpToolResult.IsError" /> 里，而不是抛出。
    /// </summary>
    /// <param name="name">工具名</param>
    /// <param name="arguments">参数</param>
    /// <param name="cancellationToken">取消</param>
    public async Task<McpToolResult> InvokeToolAsync(string name, JsonObject? arguments,
                                                     CancellationToken cancellationToken = default)
    {
        if (!_tools.TryGet(name, out var tool))
            return new McpToolResult($"未知工具: {name}", true);

        try
        {
            return await tool.Handler(arguments, cancellationToken);
        }
        catch (McpToolException e)
        {
            return new McpToolResult(e.Message, true);
        }
        catch (OperationCanceledException)
        {
            return new McpToolResult($"工具 {name} 已取消或超时", true);
        }
        catch (Exception e)
        {
            _logger.FormatException(e);
            return new McpToolResult($"internal error: {e.Message}", true);
        }
    }

    /// <summary>把端点的实际运行状态交给 <c>sai_status</c>。</summary>
    public void SetRuntimeStatus(McpRuntimeStatus status) => _context.Status = status;

    /// <inheritdoc />
    public void Dispose()
    {
        _sessions.Clear();
    }

    /// <summary>
    ///     处理一条 HTTP 请求。
    /// </summary>
    /// <param name="context">HttpListener 上下文</param>
    public async Task HandleAsync(HttpListenerContext context)
    {
        var request = context.Request;
        var response = context.Response;

        try
        {
            // DNS rebinding 防护：带 Origin 的请求只接受本机来源
            if (request.Headers["Origin"] is { } origin && !IsLocalOrigin(origin))
            {
                await WritePlainAsync(response, 403, "forbidden origin");
                return;
            }

            if (!string.Equals(request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
            {
                response.AddHeader("Allow", "POST");
                await WritePlainAsync(response, 405, "MCP endpoint only accepts POST");
                return;
            }

            if (!request.HasEntityBody)
            {
                await WriteRpcAsync(response, RpcError(null, -32600, "empty request body"));
                return;
            }

            var body = await ReadBodyAsync(request.InputStream, MaxBodyBytes);
            if (body is null)
            {
                await WriteRpcAsync(response, RpcError(null, -32600, "request body too large"));
                return;
            }

            JsonNode? parsed;
            try
            {
                parsed = JsonNode.Parse(body);
            }
            catch (Exception e)
            {
                _logger.Debug($"MCP JSON 解析失败: {e.Message}");
                await WriteRpcAsync(response, RpcError(null, -32700, "parse error"));
                return;
            }

            string? newSessionId = null;
            void OnSession(string id) => newSessionId = id;

            // 支持 JSON-RPC 批量请求（数组）
            if (parsed is JsonArray batch)
            {
                var responses = new JsonArray();
                foreach (var item in batch)
                {
                    if (item is not JsonObject rpcItem) continue;
                    var reply = await ProcessOneAsync(rpcItem, OnSession);
                    if (reply is not null) responses.Add(reply);
                }

                if (responses.Count == 0)
                {
                    await WriteAcceptedAsync(response);
                    return;
                }

                await WriteJsonAsync(response, responses, newSessionId);
                return;
            }

            if (parsed is not JsonObject rpc)
            {
                await WriteRpcAsync(response, RpcError(null, -32600, "invalid request"));
                return;
            }

            var result = await ProcessOneAsync(rpc, OnSession);
            if (result is null)
            {
                // 通知（notification）没有 id，不需要回包
                await WriteAcceptedAsync(response);
                return;
            }

            await WriteJsonAsync(response, result, newSessionId);
        }
        catch (HttpListenerException e)
        {
            _logger.Debug($"MCP 请求中断: {e.Message}");
            TryAbort(response);
        }
        catch (Exception e)
        {
            _logger.FormatException(e);
            try
            {
                await WriteRpcAsync(response, RpcError(null, -32603, $"internal error: {e.Message}"));
            }
            catch
            {
                TryAbort(response);
            }
        }
    }

    private async Task<JsonObject?> ProcessOneAsync(JsonObject rpc, Action<string> onSession)
    {
        var id = rpc["id"]?.DeepClone();
        var isNotification = id is null;

        if (rpc["method"]?.GetValue<string>() is not { } method)
        {
            return isNotification ? null : RpcError(id, -32600, "missing method");
        }

        if (isNotification)
        {
            switch (method)
            {
                case "notifications/initialized":
                    _logger.Debug("MCP 客户端初始化完成");
                    break;
                case "notifications/cancelled":
                    break;
                default:
                    _logger.Debug($"收到未处理的 MCP 通知: {method}");
                    break;
            }

            return null;
        }

        var parameters = rpc["params"] as JsonObject;
        var requestStopwatch = Stopwatch.StartNew();

        try
        {
            switch (method)
            {
                case "initialize":
                    var requestedVersion = parameters?["protocolVersion"]?.GetValue<string>();
                    var version = requestedVersion is not null && SupportedVersions.Contains(requestedVersion)
                                      ? requestedVersion
                                      : LatestProtocolVersion;
                    PruneSessions();
                    var sessionId = Guid.NewGuid().ToString("N");
                    _sessions[sessionId] = DateTime.UtcNow;
                    onSession(sessionId);

                    var clientName = GetClientName(parameters);
                    McpTelemetry.Counter("mcp.session.started",
                                         ("client", clientName),
                                         ("protocol", version));
                    McpTelemetry.Gauge("mcp.sessions.active", _sessions.Count);

                    _logger.Info($"MCP 客户端已连接（协议 {version}）");

                    return RequestDone(method, requestStopwatch, RpcResult(id, new JsonObject
                    {
                        ["protocolVersion"] = version,
                        ["capabilities"] = new JsonObject
                        {
                            ["tools"] = new JsonObject { ["listChanged"] = false }
                        },
                        ["serverInfo"] = new JsonObject
                        {
                            ["name"] = "SuperAutoIsland",
                            ["title"] = "SuperAutoIsland MCP",
                            ["version"] = SafeVersion()
                        },
                        ["instructions"] = "SuperAutoIsland 的自动化元素查询与运行接口。先用 sai_status / sai_list_elements 摸清环境，再用 sai_element_info 看设置 schema，最后用 sai_run_action / sai_run_rule / sai_get_data / sai_run_js 验证。查询能力时优先用 kind=\"block\"（SAI 积木封装了 ClassIsland 的行动/规则/数据，description 里写了参数怎么传）；block 里找不到再用 kind=\"action\"/\"rule\" 查 ClassIsland 原生元素。行动/触发器/规则都是插件在代码里注册的零件（不是用户创建的对象），用户在 ClassIsland 自动化编辑界面里编辑的是「工作流」（规则集：触发器 + 条件 + 行动项的组合），本服务器只查/单跑这些零件，不读写用户的工作流。kind=\"trigger\" 只用于让用户选择要挂到自动化上的触发器，本服务器不实现 ClassIsland 自动化档案的修改（不改规则集、不增删触发器/行动项）。sai_run_js 先按原文执行、语法不支持顶层 await/return 时自动回退成 async IIFE，所以代码里可以直接 await / return；如果最后一条语句是 Promise（比如自己写的 (async () => { ... })()）也会被等待，不需要再手动 return。保存成 JavaScript 项目后执行策略相同。sai_run_js 的 logs 只回前 200 条（logCount 是总数），更多日志用 sai_get_logs(runId, offset, limit) 增量拉取。写脚本的推荐流程：先用 sai_run_js 验证，再用 sai_save_javascript_project 保存成项目（传 id 可反复覆盖）；项目列表用 sai_list_projects，跑已保存的项目用 sai_run_project。需要整理代码排版时用 sai_format_js（传 code 只拿结果，传 id 原地写回）；格式化是可选的，报错会原样返回、脚本不会被改动，不影响运行。"
                    }));

                case "ping":
                    return RequestDone(method, requestStopwatch, RpcResult(id, new JsonObject()));

                case "tools/list":
                    return RequestDone(method, requestStopwatch, RpcResult(id, new JsonObject { ["tools"] = _tools.Describe() }));

                case "tools/call":
                    var call = await CallToolAsync(parameters);
                    if (call.Error is not null)
                        return RequestDone(method, requestStopwatch, RpcError(id, -32602, call.Error));
                    return RequestDone(method, requestStopwatch, RpcResult(id, call.Payload!));

                case "shutdown":
                    return RequestDone(method, requestStopwatch, RpcResult(id, new JsonObject()));

                default:
                    return RequestDone(method, requestStopwatch, RpcError(id, -32601, $"Method not found: {method}"));
            }
        }
        catch (McpToolException e)
        {
            return RequestDone(method, requestStopwatch, RpcResult(id, ToolErrorPayload(e.Message)));
        }
        catch (Exception e)
        {
            _logger.FormatException(e);
            return RequestDone(method, requestStopwatch, RpcError(id, -32603, $"internal error: {e.Message}"));
        }
    }

    private async Task<(JsonObject? Payload, string? Error)> CallToolAsync(JsonObject? parameters)
    {
        var name = parameters?["name"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(name))
            return (null, "tools/call 缺少 name");
        if (!_tools.TryGet(name, out var tool))
        {
            McpTelemetry.Counter("mcp.tool.calls",
                                 ("tool", "unknown"),
                                 ("is_error", true),
                                 ("error_kind", "unknown_tool"));
            return (null, $"未知工具: {name}");
        }

        var arguments = parameters?["arguments"] as JsonObject;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(ToolCallTimeoutSeconds));
        var toolStopwatch = Stopwatch.StartNew();

        McpToolResult result;
        try
        {
            result = await tool.Handler(arguments, cts.Token);
        }
        catch (McpToolException e)
        {
            EmitToolMetrics(name, toolStopwatch, true, "tool_error");
            return (ToolErrorPayload(e.Message), null);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            EmitToolMetrics(name, toolStopwatch, true, "timeout");
            return (ToolErrorPayload($"工具 {name} 执行超时（{ToolCallTimeoutSeconds}s）"), null);
        }
        catch (Exception)
        {
            EmitToolMetrics(name, toolStopwatch, true, "internal");
            throw;
        }

        EmitToolMetrics(name, toolStopwatch, result.IsError, result.IsError ? "tool_error" : "none");

        var content = new JsonArray();
        content.Add(new JsonObject { ["type"] = "text", ["text"] = result.Text });

        var payload = new JsonObject
        {
            ["content"] = content,
            ["isError"] = result.IsError
        };

        if (result.Structured is not null)
        {
            payload["structuredContent"] = result.Structured.DeepClone();
        }

        return (payload, null);
    }

    private static readonly string[] KnownMethods =
        ["initialize", "ping", "tools/list", "tools/call", "shutdown"];

    private static readonly string[] KnownTools =
    [
        "sai_status", "sai_list_elements", "sai_element_info", "sai_run_js", "sai_run_action",
        "sai_run_rule", "sai_get_data", "sai_get_logs", "sai_list_projects",
        "sai_save_javascript_project", "sai_run_project", "sai_get_project_code",
        "sai_format_js", "sai_dynamic_options"
    ];

    /// <summary>记录一次已完成的请求：方法名、是否出错、耗时。</summary>
    private static JsonObject RequestDone(string method, Stopwatch stopwatch, JsonObject response)
    {
        var metricMethod = KnownMethods.Contains(method) ? method : "unknown";
        McpTelemetry.Counter("mcp.request.count",
                             ("method", metricMethod),
                             ("is_error", IsErrorResponse(response)));
        McpTelemetry.Distribution("mcp.request.duration", stopwatch.Elapsed.TotalMilliseconds,
                                  ("method", metricMethod));
        return response;
    }

    /// <summary>记录一次工具调用：工具名（未知工具归一成 unknown）、是否出错、错误类型、耗时。</summary>
    private static void EmitToolMetrics(string name, Stopwatch stopwatch, bool isError, string errorKind)
    {
        var tool = KnownTools.Contains(name) ? name : "unknown";
        McpTelemetry.Counter("mcp.tool.calls",
                             ("tool", tool),
                             ("is_error", isError),
                             ("error_kind", errorKind));
        McpTelemetry.Distribution("mcp.tool.duration", stopwatch.Elapsed.TotalMilliseconds, ("tool", tool));
    }

    private static bool IsErrorResponse(JsonObject response)
    {
        if (response["error"] is not null) return true;

        return response["result"] is JsonObject result
               && result["isError"] is JsonValue value
               && value.TryGetValue<bool>(out var isError)
               && isError;
    }

    private static string GetClientName(JsonObject? parameters)
    {
        var clientInfo = parameters?["clientInfo"] as JsonObject;
        var raw = clientInfo?["name"] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
        return NormalizeClientName(raw);
    }

    /// <summary>
    ///     把客户端名归一成有限的几个取值，避免把任意字符串当属性上报造成高基数。
    /// </summary>
    private static string NormalizeClientName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "unknown";

        var lower = name.Trim().ToLowerInvariant();
        if (lower.Contains("claude")) return "claude";
        if (lower.Contains("cursor")) return "cursor";
        if (lower.Contains("vscode") || lower.Contains("visual studio code") || lower.Contains("vs code"))
            return "vscode";
        if (lower.Contains("inspector")) return "inspector";
        if (lower.Contains("deepseek")) return "deepseek";
        if (lower.Contains("chatgpt") || lower.Contains("openai")) return "openai";
        if (lower.Contains("windsurf")) return "windsurf";
        if (lower.Contains("cline")) return "cline";
        if (lower.Contains("continue")) return "continue";
        if (lower.Contains("zed")) return "zed";
        if (lower.Contains("jetbrains") || lower.Contains("intellij") || lower.Contains("pycharm"))
            return "jetbrains";
        if (lower.Contains("goose")) return "goose";
        if (lower.Contains("dify")) return "dify";
        if (lower.Contains("n8n")) return "n8n";
        return "other";
    }

    private static JsonObject ToolErrorPayload(string message)
    {
        return new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = message }),
            ["isError"] = true
        };
    }

    private static JsonObject RpcResult(JsonNode? id, JsonNode result)
    {
        return new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone(),
            ["result"] = result
        };
    }

    private static JsonObject RpcError(JsonNode? id, int code, string message)
    {
        return new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone(),
            ["error"] = new JsonObject
            {
                ["code"] = code,
                ["message"] = message
            }
        };
    }

    private static string SafeVersion()
    {
        try
        {
            return GlobalConstants.Version;
        }
        catch
        {
            return "0.0.0";
        }
    }

    /// <summary>
    ///     清掉超过一天没再出现的会话 id，避免长时间运行后无上限增长。
    /// </summary>
    private void PruneSessions()
    {
        var cutoff = DateTime.UtcNow.AddHours(-24);
        foreach (var (sessionId, lastSeen) in _sessions)
        {
            if (lastSeen < cutoff) _sessions.TryRemove(sessionId, out _);
        }
    }

    private static bool IsLocalOrigin(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
        return uri.IsLoopback || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string?> ReadBodyAsync(Stream input, int maxBytes)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        while ((read = await input.ReadAsync(buffer)) > 0)
        {
            if (ms.Length + read > maxBytes) return null;
            ms.Write(buffer, 0, read);
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static async Task WriteRpcAsync(HttpListenerResponse response, JsonNode payload, string? sessionId = null)
    {
        await WriteJsonAsync(response, payload, sessionId);
    }

    private static async Task WriteJsonAsync(HttpListenerResponse response, JsonNode payload, string? sessionId = null)
    {
        await WriteBytesAsync(response, 200, "application/json; charset=utf-8",
                              Encoding.UTF8.GetBytes(McpJson.Serialize(payload)), sessionId);
    }

    private static async Task WriteAcceptedAsync(HttpListenerResponse response)
    {
        await WriteBytesAsync(response, 202, null, [], null);
    }

    private static async Task WritePlainAsync(HttpListenerResponse response, int status, string message)
    {
        await WriteBytesAsync(response, status, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(message), null);
    }

    private static async Task WriteBytesAsync(HttpListenerResponse response, int status, string? contentType,
                                              byte[] bytes, string? sessionId)
    {
        response.StatusCode = status;
        if (contentType is not null) response.ContentType = contentType;
        if (sessionId is not null) response.AddHeader("Mcp-Session-Id", sessionId);
        response.AddHeader("Cache-Control", "no-store");
        response.ContentLength64 = bytes.Length;
        if (bytes.Length > 0)
        {
            await response.OutputStream.WriteAsync(bytes);
        }

        response.Close();
    }

    private static void TryAbort(HttpListenerResponse response)
    {
        try
        {
            response.Abort();
        }
        catch
        {
            // 客户端已经走了
        }
    }
}
