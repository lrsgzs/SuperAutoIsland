using System.Text.Json.Nodes;
using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Services.Mcp;

/// <summary>
///     工具执行时需要的依赖。
/// </summary>
/// <param name="Runner">行动/规则/数据运行器</param>
/// <param name="BlocklyRunner">JavaScript 运行器</param>
/// <param name="Logger">日志</param>
public sealed class McpToolContext(
    SaiBlockRunner runner,
    BlocklyRunner.BlocklyRunner blocklyRunner,
    Logger logger)
{
    /// <summary>行动/规则/数据运行器</summary>
    public SaiBlockRunner Runner { get; } = runner;

    /// <summary>JavaScript 运行器</summary>
    public BlocklyRunner.BlocklyRunner BlocklyRunner { get; } = blocklyRunner;

    /// <summary>日志</summary>
    public Logger Logger { get; } = logger;

    /// <summary>
    ///     MCP 端点的实际运行状态，由 <see cref="SaiMcpServer" /> 写入；宿主外单独构造时为 null。
    /// </summary>
    public McpRuntimeStatus? Status { get; set; }
}

/// <summary>
///     MCP 端点运行状态快照。
/// </summary>
/// <param name="Enabled">设置里是否启用</param>
/// <param name="Running">是否实际在监听</param>
/// <param name="Port">配置的端口</param>
/// <param name="Endpoint">实际端点；未监听时为 null</param>
public sealed record McpRuntimeStatus(bool Enabled, bool Running, string Port, string? Endpoint);

/// <summary>
///     一个 MCP 工具。
/// </summary>
/// <param name="Name">工具名（agent 调用时用）</param>
/// <param name="Description">给 agent 看的说明</param>
/// <param name="InputSchema">JSON Schema 形式的参数定义</param>
/// <param name="Handler">执行体</param>
public sealed record McpTool(
    string Name,
    string Description,
    JsonObject InputSchema,
    Func<JsonObject?, CancellationToken, Task<McpToolResult>> Handler);

/// <summary>
///     工具执行结果。结构化结果会同时以 <c>structuredContent</c> 返回。
/// </summary>
/// <param name="Text">文本结果（给不支持结构化内容的客户端）</param>
/// <param name="IsError">是否是业务错误</param>
/// <param name="Structured">结构化结果</param>
public sealed record McpToolResult(string Text, bool IsError = false, JsonNode? Structured = null);

/// <summary>
///     工具参数错误：会被转成 <c>isError: true</c> 的工具结果，而不是 JSON-RPC 错误。
/// </summary>
public sealed class McpToolException(string message) : Exception(message);

/// <summary>
///     工具注册表。
/// </summary>
public sealed class McpToolRegistry
{
    private readonly Dictionary<string, McpTool> _tools = new(StringComparer.Ordinal);

    /// <summary>
    ///     注册全部内置工具。
    /// </summary>
    /// <param name="context">工具依赖</param>
    public McpToolRegistry(McpToolContext context)
    {
        foreach (var tool in McpTools.Build(context))
        {
            _tools[tool.Name] = tool;
        }
    }

    /// <summary>已注册的工具名。</summary>
    public IEnumerable<string> Names => _tools.Keys;

    /// <summary>已注册的工具（设置页的调试界面用）。</summary>
    public IEnumerable<McpTool> Values => _tools.Values;

    /// <summary>
    ///     取一个工具。
    /// </summary>
    public bool TryGet(string name, out McpTool tool) => _tools.TryGetValue(name, out tool!);

    /// <summary>
    ///     生成 <c>tools/list</c> 的 tools 数组。
    /// </summary>
    public JsonArray Describe()
    {
        var array = new JsonArray();
        foreach (var tool in _tools.Values)
        {
            array.Add(new JsonObject
            {
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["inputSchema"] = tool.InputSchema.DeepClone()
            });
        }

        return array;
    }
}
