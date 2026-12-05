using System.Diagnostics;
using System.Text;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Helpers.UI;
using ClassIsland.Core.Icons;
using ClassIsland.Platforms.Abstraction;
using ClassIsland.Shared;
using CommunityToolkit.Mvvm.Input;
using FluentAvalonia.UI.Controls;
using SuperAutoIsland.Enums;
using SuperAutoIsland.Models;
using SuperAutoIsland.Services;
using SuperAutoIsland.Services.ProjectExchange;
using SuperAutoIsland.Services.BlocklyRunner;
using SuperAutoIsland.Shared;
using SuperAutoIsland.Shared.Logger;
using SuperAutoIsland.ViewModel.SettingPages;
using SuperAutoIsland.Views;

namespace SuperAutoIsland.Views.SettingPages;

/// <summary>
///     项目类型节点
/// </summary>
public class ProjectTypeNode
{
    /// <summary>
    ///     类型
    /// </summary>
    public ProjectsType Type { get; set; } = ProjectsType.BlocklyAction;

    /// <summary>
    ///     名称
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    ///     图标
    /// </summary>
    public string IconGlyph { get; set; } = string.Empty;

    /// <summary>
    ///     工具提示
    /// </summary>
    public string ToolTip { get; set; } = string.Empty;
}

/// <summary>
///     「SuperAutoIsland 自动化」视图
/// </summary>
[HidePageTitle]
[FullWidthPage]
[Group("sai.settings")]
[SettingsPageInfo("sai.settings.automation", "自动化", FluentIcons.PlayCircleSparkleRegular,
                  FluentIcons.PlayCircleSparkleFilled)]
public partial class AutomationSettingsPage : SettingsPageBase
{
    /// <summary>
    ///     类型-字符串转换器
    /// </summary>
    public static readonly FuncValueConverter<ProjectsType, string> ProjectsTypeNameConverter = new(x => x switch
    {
        ProjectsType.BlocklyAction    => "Blockly 行动",
        ProjectsType.JavaScriptAction => "JavaScript 行动",
        ProjectsType.CiRuleset        => "可复用的规则集",
        ProjectsType.CiActionSet      => "可复用的行动组",
        _                             => "未知"
    });

    private readonly BlocklyRunner _blocklyRunner = IAppHost.GetService<BlocklyRunner>();
    private readonly CiRunner _ciRunner = IAppHost.GetService<CiRunner>();
    private readonly Logger<AutomationSettingsPage> _logger = new();

    public AutomationSettingsPage()
    {
        if (EasterEggs.Enabled)
        {
            ProjectTypeNodes[0].ToolTip = "析构万理的 Blockly 先生";
            ProjectTypeNodes[1].ToolTip = "闪耀千星的 JS 女士";
        }

        DataContext = this;
        InitializeComponent();
    }

    public AutomationViewModel ViewModel { get; } = IAppHost.GetService<AutomationViewModel>();

    /// <summary>
    ///     是否为桌面端。安卓端没有文件关联与外部编辑器，相关入口（用默认程序打开、打开所在文件夹）会隐藏。
    /// </summary>
    public bool IsDesktop { get; } = !OperatingSystem.IsAndroid();

    public ProjectTypeNode[] ProjectTypeNodes { get; } =
    [
        new()
        {
            Type = ProjectsType.BlocklyAction,
            Name = "Blockly 行动",
            IconGlyph = FluentIcons.AlignSpaceEvenlyVerticalRegular,
            ToolTip = "更自由的自动化行动"
        },
        new()
        {
            Type = ProjectsType.JavaScriptAction,
            Name = "JavaScript 行动",
            IconGlyph = FluentIcons.JavascriptRegular,
            ToolTip = "代码化的自动化行动"
        },
        new()
        {
            Type = ProjectsType.CiRuleset,
            Name = "可复用的规则集",
            IconGlyph = FluentIcons.TagMultipleRegular,
            ToolTip = "快速复用同套规则集"
        },
        new()
        {
            Type = ProjectsType.CiActionSet,
            Name = "可复用的行动组",
            IconGlyph = FluentIcons.AirplaneTakeOffRegular,
            ToolTip = "快速复用同套行动组"
        }
    ];

