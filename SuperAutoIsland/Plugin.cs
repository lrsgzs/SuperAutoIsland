using ClassIsland.Core;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.Core.Icons;
using ClassIsland.Core.Models.Automation;
using ClassIsland.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SuperAutoIsland.Controls.ActionSettingsControls;
using SuperAutoIsland.Controls.Components;
using SuperAutoIsland.Controls.ComponentSettings;
using SuperAutoIsland.Controls.RuleSettingsControls;
using SuperAutoIsland.Interface.Services;
using SuperAutoIsland.Models.Rules;
using SuperAutoIsland.Services;
using SuperAutoIsland.Services.Automations;
using SuperAutoIsland.Services.Automations.Actions;
using SuperAutoIsland.Services.Automations.Categories;
using SuperAutoIsland.Services.BlocklyRunner;
using SuperAutoIsland.Services.Config;
using SuperAutoIsland.Shared;
using SuperAutoIsland.Shared.Logger;
using SuperAutoIsland.ViewModel;
using SuperAutoIsland.ViewModel.SettingPages;
using SuperAutoIsland.Views;
using SuperAutoIsland.Views.SettingPages;

namespace SuperAutoIsland;

/// <summary>
///     插件本体
/// </summary>
[PluginEntrance]
public class Plugin : PluginBase
{
    private readonly Logger<Plugin> _logger = new();

    public Plugin()
    {
        Current = this;
    }

    public static Plugin? Current { get; private set; }

    /// <summary>
    ///     初始化插件
    /// </summary>
    /// <param name="context">上下文</param>
    /// <param name="services">服务</param>
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        // ascii 字符画后续再补
        _logger.Info("欢迎使用 SuperAutoIsland");

        _logger.CancelPending = true;
        _logger.Info("初期化中...");

        _logger.Info("加载配置...");

        GlobalConstants.PluginFolder = Info.PluginFolderPath;
        GlobalConstants.PluginConfigFolder = PluginConfigFolder;
        GlobalConstants.Configs.MainConfig = new MainConfigHandler();
        GlobalConstants.Configs.ProjectConfig = new ProjectConfigHandler();
        ProjectsConfigManager.Initialization();

        _logger.Info("注册服务...");

        services.AddSingleton<ISaiServer, SaiServerBridger>();
        services.AddSingleton<SaiMcpServer>();
        services.AddSingleton<DynamicTextProvider>();

        services.AddSingleton<SaiBlockRunner>();
        services.AddSingleton<BlocklyRunner>();
        services.AddSingleton<CiRunner>();

        _logger.Info("注册元素...");

        // 组件
        services.AddComponent<DynamicTextComponent, DynamicTextComponentSettingsControl>();

        // 行动
        services.AddAction<SetDynamicTextAction, SetDynamicTextActionSettingsControl>();
        services.AddAction<SetDynamicTextColorAction, SetDynamicTextColorActionSettingsControl>();
        services.AddAction<SetDynamicTextIconAction, SetDynamicTextIconActionSettingsControl>();
        services.AddAction<ConfirmExecuteAction, ConfirmExecuteActionSettingsControl>();
        services.AddAction<RunBlocklyAction, RunBlocklyActionSettingsControl>();
        services.AddAction<RunJavaScriptAction, RunJavaScriptActionSettingsControl>();
        services.AddAction<RunActionSet, RunActionSetSettingsControl>();

