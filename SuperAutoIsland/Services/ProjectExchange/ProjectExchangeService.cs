using SuperAutoIsland.Enums;
using SuperAutoIsland.Models;
using SuperAutoIsland.Shared;
using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Services.ProjectExchange;

/// <summary>
///     项目导入导出。
/// </summary>
/// <remarks>
///     导出：把项目连同它的附属文件（Blockly 工作区、JavaScript 代码）打包。
///     导入：先读包，再决定是否覆盖同 ID 的项目，最后把项目挂进配置并落盘附属文件。
/// </remarks>
public static class ProjectExchangeService
{
    private static readonly Logger Logger = new(typeof(ProjectExchangeService).ToString());

    /// <summary>
    ///     把项目导出到流中。
    /// </summary>
    /// <param name="project">要导出的项目</param>
    /// <param name="output">目标流</param>
    public static void Export(Project project, Stream output)
    {
        Logger.Info($"正在导出项目 {project.Name} 到项目包");
        ProjectPackageWriter.Write(project, output);
    }

    /// <summary>
    ///     把一个读出来的项目包挂进配置，并落盘它的附属文件。
    /// </summary>
    /// <param name="package">读出的项目包</param>
    /// <param name="mode">导入方式</param>
    /// <returns>最终写进配置的项目实例</returns>
    public static Project Import(ProjectPackage package, ProjectImportMode mode)
    {
        var projects = GlobalConstants.Configs.ProjectConfig!.Data.Projects;
        var incoming = package.Project;
        var existing = projects.FirstOrDefault(project => project.Id == incoming.Id);

        Project result;

        if (mode is ProjectImportMode.Overwrite && existing is not null)
        {
            // 保留原有位置，避免列表顺序被打乱
            var index = projects.IndexOf(existing);
            BackupProjectFiles(existing);

            result = incoming;
            projects[index] = result;
        }
        else if (existing is not null)
        {
            result = CopyProject(incoming, projects);
            projects.Add(result);
        }
        else
        {
            // 没有 ID 冲突时沿用包里的 ID，指向它的行动/规则不用改
            result = incoming;
            projects.Add(result);
        }

        SaveProjectFiles(result, package);
        Logger.Info($"已导入项目 {result.Name}（{result.Id}）");
        return result;
    }

    /// <summary>
    ///     深拷贝出一个新 ID 的项目，用于「新建副本」。
    /// </summary>
    private static Project CopyProject(Project source, IEnumerable<Project> existingProjects)
    {
        var copy = new Project
        {
            Type = source.Type,
            Id = Guid.NewGuid(),
            Name = MakeUniqueName(source.Name, existingProjects),
            Actions = source.Actions,
            Ruleset = source.Ruleset,
            JsId = source.JsId
        };

        // JavaScript 项目按 JsId 找脚本文件，副本必须换一个，否则两个项目共用一个脚本
        if (copy.Type is ProjectsType.JavaScriptAction)
        {
            copy.JsId = Utils.GenerateRandomId();
        }

        return copy;
    }

    /// <summary>
    ///     把项目的附属文件写进磁盘。项目本体（名称、行动、规则）已经在配置里了。
    /// </summary>
    private static void SaveProjectFiles(Project project, ProjectPackage package)
    {
        switch (project.Type)
        {
            case ProjectsType.BlocklyAction:
                ProjectsConfigManager.SaveBlocklyProject(project, package.Workspace, package.Script);
                break;
            case ProjectsType.JavaScriptAction:
                ProjectsConfigManager.SaveJavaScriptProject(project, package.Script);
                break;
            case ProjectsType.CiRuleset:
            case ProjectsType.CiActionSet:
                // 内容都在配置里，没有附属文件
                break;
        }
    }

    /// <summary>
    ///     覆盖导入前备份被覆盖项目的附属文件，扩展名改为 .bak。
    /// </summary>
    private static void BackupProjectFiles(Project project)
    {
        switch (project.Type)
        {
            case ProjectsType.BlocklyAction:
                BackupFile(ProjectsConfigManager.GetBlocklyProjectWorkspacePath(project));
                BackupFile(ProjectsConfigManager.GetBlocklyProjectJsPath(project));
                break;
            case ProjectsType.JavaScriptAction:
                BackupFile(ProjectsConfigManager.GetJavaScriptProjectScriptPath(project));
                break;
        }
    }

    private static void BackupFile(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var backupPath = path + ".bak";
        File.Copy(path, backupPath, overwrite: true);
        Logger.Info($"已备份文件 {path} -> {backupPath}");
    }

    /// <summary>
    ///     生成不与已有项目重名的名称。
    /// </summary>
    private static string MakeUniqueName(string name, IEnumerable<Project> existingProjects)
    {
        var names = existingProjects
            .Select(project => project.Name)
            .ToHashSet(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(name))
        {
            name = "未命名项目";
        }

        if (!names.Contains(name))
        {
            return name;
        }

        var seed = $"{name} (1)";
        if (!names.Contains(seed))
        {
            return seed;
        }

        for (var index = 2;; index++)
        {
            var candidate = $"{name} ({index})";
            if (!names.Contains(candidate))
            {
                return candidate;
            }
        }
    }
}