    private void ProjectsListBox_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        ViewModel.IsPanelOpened = true;
    }

    /// <summary>
    ///     创建项目命令
    /// </summary>
    [RelayCommand]
    private void CreateProject(ProjectsType type)
    {
        switch (type)
        {
            case ProjectsType.BlocklyAction:
                ViewModel.SelectedProject =
                    ProjectsConfigManager.CreateProject(ProjectsType.BlocklyAction, "新 Blockly 行动");
                break;
            case ProjectsType.JavaScriptAction:
                ViewModel.SelectedProject =
                    ProjectsConfigManager.CreateProject(ProjectsType.JavaScriptAction, "新 JavaScript 行动");
                break;
            case ProjectsType.CiRuleset:
                ViewModel.SelectedProject = ProjectsConfigManager.CreateProject(ProjectsType.CiRuleset, "新可复用的规则集");
                break;
            case ProjectsType.CiActionSet:
                ViewModel.SelectedProject = ProjectsConfigManager.CreateProject(ProjectsType.CiActionSet, "新可复用的行动组");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }
    }

    /// <summary>
    ///     打开项目编辑器点击事件。
    ///     <para>
    ///         启用「应用内编辑器」时，以非模态的 <see cref="BlocklyEditorView" /> 展示编辑器前端界面；
    ///         否则沿用系统浏览器打开。
    ///     </para>
    /// </summary>
    private void OpenProjectEditorButton_Click(object? sender, RoutedEventArgs e)
    {
        var project = ViewModel.SelectedProject;
        if (project == null)
        {
            return;
        }

        var uri = new Uri($"http://localhost:{GlobalConstants.Configs.MainConfig!.Data.ServerPort}/" +
                          $"?id={project.Id}");

        if (GlobalConstants.Configs.MainConfig!.Data.EnableInAppBlocklyEditor && TryOpenInAppEditor(project, uri))
        {
            return;
        }

        IAppHost.TryGetService<IUriNavigationService>()?.NavigateWrapped(uri);
    }

    /// <summary>
    ///     通过「应用内编辑器」视图（非模态）打开项目编辑器。
    /// </summary>
    /// <param name="project">目标项目</param>
    /// <param name="uri">编辑器前端地址</param>
    /// <returns>是否成功打开。失败时返回 <c>false</c>，由调用方回退到浏览器打开。</returns>
    private bool TryOpenInAppEditor(Project project, Uri uri)
    {
        try
        {
            EditorViewRegistry.OpenOrActivate(project.Id.ToString(),
                                              () => new BlocklyEditorView(),
                                              editorView => editorView.LoadEditor(uri, project.Name));
            return true;
        }
        catch (Exception exception)
        {
            // 例如平台缺少 WebView 后端（Windows 上未安装 WebView2 运行时）：
            // 回退到浏览器，至少保证编辑器仍然可用。
            _logger.Error("无法在应用内打开编辑器，将改用浏览器打开。");
            _logger.FormatException(exception);
            this.ShowErrorToast("无法在应用内打开编辑器，已改用浏览器打开。", exception);
            return false;
        }
    }

    /// <summary>
    ///     查看 Blockly 项目生成的 JavaScript 代码点击事件。
    /// </summary>
    private void ViewBlocklyCodeButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var project = ViewModel.SelectedProject;
        if (project is null || project.Type is not ProjectsType.BlocklyAction)
        {
            return;
        }

        string path;
        try
        {
            path = ProjectsConfigManager.GetBlocklyProjectJsPath(project);
        }
        catch (Exception exception)
        {
            _logger.Error("无法获取 Blockly 项目生成的代码路径。");
            _logger.FormatException(exception);
            this.ShowErrorToast("无法查看生成的 JavaScript 代码。", exception);
            return;
        }

        if (!File.Exists(path))
        {
            this.ShowWarningToast("项目还没有生成 JavaScript 代码，请先在 Blockly 编辑器中保存项目。");
            return;
        }

        if (GlobalConstants.Configs.MainConfig!.Data.IsInAppJsEditorEnabled)
        {
            // 读的是生成代码文件：窗口已经开着时也要重读一遍，免得看到的是上一次保存前的内容
            Action<JavaScriptEditorView> loadCode = editorView => editorView.LoadReadOnlyCode(
                project, path, ProjectsConfigManager.LoadBlocklyProjectJs(project));

            try
            {
                // 同一个项目只保留一个编辑器窗口：已经打开则刷新并置前，否则新开一个只读窗口
                EditorViewRegistry.OpenOrActivate(project.Id.ToString(),
                                                  () => new JavaScriptEditorView(),
                                                  loadCode,
                                                  loadCode);
                return;
            }
            catch (Exception exception)
            {
                _logger.Error("无法在应用内查看生成的 JavaScript 代码，将改用系统默认程序打开。");
                _logger.FormatException(exception);
                this.ShowErrorToast("无法在应用内查看生成的 JavaScript 代码，已改用系统默认程序打开。", exception);
            }
        }

        try
        {
            OpenFileWithDefaultProgram(path);
        }
        catch (Exception exception)
        {
            _logger.Error("无法用系统默认程序打开生成的代码文件。");
            _logger.FormatException(exception);
            this.ShowErrorToast("无法打开生成的代码文件。", exception);
        }
    }

    /// <summary>
    ///     打开 JavaScript 行动的编辑器点击事件。
    ///     <para>
    ///         启用「应用内 JS 编辑器」（安卓端强制启用）时用应用内代码编辑器打开；
    ///         否则用系统默认程序打开脚本文件。
    ///     </para>
    /// </summary>
    private void OpenJavaScriptEditorButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var project = ViewModel.SelectedProject;
        if (project == null)
        {
            return;
        }

        if (GlobalConstants.Configs.MainConfig!.Data.IsInAppJsEditorEnabled)
        {
            try
            {
                // 同一个项目只保留一个编辑器窗口：已经打开则置前，否则新开一个窗口
                EditorViewRegistry.OpenOrActivate(project.Id.ToString(),
                                                  () => new JavaScriptEditorView(),
                                                  editorView => editorView.LoadProject(project));
                return;
            }
            catch (Exception exception)
            {
                _logger.Error("无法在应用内打开 JavaScript 编辑器，将改用系统默认程序打开。");
                _logger.FormatException(exception);
                this.ShowErrorToast("无法在应用内打开 JavaScript 编辑器，已改用系统默认程序打开。", exception);
            }
        }

        OpenJavaScriptFileWithDefaultProgram(project);
    }

    /// <summary>
    ///     用系统默认程序打开脚本文件（第三方编辑器兜底）。
    /// </summary>
    private void OpenJavaScriptFileWithDefaultProgram(Project project)
    {
        try
        {
            OpenFileWithDefaultProgram(ProjectsConfigManager.GetJavaScriptJsPath(project));
        }
        catch (Exception exception)
        {
            _logger.Error("无法用系统默认程序打开脚本文件。");
            _logger.FormatException(exception);
            this.ShowErrorToast("无法打开脚本文件，请手动打开插件配置目录下的 Scripts 文件夹。", exception);
        }
    }

    /// <summary>
    ///     用系统默认程序打开指定文件。
    /// </summary>
    /// <param name="path">要打开的文件路径</param>
    private static void OpenFileWithDefaultProgram(string path)
    {
        Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = true
        });
    }

    /// <summary>
    ///     打开脚本所在文件夹点击事件。
    /// </summary>
    private void OpenJavaScriptFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var project = ViewModel.SelectedProject;
        if (project == null)
        {
            return;
        }

        try
        {
            var path = ProjectsConfigManager.GetJavaScriptJsPath(project);
            var folder = Path.GetDirectoryName(path);
            if (folder == null)
            {
                return;
            }

            Process.Start(new ProcessStartInfo(folder)
            {
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            _logger.Error("无法打开脚本所在文件夹。");
            _logger.FormatException(exception);
            this.ShowErrorToast("无法打开脚本所在文件夹。", exception);
        }
    }

    /// <summary>
    ///     运行项目点击事件
    /// </summary>
    private async void RunProjectButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            switch (ViewModel.SelectedProject!.Type)
            {
                case ProjectsType.BlocklyAction:
                    await _blocklyRunner.RunBlocklyProject(ViewModel.SelectedProject!);
                    break;
                case ProjectsType.JavaScriptAction:
                    await _blocklyRunner.RunJavaScriptProject(ViewModel.SelectedProject!);
                    break;
                case ProjectsType.CiRuleset:
                    _ciRunner.RunRulesetProject(ViewModel.SelectedProject);
                    break;
                case ProjectsType.CiActionSet:
                    await _ciRunner.RunActionSetProject(ViewModel.SelectedProject);
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
        catch (Exception exception)
        {
            _logger.FormatException(exception);
        }
    }

    /// <summary>
    ///     删除项目点击事件
    /// </summary>
    private void DeleteProjectButton_Click(object? sender, RoutedEventArgs e)
    {
        ProjectsConfigManager.DeleteProject(ViewModel.SelectedProject!);
        ViewModel.SelectedProject = null;
        ViewModel.IsPanelOpened = false;
    }

    /// <summary>
    ///     项目包的文件类型过滤器
    /// </summary>
    private static readonly FilePickerFileType ProjectPackageFileType = new("SuperAutoIsland 项目包")
    {
        Patterns = [$"*{ProjectPackageFormat.Extension}"]
    };

    /// <summary>
    ///     导入项目点击事件
    /// </summary>
    private async void ImportProjectButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var root = AppBase.Current.GetRootWindow();
            var files = await PlatformServices.FilePickerService.OpenFilesPickerAsync(
                            new FilePickerOpenOptions
                            {
                                Title = "导入 SAI 项目",
                                AllowMultiple = false,
                                FileTypeFilter = [ProjectPackageFileType]
                            }, root);

            var path = files.FirstOrDefault(file => !PlatformServices.FilePickerService.IsBookmark(file) &&
                                                    Path.IsPathFullyQualified(file));
            if (path is null)
            {
                return;
            }

            // 先整体读进内存：后续要按 zip 解析，而文件名选择的存储流不一定可随机访问
            using var memoryStream = new MemoryStream();
            await using (var fileStream = File.OpenRead(path))
            {
                await fileStream.CopyToAsync(memoryStream);
            }

            memoryStream.Position = 0;
            var package = ProjectPackageReader.Read(memoryStream);
            await ImportPackage(package);
        }
        catch (ProjectPackageException exception)
        {
            _logger.Warn("所选文件不是有效的项目包。");
            _logger.FormatException(exception);
            this.ShowWarningToast(exception.Message);
        }
        catch (Exception exception)
        {
            _logger.Error("导入项目失败。");
            _logger.FormatException(exception);
            this.ShowErrorToast("导入项目失败。", exception);
        }
    }

    /// <summary>
    ///     导出项目点击事件
    /// </summary>
    private async void ExportProjectButton_Click(object? sender, RoutedEventArgs e)
    {
        var project = ViewModel.SelectedProject;
        if (project is null)
        {
            return;
        }

        try
        {
            var root = AppBase.Current.GetRootWindow();
            var path = await PlatformServices.FilePickerService.SaveFilePickerAsync(
                           new FilePickerSaveOptions
                           {
                               Title = "导出 SAI 项目",
                               SuggestedFileName = $"{MakeFileNameSafe(project.Name)}{ProjectPackageFormat.Extension}",
                               DefaultExtension = ProjectPackageFormat.Extension.TrimStart('.'),
                               FileTypeChoices = [ProjectPackageFileType]
                           }, root);

            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            // 先把完整的包写进内存：中途出错时不会在磁盘上留下一个坏掉的 zip
            using var memoryStream = new MemoryStream();
            ProjectExchangeService.Export(project, memoryStream);
            memoryStream.Position = 0;

            await using (var fileStream = File.Create(path))
            {
                await memoryStream.CopyToAsync(fileStream);
            }

            this.ShowSuccessToast($"已导出项目「{project.Name}」。");
        }
        catch (Exception exception)
        {
            _logger.Error($"导出项目 {project.Name} 失败。");
            _logger.FormatException(exception);
            this.ShowErrorToast("导出项目失败。", exception);
        }
    }

    /// <summary>
    ///     把读出来的项目包写进配置。
    /// </summary>
    /// <param name="package">读出来的项目包</param>
    private async Task ImportPackage(ProjectPackage package)
    {
        var mode = ProjectImportMode.NewCopy;

        if (ProjectsConfigManager.CheckProject(package.Project.Id))
        {
            var selectedMode = await AskImportMode(package);
            if (selectedMode is null)
            {
                return;
            }

            mode = selectedMode.Value;
        }

        var project = ProjectExchangeService.Import(package, mode);
        ViewModel.SelectedProject = project;

        this.ShowSuccessToast(mode is ProjectImportMode.Overwrite
                                  ? $"已覆盖项目「{project.Name}」。"
                                  : $"已导入项目「{project.Name}」。");
    }

    /// <summary>
    ///     询问用户如何处理项目 ID 冲突。
    /// </summary>
    /// <param name="package">读出来的项目包</param>
    /// <returns>用户选择的导入方式；取消时为 <c>null</c></returns>
    private async Task<ProjectImportMode?> AskImportMode(ProjectPackage package)
    {
        var project = package.Project;
        var typeName = ProjectPackageFormat.GetTypeName(project.Type);

        var content = new StringBuilder();
        content.AppendLine($"已经存在 ID 相同的项目「{project.Name}」（{typeName}）。");
        content.AppendLine();
        content.AppendLine("「新建」会给导入的项目分配新的 ID；" +
                           "「覆盖」会替换原有项目并保留它的 ID，原有文件会备份为 .bak。");

        var dialog = new FAContentDialog
        {
            Title = "导入项目",
            Content = new TextBlock
            {
                Text = content.ToString(),
                TextWrapping = TextWrapping.Wrap
            },
            PrimaryButtonText = "新建",
            SecondaryButtonText = "覆盖",
            CloseButtonText = "取消",
            DefaultButton = FAContentDialogButton.Primary
        };

        var result = await dialog.ShowAsync(TopLevel.GetTopLevel(this));
        return result switch
        {
            FAContentDialogResult.Primary   => ProjectImportMode.NewCopy,
            FAContentDialogResult.Secondary => ProjectImportMode.Overwrite,
            _                               => null
        };
    }

    /// <summary>
    ///     把项目名称改写成合法的文件名。
    /// </summary>
    /// <param name="name">项目名称</param>
    /// <returns>可用作文件名的字符串</returns>
    private static string MakeFileNameSafe(string name)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(name.Length);

        foreach (var character in name)
        {
            builder.Append(invalidChars.Contains(character) ? '_' : character);
        }

        var result = builder.ToString().Trim();
        return string.IsNullOrEmpty(result) ? "项目" : result;
    }
}