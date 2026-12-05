using System.IO.Compression;
using System.Text;
using System.Text.Json;
using ClassIsland.Core.Enums;
using ClassIsland.Core.Models.Ruleset;
using ClassIsland.Shared.Helpers;
using SuperAutoIsland.Enums;
using SuperAutoIsland.Models;
using SuperAutoIsland.Shared;
using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Services.ProjectExchange;

/// <summary>
///     读取项目包（.saip）。
/// </summary>
/// <remarks>
///     读取过程分两步：先按固定条目名把清单和项目数据拆出来，再交由
///     <see cref="ConfigureFileHelper" /> 反序列化项目——行动/规则的 Settings 是多态的，
///     只有 ClassIsland 自己的序列化选项认得它们。
/// </remarks>
public static class ProjectPackageReader
{
    private static readonly Logger Logger = new(typeof(ProjectPackageReader).ToString());

    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    /// <summary>
    ///     从流中读取项目包。流由调用方管理。
    /// </summary>
    /// <param name="stream">项目包（zip）数据流</param>
    /// <returns>读出的项目包内容，尚未写入配置</returns>
    /// <exception cref="ProjectPackageException">项目包无法识别或已损坏</exception>
    public static ProjectPackage Read(Stream stream)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);

        if (archive.Entries.Count > ProjectPackageFormat.MaxEntries)
        {
            throw new ProjectPackageException(
                $"项目包里有 {archive.Entries.Count} 个条目，超出了上限（{ProjectPackageFormat.MaxEntries} 个）。");
        }

        if (archive.Entries.Sum(entry => entry.Length) > ProjectPackageFormat.MaxTotalBytes)
        {
            throw new ProjectPackageException("项目包解压后的体积过大，可能不是有效的项目包。");
        }

        var manifest = ReadManifest(archive);
        var project = ReadProject(archive);

        if (manifest.ProjectId != Guid.Empty && manifest.ProjectId != project.Id)
        {
            throw new ProjectPackageException("项目包的清单和项目数据不一致，项目包可能已损坏。");
        }

        var workspace = "{}";
        var script = GlobalConstants.JavaScriptEmptyFile;

        if (project.Type is ProjectsType.BlocklyAction)
        {
            if (TryGetEntry(archive, ProjectPackageFormat.WorkspaceEntry) is { } workspaceEntry)
            {
                workspace = ReadTextEntry(workspaceEntry, ProjectPackageFormat.MaxEntryBytes);
                ValidateWorkspace(workspace);
            }

            script = ReadScript(archive) ?? script;
        }
        else if (project.Type is ProjectsType.JavaScriptAction)
        {
            script = ReadScript(archive) ?? script;
        }

        Logger.Info($"已读取项目包：{project.Name}（{ProjectPackageFormat.GetTypeName(project.Type)}）");

        return new ProjectPackage
        {
            Manifest = manifest,
            Project = project,
            Workspace = workspace,
            Script = script
        };
    }

    /// <summary>
    ///     读取清单，并做完识别和版本判断。
    /// </summary>
    private static ProjectPackageManifest ReadManifest(ZipArchive archive)
    {
        var entry = GetRequiredEntry(archive, ProjectPackageFormat.ManifestEntry);
        var json = ReadTextEntry(entry, 64 * 1024);

        ProjectPackageManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ProjectPackageManifest>(json, ManifestJsonOptions);
        }
        catch (JsonException)
        {
            throw new ProjectPackageException("项目包的清单文件无法解析，这可能不是有效的项目包。");
        }

        if (manifest is null)
        {
            throw new ProjectPackageException("项目包的清单文件是空的。");
        }

        if (!string.Equals(manifest.Format, ProjectPackageFormat.FormatId, StringComparison.Ordinal))
        {
            throw new ProjectPackageException("所选文件不是 SuperAutoIsland 项目包。");
        }

        if (manifest.Version < 1)
        {
            throw new ProjectPackageException("项目包的版本号无效。");
        }

        if (manifest.Version > ProjectPackageFormat.CurrentVersion)
        {
            throw new ProjectPackageException(
                $"项目包的版本（{manifest.Version}）高于当前插件支持的版本（{ProjectPackageFormat.CurrentVersion}），请先更新 SuperAutoIsland。");
        }

        return manifest;
    }

    /// <summary>
    ///     读取项目数据。多态设置类型交给 ClassIsland 的序列化器处理。
    /// </summary>
    private static Project ReadProject(ZipArchive archive)
    {
        var entry = GetRequiredEntry(archive, ProjectPackageFormat.ProjectEntry);
        var json = ReadTextEntry(entry, ProjectPackageFormat.MaxEntryBytes);

        // ConfigureFileHelper.LoadConfigUnWrapped(Stream) 在 JSON 是字面量 null 时会返回
        // 一个全新的默认对象（Id 会是新 Guid），这里先确认内容确实是一个 JSON 对象，
        // 免得把"空壳项目"当成正常项目导进来。
        if (json.TrimStart().FirstOrDefault() != '{')
        {
            throw new ProjectPackageException("项目包里的项目数据无效。");
        }

        Project? project;
        try
        {
            using var jsonStream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            project = ConfigureFileHelper.LoadConfigUnWrapped<Project>(jsonStream);
        }
        catch (Exception exception)
        {
            Logger.Error("无法读取项目包里的项目数据。");
            Logger.FormatException(exception);
            throw new ProjectPackageException("项目包里的项目数据无法读取，项目包可能已损坏。");
        }

        if (project is null || project.Id == Guid.Empty)
        {
            throw new ProjectPackageException("项目包里的项目数据无效。");
        }

        if (!Enum.IsDefined(project.Type))
        {
            throw new ProjectPackageException($"项目包里的项目类型（{project.Type}）不受当前插件支持。");
        }

        // 以下是防御性修正：包内字段缺失时补一个合理默认值，避免导入后到处空引用
        if (string.IsNullOrWhiteSpace(project.Name))
        {
            project.Name = "未命名项目";
        }

        if (project.Type is ProjectsType.JavaScriptAction && string.IsNullOrWhiteSpace(project.JsId))
        {
            project.JsId = Utils.GenerateRandomId();
        }

        if (project.Actions is null)
        {
            project.Actions = [];
        }

        if (project.Ruleset is null)
        {
            project.Ruleset = new Ruleset
            {
                Mode = RulesetLogicalMode.Or
            };
        }

        return project;
    }

    /// <summary>
    ///     读取脚本条目。没有这个条目时返回 <c>null</c>。
    /// </summary>
    private static string? ReadScript(ZipArchive archive)
    {
        if (TryGetEntry(archive, ProjectPackageFormat.ScriptEntry) is not { } entry)
        {
            return null;
        }

        var text = ReadTextEntry(entry, ProjectPackageFormat.MaxEntryBytes);
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>
    ///     工作区数据至少要是一段 JSON，否则 Blockly 编辑器打不开。
    /// </summary>
    private static void ValidateWorkspace(string workspace)
    {
        try
        {
            using var _ = JsonDocument.Parse(workspace);
        }
        catch (JsonException)
        {
            throw new ProjectPackageException("项目包里的工作区数据不是有效的 JSON。");
        }
    }

    /// <summary>
    ///     按条目名查找条目。允许包里多包一层根目录（例如 <c>my-project/project.json</c>）。
    /// </summary>
    /// <returns>找不到时返回 <c>null</c></returns>
    /// <exception cref="ProjectPackageException">同名条目出现多次</exception>
    private static ZipArchiveEntry? TryGetEntry(ZipArchive archive, string name)
    {
        ZipArchiveEntry? found = null;

        foreach (var entry in archive.Entries)
        {
            var normalized = entry.FullName.Replace('\\', '/');
            if (normalized == name ||
                normalized.EndsWith("/" + name, StringComparison.Ordinal))
            {
                if (found is not null)
                {
                    throw new ProjectPackageException($"项目包里存在多个 {name} 条目，无法确定使用哪一个。");
                }

                found = entry;
            }
        }

        return found;
    }

    /// <summary>
    ///     按条目名查找条目，找不到就报错。
    /// </summary>
    private static ZipArchiveEntry GetRequiredEntry(ZipArchive archive, string name)
    {
        return TryGetEntry(archive, name) ??
               throw new ProjectPackageException($"项目包里缺少 {name}，项目包可能已损坏。");
    }

    /// <summary>
    ///     读取条目文本。条目的声明长度可能不可信，所以边读边卡上限。
    /// </summary>
    /// <param name="entry">条目</param>
    /// <param name="maxBytes">允许读取的最大字节数</param>
    private static string ReadTextEntry(ZipArchiveEntry entry, long maxBytes)
    {
        if (entry.Length > maxBytes)
        {
            throw new ProjectPackageException($"项目包里的 {entry.Name} 过大（{entry.Length} 字节）。");
        }

        using var entryStream = entry.Open();
        using var memoryStream = new MemoryStream();
        var buffer = new byte[81920];
        long total = 0;

        int read;
        while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                throw new ProjectPackageException($"项目包里的 {entry.Name} 过大。");
            }

            memoryStream.Write(buffer, 0, read);
        }

        // 去掉 UTF-8 BOM：手工编辑过的 JSON 常带 BOM，留着会污染字符串比较
        return Encoding.UTF8.GetString(memoryStream.ToArray()).TrimStart('\uFEFF');
    }
}
