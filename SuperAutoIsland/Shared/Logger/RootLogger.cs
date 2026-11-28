using ClassIsland.Shared;
using CommunityToolkit.Mvvm.ComponentModel;
using DynamicData;
using Microsoft.Extensions.Logging;

namespace SuperAutoIsland.Shared.Logger;

/// <summary>
///     日志信息
/// </summary>
public partial class LogData : ObservableRecipient
{
    /// <summary>
    ///     等级
    /// </summary>
    [ObservableProperty]
    private string _level = "NONE";

    /// <summary>
    ///     消息内容
    /// </summary>
    [ObservableProperty]
    private string _message = "";

    /// <summary>
    ///     区域
    /// </summary>
    [ObservableProperty]
    private string _scope = "";

    /// <summary>
    ///     时间
    /// </summary>
    [ObservableProperty]
    private string _time = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}";

    /// <summary>
    ///     转字符串
    /// </summary>
    public override string ToString()
    {
        return $"[{Scope}] [{Time}] [{Level}] {Message}";
    }
}

/// <summary>
///     根日志
/// </summary>
public class RootLogger : ObservableObject
{
    /// <summary>
    ///     最大日志量
    /// </summary>
    private const int MaxLogEntries = 1000;

    /// <summary>
    ///     最多缓冲的日志条数
    /// </summary>
    private const int MaxPendingHostLogs = 256;

    private readonly Lock _hostLoggerLock = new();
    private readonly Lock _pendingHostLogsLock = new();
    private readonly Dictionary<string, ILogger> _hostLoggers = new();
    private readonly List<(string Scope, string Level, string Message)> _pendingHostLogs = new();

    public readonly SourceList<LogData> LogDataList = new();

    /// <summary>
    ///     添加日志
    /// </summary>
    /// <param name="data">日志数据</param>
    public void AddLog(LogData data)
    {
        LogDataList.Add(data);
        while (LogDataList.Count > MaxLogEntries)
        {
            LogDataList.RemoveAt(0);
        }

        OnPropertyChanged();
    }

    /// <summary>
    ///     清空日志
    /// </summary>
    public void ClearLogs()
    {
        LogDataList.Clear();
        OnPropertyChanged();
    }

    /// <summary>
    ///     获取主机 Logger，主机未就绪时返回 null
    /// </summary>
    /// <param name="scope">区域名称</param>
    public ILogger? GetHostLogger(string scope)
    {
        var factory = HostLoggerFactory;
        if (factory is null)
        {
            return null;
        }

        lock (_hostLoggerLock)
        {
            if (_hostLoggers.TryGetValue(scope, out var hostLogger))
            {
                return hostLogger;
            }

            try
            {
                hostLogger = factory.CreateLogger(scope);
                _hostLoggers[scope] = hostLogger;
                return hostLogger;
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    ///     缓冲主机就绪前的日志。主机就绪后由任意 Logger 的下一次日志触发补发。
    /// </summary>
    /// <param name="scope">区域名称</param>
    /// <param name="level">日志等级</param>
    /// <param name="message">消息</param>
    public void EnqueuePendingHostLog(string scope, string level, string message)
    {
        lock (_pendingHostLogsLock)
        {
            if (_pendingHostLogs.Count >= MaxPendingHostLogs)
            {
                _pendingHostLogs.RemoveAt(0);
            }

            _pendingHostLogs.Add((scope, level, message));
        }
    }

    /// <summary>
    ///     补发主机就绪前的日志
    /// </summary>
    public void FlushPendingHostLogs()
    {
        List<(string Scope, string Level, string Message)> pendingHostLogs;
        lock (_pendingHostLogsLock)
        {
            if (_pendingHostLogs.Count == 0)
            {
                return;
            }

            pendingHostLogs = new List<(string Scope, string Level, string Message)>(_pendingHostLogs);
            _pendingHostLogs.Clear();
        }

        foreach (var (scope, level, message) in pendingHostLogs)
        {
            var hostLogger = GetHostLogger(scope);
            if (hostLogger is null)
            {
                continue;
            }

            LogToHost(hostLogger, level, message);
        }
    }

    /// <summary>
    ///     转发到主机 Logger
    /// </summary>
    public void LogToHost(ILogger hostLogger, string level, string message)
    {
        try
        {
            hostLogger.Log(ToHostLogLevel(level), message);
        }
        catch
        {
            // 忽略即可
        }
    }

    /// <summary>
    ///     主机 Logger 工厂
    /// </summary>
    private ILoggerFactory? HostLoggerFactory
    {
        get
        {
            var cachedFactory = Volatile.Read(ref field);
            if (cachedFactory is not null)
            {
                return cachedFactory;
            }

            try
            {
                var factory = IAppHost.TryGetService<ILoggerFactory>();
                if (factory is null)
                {
                    return null;
                }

                var existingFactory = Interlocked.CompareExchange(ref field, factory, null);
                return existingFactory ?? factory;
            }
            catch
            {
                return null;
            }
        }
    }

    private static LogLevel ToHostLogLevel(string level)
    {
        return level switch
        {
            "TRACE"               => LogLevel.Trace,
            "DEBUG"               => LogLevel.Debug,
            "INFO"                => LogLevel.Information,
            "WARN"                => LogLevel.Warning,
            "ERROR"               => LogLevel.Error,
            "FATAL" or "CRITICAL" => LogLevel.Critical,
            _                     => LogLevel.Information
        };
    }
}