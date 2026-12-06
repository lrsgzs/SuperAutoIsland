using SuperAutoIsland.Shared;
using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Services;

/// <summary>
///     MCP 服务器（独立服务）。
/// </summary>
/// <remarks>
///     与 <see cref="SaiServer" /> 完全解耦：自己持有协议层 <see cref="Mcp.McpServer" /> 和独立端口的
///     <see cref="Mcp.McpHost" />，由 <see cref="Start" /> 按设置启动，插件退出时 <see cref="Dispose" />。
///     这样 MCP 的开关/端口/生命周期都不牵动 Blockly 前端所在的 <see cref="SaiServer" />。
/// </remarks>
public sealed class SaiMcpServer : IDisposable
{
    private readonly Logger<SaiMcpServer> _logger = new();
    private readonly Mcp.McpServer _server;
    private Mcp.McpHost? _host;
    private bool _started;

    /// <summary>
    ///     创建 MCP 服务（此时尚未监听，需调用 <see cref="Start" />）。
    /// </summary>
    /// <param name="runner">行动/规则/数据运行器</param>
    /// <param name="blocklyRunner">JavaScript 运行器</param>
    public SaiMcpServer(SaiBlockRunner runner, BlocklyRunner.BlocklyRunner blocklyRunner)
    {
        _server = new Mcp.McpServer(runner, blocklyRunner, _logger);
    }

    /// <summary>设置里是否启用了 MCP。</summary>
    public bool Enabled { get; private set; }

    /// <summary>设置里配置的 MCP 端口。</summary>
    public string Port { get; private set; } = "";

    /// <summary>是否已在监听。</summary>
    public bool IsRunning => _host?.IsRunning == true;

    /// <summary>实际监听中的 MCP 端点；未启动时为 null。</summary>
    public string? Endpoint => _host?.Endpoint;

    /// <summary>已注册的工具（设置页的调试界面用）。</summary>
    public IEnumerable<Mcp.McpTool> Tools => _server.Tools;

    /// <summary>
    ///     直接调用一个工具，供设置页的调试界面使用。不需要 MCP 端点处于监听状态。
    /// </summary>
    public Task<Mcp.McpToolResult> InvokeToolAsync(string name, System.Text.Json.Nodes.JsonObject? arguments,
                                                   CancellationToken cancellationToken = default) =>
        _server.InvokeToolAsync(name, arguments, cancellationToken);

    /// <summary>
    ///     按主设置启动。未启用或端口不可用时只记日志，不抛异常。
    /// </summary>
    public void Start()
    {
        if (_started) return;
        _started = true;

        var config = GlobalConstants.Configs.MainConfig?.Data;
        Enabled = config?.EnableMcpServer ?? false;
        Port = string.IsNullOrWhiteSpace(config?.McpServerPort) ? "21879" : config!.McpServerPort.Trim();

        Mcp.McpTelemetry.Gauge("mcp.enabled", Enabled ? 1 : 0);

        if (!Enabled)
        {
            Mcp.McpTelemetry.Counter("mcp.server.started", ("result", "disabled"));
            _logger.Info("MCP 服务器未启用（可在设置中开启）");
            PublishStatus();
            return;
        }

        var host = new Mcp.McpHost(Port, _server, _logger);
        if (host.TryStart())
        {
            _host = host;
            Mcp.McpTelemetry.Counter("mcp.server.started", ("result", "started"));
            _ = host.ServeAsync();
        }
        else
        {
            host.Dispose();
            Mcp.McpTelemetry.Counter("mcp.server.started", ("result", "start_failed"));
            _logger.Warn("MCP 服务器未能启动，MCP 端点不可用");
        }

        PublishStatus();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Enabled) Mcp.McpTelemetry.Gauge("mcp.sessions.active", 0);

        _host?.Dispose();
        _host = null;
        _server.Dispose();
        _logger.Info("MCP 服务器已停止");
    }

    /// <summary>把运行状态同步给 <c>sai_status</c> 工具。</summary>
    private void PublishStatus()
    {
        _server.SetRuntimeStatus(new Mcp.McpRuntimeStatus(Enabled, IsRunning, Port, Endpoint));
    }
}
