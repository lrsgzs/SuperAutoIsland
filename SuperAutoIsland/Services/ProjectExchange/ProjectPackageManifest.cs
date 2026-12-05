using System.Text.Json.Serialization;

namespace SuperAutoIsland.Services.ProjectExchange;

/// <summary>
///     项目包清单。
/// </summary>
/// <remarks>
///     只放「不解析 project.json 就需要知道」的信息：格式/版本要在反序列化之前判断，
///     项目 ID 用来在导入时做冲突判定。名称、类型、引用关系都从 project.json 现算，避免两处不一致。
/// </remarks>
public sealed class ProjectPackageManifest
{
    /// <summary>
    ///     格式标识，固定为 <see cref="ProjectPackageFormat.FormatId" />
    /// </summary>
    [JsonPropertyName("format")]
    public string Format { get; set; } = ProjectPackageFormat.FormatId;

    /// <summary>
    ///     格式版本
    /// </summary>
    [JsonPropertyName("version")]
    public int Version { get; set; } = ProjectPackageFormat.CurrentVersion;

    /// <summary>
    ///     导出时的插件版本
    /// </summary>
    [JsonPropertyName("appVersion")]
    public string AppVersion { get; set; } = string.Empty;

    /// <summary>
    ///     导出时间
    /// </summary>
    [JsonPropertyName("exportedAt")]
    public DateTimeOffset ExportedAt { get; set; }

    /// <summary>
    ///     项目 ID
    /// </summary>
    [JsonPropertyName("projectId")]
    public Guid ProjectId { get; set; }
}
