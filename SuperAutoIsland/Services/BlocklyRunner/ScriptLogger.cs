using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Services.BlocklyRunner;

/// <summary>
///     暴露给脚本的 <c>logger</c>：和 <see cref="ScriptConsoleSink" /> 一样双写——
///     既进插件日志，也走运行日志回流口，这样编辑器/MCP 也能拿到 logger.info 的输出。
/// </summary>
/// <param name="inner">写插件日志用的 logger</param>
/// <param name="logSink">日志回流口，见 <see cref="BlocklyRunner.RunJavaScript" />（参数：等级、内容）</param>
public sealed class ScriptLogger(Logger inner, Action<string, string>? logSink = null)
{
    public void debug(object? message, params object?[] args) => Write("DEBUG", message, args);

    public void info(object? message, params object?[] args) => Write("INFO", message, args);

    public void warn(object? message, params object?[] args) => Write("WARN", message, args);

    public void error(object? message, params object?[] args) => Write("ERROR", message, args);

    private void Write(string level, object? message, object?[] args)
    {
        var text = Format(message, args);
        inner.BaseLog(level, text);
        logSink?.Invoke(level, text);
    }

    /// <summary>
    ///     按 console 的惯例做最简单的拼接：多余参数用空格接在正文后面。
    /// </summary>
    private static string Format(object? message, object?[] args)
    {
        var text = message?.ToString() ?? "null";
        return args.Length == 0
                   ? text
                   : string.Join(" ", args.Select(arg => arg?.ToString() ?? "null").Prepend(text));
    }
}
