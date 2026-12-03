namespace SuperAutoIsland.Enums;

/// <summary>
/// 项目选择对话框的倒计时模式。
/// </summary>
public enum SelectingCountdownMode
{
    /// <summary>
    ///     可交互前倒计时：倒计时期间拦截包括关闭在内的交互，结束后恢复。
    /// </summary>
    Enable,

    /// <summary>
    ///     默认交互倒计时：倒计时期间可正常交互，结束后自动选择默认项。
    /// </summary>
    AutoDefault
}
