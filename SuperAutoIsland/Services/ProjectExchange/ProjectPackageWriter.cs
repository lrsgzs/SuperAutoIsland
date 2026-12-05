using System.IO.Compression;
using System.Text;
using System.Text.Json;
using ClassIsland.Shared.Helpers;
using SuperAutoIsland.Enums;
using SuperAutoIsland.Models;
using SuperAutoIsland.Shared;

namespace SuperAutoIsland.Services.ProjectExchange;

/// <summary>
///     写出项目包（.saip）。
/// </summary>
public static class ProjectPackageWriter
{
    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true
    };

    /// <summary>
    ///     把项目写成项目包。流由调用方管理。
    /// </summary>
    /// <param name="project">要导出的项目</param>
    /// <param name="output">目标流</param>
    public static void Write(Project project, Stream output)
    {
        using var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);

        var manifest = new ProjectPackageManifest
        {
            Format = ProjectPackageFormat.FormatId,
            Version = ProjectPackageFormat.CurrentVersion,
            AppVersion = GlobalConstants.Version,
            ExportedAt = DateTimeOffset.Now,
            ProjectId = project.Id
        };
        WriteTextEntry(archive, ProjectPackageFormat.ManifestEntry, JsonSerializer.Serialize(manifest, ManifestJsonOptions));
        WriteTextEntry(archive, ProjectPackageFormat.ProjectEntry, JsonSerializer.Serialize(project, ManifestJsonOptions));

        switch (project.Type)
        {
            case ProjectsType.BlocklyAction:
                WriteTextEntry(archive, ProjectPackageFormat.WorkspaceEntry,
                               ProjectsConfigManager.LoadBlocklyProjectWorkspace(project));
                WriteTextEntry(archive, ProjectPackageFormat.ScriptEntry,
                               ProjectsConfigManager.LoadBlocklyProjectJs(project));
                break;
            case ProjectsType.JavaScriptAction:
                WriteTextEntry(archive, ProjectPackageFormat.ScriptEntry,
                               ProjectsConfigManager.LoadJavaScriptProjectJs(project));
                break;
            case ProjectsType.CiRuleset:
            case ProjectsType.CiActionSet:
                break;
            default:
                throw new NotSupportedException($"不支持导出类型为 {project.Type} 的项目。");
        }
    }

    /// <summary>
    ///     创建一个条目。
    /// </summary>
    private static ZipArchiveEntry CreateEntry(ZipArchive archive, string name)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = DateTimeOffset.Now;
        return entry;
    }

    /// <summary>
    ///     写入一个文本条目。
    /// </summary>
    private static void WriteTextEntry(ZipArchive archive, string name, string content)
    {
        var entry = CreateEntry(archive, name);
        using var entryStream = entry.Open();
        using var writer = new StreamWriter(entryStream, new UTF8Encoding(false), 1024, leaveOpen: true);
        writer.Write(content);
    }
}
