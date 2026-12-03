namespace SuperAutoIsland.Shared;

/// <summary>
///     彩蛋开关的统一入口。所有彩蛋内容都应经由这里判断是否展示，避免各处分别读取配置而出现不一致。
/// </summary>
public static class EasterEggs
{
    /// <summary>
    ///     彩蛋是否启用。配置尚未加载（如设计时）时按未启用处理。
    /// </summary>
    public static bool Enabled => GlobalConstants.Configs.MainConfig?.Data.EnableEasterEggs == true;

    /// <summary>
    ///     彩蛋启用时返回 <paramref name="egg" />，否则返回 <paramref name="normal" />。
    /// </summary>
    /// <param name="normal">未启用彩蛋时的文案</param>
    /// <param name="egg">启用彩蛋时的文案</param>
    public static string Pick(string normal, string egg)
    {
        return Enabled ? egg : normal;
    }
}