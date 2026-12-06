using System.Reflection;
using Sentry;
using SuperAutoIsland.Shared;
using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Services.Mcp;

/// <summary>
///     MCP 指标上报（Sentry Metrics）。
/// </summary>
/// <remarks>
///     Sentry .NET 的指标 API 只挂在全局 <see cref="SentrySdk.Metrics" /> 上，而全局 Hub 会和其他插件
///     （同一 AssemblyLoadContext 里的 Sentry.dll）互相顶掉——本插件因此一直用私有的
///     <see cref="SentryClient" /> 上报异常，不走 SentrySdk.Init。
///     这里用反射构造一个只属于本插件的内部 Hub 实例（Sentry 7.1.0 已锁版本），
///     复用它的指标 emitter 完成序列化/批量/属性补全，同时不触碰全局状态。
///     Hub 的构造函数有 9 个参数，除 options 和 client 外的 7 个只服务其它功能，
///     这里全部传 null——我们只使用 Metrics 和 FlushAsync，不调用 Hub 的其它成员。
///     任何一步不符合预期（版本/类型/签名）都只关闭指标，不影响插件启动。
/// </remarks>
public static class McpTelemetry
{
    private static readonly Logger Logger = new("McpTelemetry");
    private static readonly object Sync = new();

    private static readonly bool DebugEnabled =
        Environment.GetEnvironmentVariable("SAI_MCP_TELEMETRY_DEBUG") == "1";

    private static object? _hub;
    private static SentryMetricEmitter? _emitter;
    private static MethodInfo? _flushAsync;
    private static MethodInfo? _emitterDispose;
    private static bool _initialized;
    private static bool _emitErrorLogged;

    /// <summary>指标管线是否可用。</summary>
    public static bool IsEnabled => Volatile.Read(ref _emitter) is not null;

    /// <summary>
    ///     用插件自己的 <see cref="SentryClient" /> 初始化指标管线。失败时静默关闭指标。
    /// </summary>
    public static void Initialize(SentryClient client, SentryOptions options)
    {
        lock (Sync)
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                var assembly = typeof(SentrySdk).Assembly;
                var version = assembly.GetName().Version;
                if (version is null || version.Major != 7 || version.Minor != 1)
                {
                    Logger.Warn($"Sentry 版本为 {version}，与适配的 7.1.x 不符，MCP 指标已关闭。");
                    return;
                }

                var hubType = assembly.GetType("Sentry.Internal.Hub");
                var ctor = hubType?.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                                 .FirstOrDefault(c =>
                                 {
                                     var parameters = c.GetParameters();
                                     return parameters.Length == 9
                                            && parameters[0].ParameterType == typeof(SentryOptions)
                                            && parameters[1].ParameterType == typeof(ISentryClient);
                                 });
                if (hubType is null || ctor is null)
                {
                    Logger.Warn("未找到 Sentry 内部 Hub 构造函数，MCP 指标已关闭。");
                    return;
                }

                var hub = ctor.Invoke(new object?[]
                {
                    options, client, null, null, null, null, null, null, null
                });
                var emitter = hubType.GetProperty("Metrics", BindingFlags.Public | BindingFlags.Instance)?
                                      .GetValue(hub) as SentryMetricEmitter;
                if (emitter is null)
                {
                    Logger.Warn("Sentry Hub 未提供指标 emitter，MCP 指标已关闭。");
                    return;
                }

                _flushAsync = hubType.GetMethod("FlushAsync", BindingFlags.Public | BindingFlags.Instance,
                                                null, [typeof(TimeSpan)], null);
                _emitterDispose = emitter.GetType()
                                         .GetMethod("Dispose", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

                _hub = hub;
                _emitter = emitter;
                Logger.Info("MCP 指标管线已就绪（反射内部 Hub）。");
            }
            catch (Exception e)
            {
                _hub = null;
                _emitter = null;
                Logger.Warn($"MCP 指标初始化失败，指标上报已关闭：{e.GetType().Name}: {e.Message}");
            }
        }
    }

    /// <summary>计数 +1。</summary>
    public static void Counter(string name, params (string Key, object Value)[] attributes)
    {
        var emitter = Volatile.Read(ref _emitter);
        if (emitter is null || !TelemetryAllowed()) return;

        try
        {
            emitter.EmitCounter(name, 1L, ToPairs(attributes), null);
            DebugLog($"counter {name}");
        }
        catch (Exception e)
        {
            LogEmitError(name, e);
        }
    }

    /// <summary>设置一个瞬时值。</summary>
    public static void Gauge(string name, long value, params (string Key, object Value)[] attributes)
    {
        var emitter = Volatile.Read(ref _emitter);
        if (emitter is null || !TelemetryAllowed()) return;

        try
        {
            emitter.EmitGauge(name, value, MeasurementUnit.None, ToPairs(attributes), null);
            DebugLog($"gauge {name}={value}");
        }
        catch (Exception e)
        {
            LogEmitError(name, e);
        }
    }

    /// <summary>记录一个耗时（毫秒）。</summary>
    public static void Distribution(string name, double milliseconds,
                                    params (string Key, object Value)[] attributes)
    {
        var emitter = Volatile.Read(ref _emitter);
        if (emitter is null || !TelemetryAllowed()) return;

        try
        {
            emitter.EmitDistribution(name, milliseconds, MeasurementUnit.Duration.Millisecond,
                                     ToPairs(attributes), null);
            DebugLog($"distribution {name}={milliseconds:F1}ms");
        }
        catch (Exception e)
        {
            LogEmitError(name, e);
        }
    }

    /// <summary>把缓冲中的指标立即发出去（退出时调用）。</summary>
    public static void Flush()
    {
        try
        {
            var hub = _hub;
            var flushAsync = _flushAsync;
            if (hub is null || flushAsync is null) return;
            if (flushAsync.Invoke(hub, [TimeSpan.FromSeconds(3)]) is Task task)
            {
                task.Wait(TimeSpan.FromSeconds(5));
            }
        }
        catch (Exception e)
        {
            DebugLog($"flush 失败：{e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>刷新指标并停止后台批量定时器。之后继续 emit 会静默忽略。</summary>
    public static void Shutdown()
    {
        lock (Sync)
        {
            try
            {
                Flush();
                _emitterDispose?.Invoke(Volatile.Read(ref _emitter), null);
            }
            catch (Exception e)
            {
                DebugLog($"关闭指标管线失败：{e.GetType().Name}: {e.Message}");
            }
            finally
            {
                _hub = null;
                _emitter = null;
                _flushAsync = null;
                _emitterDispose = null;
            }
        }
    }

    private static bool TelemetryAllowed() =>
        GlobalConstants.Configs.MainConfig?.Data.EnableSentry == true;

    private static KeyValuePair<string, object>[] ToPairs((string Key, object Value)[] attributes)
    {
        if (attributes.Length == 0) return [];
        var pairs = new KeyValuePair<string, object>[attributes.Length];
        for (var i = 0; i < attributes.Length; i++)
            pairs[i] = new KeyValuePair<string, object>(attributes[i].Key, attributes[i].Value);
        return pairs;
    }

    private static void LogEmitError(string name, Exception e)
    {
        if (_emitErrorLogged) return;
        _emitErrorLogged = true;
        Logger.Warn($"MCP 指标发送失败（{name}）：{e.GetType().Name}: {e.Message}");
    }

    private static void DebugLog(string message)
    {
        if (DebugEnabled) Logger.Debug($"[MCP-TELEMETRY] {message}");
    }
}