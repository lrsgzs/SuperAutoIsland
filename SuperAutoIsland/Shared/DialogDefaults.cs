namespace SuperAutoIsland.Shared;

/// <summary>
///     对话框积木的默认文案。积木字段默认值与运行时模型默认值共用此处，
///     保证 Blockly 中看到的默认值与反序列化缺省字段时的取值一致。
/// </summary>
public static class DialogDefaults
{
    /// <summary>
    ///     文本输入对话框的标题
    /// </summary>
    public static string TextHeader => EasterEggs.Pick("输入文本...", "运行世界式...");

    /// <summary>
    ///     文本输入对话框的消息
    /// </summary>
    public static string TextMessage => EasterEggs.Pick("请输入文本。", "请输入要运行的世界式。");

    /// <summary>
    ///     文本输入对话框的默认文本
    /// </summary>
    public static string TextDefaultText => EasterEggs.Pick(string.Empty, "世界式·反转「归约」");

    /// <summary>
    ///     项目选择对话框的标题
    /// </summary>
    public static string SelectingHeader => EasterEggs.Pick("选择一项...", "ChooseOne...");

    /// <summary>
    ///     项目选择对话框的消息
    /// </summary>
    public static string SelectingMessage => EasterEggs.Pick("请选择一个项目。", "请选择你的心向之物。");

    /// <summary>
    ///     项目选择对话框的默认键
    /// </summary>
    public static string SelectingDefault => EasterEggs.Pick(string.Empty, "sandrone");

    /// <summary>
    ///     YesNo 对话框的标题
    /// </summary>
    public static string YesNoHeader => "做出您的选择...";

    /// <summary>
    ///     YesNo 对话框的消息
    /// </summary>
    public static string YesNoMessage => EasterEggs.Pick("您是否同意..", "确定要接纳「错谬」吗？");
}