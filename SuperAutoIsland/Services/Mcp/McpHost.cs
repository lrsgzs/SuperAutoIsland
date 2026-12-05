using System.Net;

using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Services.Mcp;

/// <summary>
///     MCP 端点宿主：在独立端口上跑一个 HttpListener 循环。
/// </summary>
/// <remarks>
///     由 <see cref="SaiMcpServer" /> 持有，与 Blockly 前端的 <see cref="SaiServer" /> 分属两个服务：
///     MCP 可以单独开关、单独指定端口，也不会和静态文件/WebSocket 抢路径。
///     只把 <c>/mcp</c> 前缀的请求交给 <see cref="McpServer" />，其余路径回 404。
/// </remarks>
public sealed class McpHost : IDisposable
{
    private readonly string _port;
    private readonly Logger _logger;
    private readonly McpServer _server;
    private HttpListener? _listener;
    private bool _isRunning;

    /// <summary>
    ///     创建 MCP 宿主（尚未开始监听，需调用 <see cref="TryStart" />）。
    /// </summary>
    /// <param name="port">监听端口（字符串，来自设置）</param>
    /// <param name="server">MCP 协议层</param>
    /// <param name="logger">日志</param>
    public McpHost(string port, McpServer server, Logger logger)
    {
        _port = port?.Trim() ?? "";
        _server = server;
        _logger = logger;
        Url = int.TryParse(_port, out var parsed)
            ? $"http://localhost:{parsed}/"
            : $"http://localhost:{port}/";
    }

    /// <summary>监听地址，例如 <c>http://localhost:21879/</c>。</summary>
    public string Url { get; }

    /// <summary>MCP 端点地址，例如 <c>http://localhost:21879/mcp</c>。</summary>
    public string Endpoint => Url + "mcp";

    /// <summary>是否已在监听。</summary>
    public bool IsRunning => _isRunning;

    /// <summary>
    ///     尝试开始监听。端口非法或被占用时返回 false 并记录错误，不抛异常（不影响宿主启动）。
    /// </summary>
    public bool TryStart()
    {
        if (!int.TryParse(_port, out var port) || port is < 1 or > 65535)
        {
            _logger.Error($"MCP 服务器端口无效：{_port}");
            return false;
        }

        try
        {
            _listener = new HttpListener();
            // HttpListener 按 Host 头匹配前缀：localhost 与 127.0.0.1 都注册，客户端用哪个都能连
            _listener.Prefixes.Add($"http://localhost:{port}/");
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
        }
        catch (Exception e)
        {
            _logger.Error($"MCP 服务器启动失败（端口 {port}）：{e.Message}");
            try
            {
                _listener?.Close();
            }
            catch
            {
                // 忽略关闭时的二次异常
            }

            _listener = null;
            return false;
        }

        _isRunning = true;
        _logger.Info($"MCP 服务器已启动：{Endpoint}");
        return true;
    }

    /// <summary>
    ///     接收循环。由 <see cref="TryStart" /> 成功后调用，停止后自行退出。
    /// </summary>
    public async Task ServeAsync()
    {
        while (_isRunning && _listener is not null)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (HttpListenerException ex) when (ex.ErrorCode == 995)
            {
                // 服务已停止
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (InvalidOperationException)
            {
                break;
            }
            catch (Exception e)
            {
                _logger.FormatException(e);
                continue;
            }

            if (context.Request.Url?.LocalPath.StartsWith("/mcp", StringComparison.OrdinalIgnoreCase) != true)
            {
                _ = RejectAsync(context);
                continue;
            }

            _ = _server.HandleAsync(context);
        }
    }

    /// <summary>
    ///     停止并释放监听。
    /// </summary>
    public void Dispose()
    {
        _isRunning = false;
        var listener = _listener;
        _listener = null;
        if (listener is null) return;

        try
        {
            if (listener.IsListening)
            {
                listener.Stop();
            }
        }
        catch
        {
            // 停止过程中的异常不影响关闭流程
        }

        try
        {
            listener.Close();
        }
        catch
        {
            // 忽略
        }
    }

    private static async Task RejectAsync(HttpListenerContext context)
    {
        try
        {
            context.Response.StatusCode = 404;
            context.Response.ContentType = "text/plain; charset=utf-8";
            var body = "MCP endpoint is /mcp"u8.ToArray();
            context.Response.ContentLength64 = body.Length;
            await context.Response.OutputStream.WriteAsync(body);
        }
        catch
        {
            // 连接可能已被对端关闭
        }
        finally
        {
            try
            {
                context.Response.Close();
            }
            catch
            {
                // 忽略
            }
        }
    }
}
