using SuperAutoIsland.Models;

namespace SuperAutoIsland.Services.ProjectExchange;

/// <summary>
///     导入方式。
/// </summary>
public enum ProjectImportMode
{
    /// <summary>
    ///     新建副本：分配新的项目 ID，不动已有的同 ID 项目。
    /// </summary>
    NewCopy,

    /// <summary>
    ///     覆盖：替换同 ID 的已有项目，保留项目 ID，指向它的行动/规则继续生效。
    /// </summary>
    Overwrite
}

/// <summary>
///     从项目包里读出来的内容：已经反序列化的项目对象，加上它的附属文件。
///     <para>此时项目还没有写进配置，调用方可以先用它做预览和冲突判定。</para>
/// </summary>
public sealed class ProjectPackage
{
    /// <summary>
    ///     清单
    /// </summary>
    public required ProjectPackageManifest Manifest { get; init; }

    /// <summary>
    ///     项目
    /// </summary>
    public required Project Project { get; init; }

    /// <summary>
    ///     Blockly 工作区数据（非 Blockly 项目为 <c>{}</c>）
    /// </summary>
    public string Workspace { get; init; } = "{}";

    /// <summary>
    ///     项目引用的 JavaScript 代码（没有时为脚本模板）
    /// </summary>
    public string Script { get; init; } = string.Empty;
}
