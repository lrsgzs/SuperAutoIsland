using SuperAutoIsland.Enums;

namespace SuperAutoIsland.Services.ProjectExchange;

/// <summary>
///     项目包（.saip）的格式定义。
/// </summary>
/// <remarks>
///     项目包就是一个 zip：清单负责在反序列化项目之前做识别和版本判断，
///     project.json 是项目的唯一真源，其余条目只是项目引用的附属文件。
/// </remarks>
public static class ProjectPackageFormat
{
    /// <summary>
    ///     文件扩展名
    /// </summary>
    public const string Extension = ".saip";

    /// <summary>
    ///     清单里的格式标识
    /// </summary>
    public const string FormatId = "sai-project";

    /// <summary>
    ///     当前支持的格式版本
    /// </summary>
    public const int CurrentVersion = 1;

    /// <summary>
    ///     清单条目名
    /// </summary>
    public const string ManifestEntry = "manifest.json";

    /// <summary>
    ///     项目条目名
    /// </summary>
    public const string ProjectEntry = "project.json";

    /// <summary>
    ///     Blockly 工作区条目名
    /// </summary>
    public const string WorkspaceEntry = "workspace.json";

    /// <summary>
    ///     JavaScript 代码条目名
    /// </summary>
    public const string ScriptEntry = "script.js";

    /// <summary>
    ///     允许的最大条目数
    /// </summary>
    public const int MaxEntries = 100;

    /// <summary>
    ///     单个条目解压后的最大字节数
    /// </summary>
    public const long MaxEntryBytes = 8L * 1024 * 1024;

    /// <summary>
    ///     整个包解压后的最大字节数
    /// </summary>
    public const long MaxTotalBytes = 32L * 1024 * 1024;

    /// <summary>
    ///     项目类型对应的中文名，用于提示文案。
    /// </summary>
    /// <param name="type">项目类型</param>
    /// <returns>类型的中文名</returns>
    public static string GetTypeName(ProjectsType type)
    {
        return type switch
        {
            ProjectsType.BlocklyAction    => "Blockly 行动",
            ProjectsType.JavaScriptAction => "JavaScript 行动",
            ProjectsType.CiRuleset        => "可复用的规则集",
            ProjectsType.CiActionSet      => "可复用的行动组",
            _                             => "未知类型"
        };
    }
}

/// <summary>
///     项目包本身有问题（不是 .saip、版本过新、内容损坏等）时抛出的异常。
///     <para>这类异常的消息是直接给用户看的，不需要再包一层提示。</para>
/// </summary>
public sealed class ProjectPackageException(string message) : Exception(message);
