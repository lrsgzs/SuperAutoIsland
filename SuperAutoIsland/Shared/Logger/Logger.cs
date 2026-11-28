namespace SuperAutoIsland.Shared.Logger;

/// <summary>
///     日志
/// </summary>
/// <param name="name">区域名称</param>
/// <param name="showTime">控制台是否显示时间（仅主机 Logger 未就绪时使用）</param>
/// <param name="theme">主题（仅主机 Logger 未就绪时使用）</param>
public class Logger(string name, bool showTime = true, Theme? theme = null)
{
    public static readonly RootLogger Root = new();

    public readonly string Name = name;
    public bool ShowTime = showTime;
    public Theme Theme = theme ?? DefaultThemes.Default;
    public bool Strip = false;
    public bool CancelPending = false;

    /// <summary>
    ///     基本日志函数
    /// </summary>
    /// <param name="level">日志等级</param>
    /// <param name="messages">消息</param>
    public void BaseLog(string level, params object[] messages)
    {
        level = level.ToUpperInvariant();

        var messageList = messages
            .Select(e => e.ToString() ?? "");

        var hostLogger = Root.GetHostLogger(Name);

        if (hostLogger is not null)
        {
            // 补发在主机就绪前缓冲的日志
            Root.FlushPendingHostLogs();
        }

        foreach (var message in messageList)
        {
            // 写入根 logger
            Root.AddLog(new LogData
            {
                Scope = Name,
                Level = level,
                Message = message,
                Time = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}"
            });

            var text = Strip && message.Length > 256 ? message[..250] + "..." : message;

            if (hostLogger is null)
            {
                // 早加载，主机 Logger 还没初始化
                WriteConsole(level, text);

                if (!CancelPending)
                {
                    Root.EnqueuePendingHostLog(Name, level, text);
                }
                continue;
            }

            Root.LogToHost(hostLogger, level, text);
        }
    }

    /// <summary>
    ///     本地控制台输出
    /// </summary>
    private void WriteConsole(string level, string message)
    {
        if (OperatingSystem.IsAndroid())
        {
            return;
        }

        Console.ForegroundColor = Theme[level];

        Console.Write($"[{Name}] ");
        if (ShowTime)
        {
            Console.Write($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] ");
        }

        Console.WriteLine($"[{level}]");

        Console.ResetColor();

        Console.WriteLine(message);
    }

    public void Log(params object[] message)
    {
        BaseLog("INFO", message);
    }

    public void Info(params object[] message)
    {
        BaseLog("INFO", message);
    }

    public void Warn(params object[] message)
    {
        BaseLog("WARN", message);
    }

    public void Error(params object[] message)
    {
        BaseLog("ERROR", message);
    }

    public void Debug(params object[] message)
    {
        BaseLog("DEBUG", message);
    }

    /// <summary>
    ///     渲染 Exception
    /// </summary>
    public void FormatException(Exception exception)
    {
        var exceptionType = exception.GetType().ToString();
        Error($"{exceptionType}: {exception.Message}\nStackTrace:\n{exception.StackTrace}");
    }
}

/// <summary>
///     日志
/// </summary>
/// <param name="showTime">控制台是否显示时间（仅主机 Logger 未就绪时使用）</param>
/// <param name="theme">主题（仅主机 Logger 未就绪时使用）</param>
/// <typeparam name="TObject">日志所在对象</typeparam>
public class Logger<TObject>(bool showTime = true, Theme? theme = null)
    : Logger(typeof(TObject).ToString(), showTime, theme);