        // 行动树
        IActionService.ActionMenuTree.Add(
            new ActionMenuTreeGroup("SAI 自动化", FluentIcons.VehicleCarRegular)
            {
                Children =
                {
                    new ActionMenuTreeGroup("动态文本", FluentIcons.TextAddRegular)
                    {
                        Children =
                        {
                            new ActionMenuTreeItem("sai.actions.setDynamicText", "设置动态文本",
                                                   FluentIcons.TextEditStyleRegular),
                            new ActionMenuTreeItem("sai.actions.setDynamicTextColor", "设置动态文本颜色",
                                                   FluentIcons.TextColorRegular),
                            new ActionMenuTreeItem("sai.actions.setDynamicTextIcon", "设置动态文本图标",
                                                   FluentIcons.IconsRegular)
                        }
                    },
                    new ActionMenuTreeGroup("运行...", FluentIcons.RunRegular)
                    {
                        Children =
                        {
                            new ActionMenuTreeItem("sai.actions.runBlockly", "运行 Blockly 项目",
                                                   FluentIcons.AlignSpaceEvenlyVerticalRegular),
                            new ActionMenuTreeItem("sai.actions.runJavaScript", "运行 JavaScript 行动",
                                                   FluentIcons.JavascriptRegular),
                            new ActionMenuTreeItem("sai.actions.runActionSet", "运行可复用的行动组",
                                                   FluentIcons.AirplaneTakeOffRegular)
                        }
                    },
                    new ActionMenuTreeItem("sai.actions.dialogs.confirmExecute", "工作流执行确认",
                                           FluentIcons.AirplaneLandingRegular)
                }
            });

        // 规则
        services.AddRule<RunCiRulesetSettings, RunCiRulesetSettingsControl>(
            "sai.rules.runCiRuleset", "运行可复用的规则集", FluentIcons.TagMultipleRegular);
        services.AddRule<YesNoDialogRuleSettings, YesNoDialogRuleSettingsControl>(
            "sai.rules.dialogs.yesNo", "YesNo 对话框", FluentIcons.WindowHeaderHorizontalRegular);

        // 规则处理器
        services.AddSingleton<RuleHandlerService>();

        _logger.Info("注册视图...");

        services.AddTransient<SaiLogsViewModel>();
        services.AddTransient<AutomationViewModel>();

        services.AddSingleton<SaiLogsView>();

        services.AddSettingsPageGroup("sai.settings", FluentIcons.VehicleCarRegular, "SuperAutoIsland");
        services.AddSettingsPage<MainSettingsPage>();
        services.AddSettingsPage<BlocklySettingsPage>();
        services.AddSettingsPage<AutomationSettingsPage>();
        services.AddSettingsPage<DebugSettingsPage>();

        _logger.CancelPending = false;

        // 应用启动完毕
        AppBase.Current.AppStarted += (_, _) =>
        {
            _logger.BaseLog("TRACE", "创建 SaiServer 实例...");
            var saiServer = IAppHost.GetService<ISaiServer>();

            _logger.Debug("初始化服务...");
            IAppHost.GetService<RuleHandlerService>();
            IAppHost.GetService<BlocklyRunner>();
            IAppHost.GetService<DynamicTextProvider>();

            _logger.BaseLog("TRACE", "启动 MCP 服务器...");
            IAppHost.GetService<SaiMcpServer>().Start();

            _logger.Debug("注册 SuperAutoIsland 元素...");

            SaiClassIslandRegistry.Register();

            if (GlobalConstants.Configs.MainConfig.Data.EnableAppSettingsBlocks)
            {
                SaiAppSettingsRegistry.Register();
            }

            SaiRegistry.Register();

            if (GlobalConstants.Configs.MainConfig.Data.EnableFileBlocks)
            {
                saiServer.AddCategory<FileCategoryProvider>();
            }

            if (GlobalConstants.Configs.MainConfig.Data.EnableProfileFeatures)
            {
                SaiProfileRegistry.Register();
            }
        };

        // 应用退出
        AppBase.Current.AppStopping += (_, _) =>
        {
            _logger.Info("兜底：保存全部配置...");
            GlobalConstants.Configs.MainConfig.Save();
            GlobalConstants.Configs.ProjectConfig.Save();

            var server = IAppHost.GetService<ISaiServer>();
            server.Shutdown();

            IAppHost.GetService<SaiMcpServer>().Dispose();
        };
    }
}
