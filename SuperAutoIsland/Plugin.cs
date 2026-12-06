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
using SuperAutoIsland.Services.Mcp;
using SuperAutoIsland.Shared;
using SuperAutoIsland.Shared.Logger;
using SuperAutoIsland.ViewModel;
using SuperAutoIsland.ViewModel.SettingPages;
using SuperAutoIsland.Views;
using SuperAutoIsland.Views.SettingPages;

using System.Reflection;
using Avalonia.Threading;

namespace SuperAutoIsland;

/// <summary>
///     插件本体
/// </summary>
[PluginEntrance]
public class Plugin : PluginBase
{
    private readonly Logger<Plugin> _logger = new();
    private SentryClient? _sentryClient;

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
        _logger.Info("初期化中...");

        _logger.Info("加载配置...");

        GlobalConstants.PluginFolder = Info.PluginFolderPath;
        GlobalConstants.PluginConfigFolder = PluginConfigFolder;
        GlobalConstants.Configs.MainConfig = new MainConfigHandler();
        GlobalConstants.Configs.ProjectConfig = new ProjectConfigHandler();
        ProjectsConfigManager.Initialization();

    #if DEBUG
        _logger.Info("当前为调试构建，遥测将被关闭！");
    #else
        InitSentry();
    #endif

        _logger.CancelPending = true;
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
        services.AddSingleton<PrivacyView>();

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

            if (_sentryClient is not null)
            {
                McpTelemetry.Shutdown();

                _logger.Info("关闭 Sentry...");
                try
                {
                    _sentryClient.FlushAsync(TimeSpan.FromSeconds(2)).Wait(TimeSpan.FromSeconds(3));
                }
                catch (Exception ex)
                {
                    _logger.Error($"刷新 Sentry 事件失败：{ex}");
                }

                _sentryClient.Dispose();
                _sentryClient = null;
            }
        };
    }

    // ReSharper disable once UnusedMember.Local
    private void InitSentry()
    {
        if (GlobalConstants.Configs.MainConfig?.Data.EnableSentry != true)
        {
            _logger.Info("遥测已禁用，将不会初始化 Sentry。");
            return;
        }

        _logger.Info("遥测已启用! 感谢您的帮助~");
        _logger.Info("初始化 Sentry...");

        try
        {
            var options = new SentryOptions
            {
                Dsn = "https://47d02440aea714408676ad96c727d0f4@o4512552875327488.ingest.us.sentry.io/4512552883912704",
                Release = $"superautoisland@{GlobalConstants.Version}",
                Environment = GlobalConstants.Environment,
                AutoSessionTracking = false,
                SendClientReports = false,
                Debug = false,
                DefaultTags =
                {
                    ["classisland"] = Assembly.GetAssembly(typeof(IAppHost))?.GetName().Version?.ToString() ?? "0.0.0.0"
                }
            };

            options.AddExceptionFilter(new SentryExceptionFilter());
            options.SetBeforeSend((e, _) => GlobalConstants.Configs.MainConfig?.Data.EnableSentry == true ? e : null);
            options.SetBeforeSendMetric(m => GlobalConstants.Configs.MainConfig?.Data.EnableSentry == true ? m : null);

            _sentryClient = new SentryClient(options);
            McpTelemetry.Initialize(_sentryClient, options);

            Dispatcher.UIThread.UnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;

            _logger.Info("Sentry 就绪");
        }
        catch (Exception ex)
        {
            _sentryClient = null;
            _logger.Error($"Sentry 初始化失败：{ex}");
        }
    }

    private void OnDispatcherUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var eventId = _sentryClient?.CaptureException(e.Exception) ?? SentryId.Empty;
        _logger.Error($"UI 线程未处理异常（Sentry 事件 {eventId}）：{e.Exception.GetType().FullName}: {e.Exception.Message}");
    }

    private void OnAppDomainUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is not Exception ex || _sentryClient is null)
            return;

        _sentryClient.CaptureException(ex);
        McpTelemetry.Shutdown();

        // 进程即将结束，尽力把事件发出去
        try
        {
            _sentryClient.FlushAsync(TimeSpan.FromSeconds(5)).Wait(TimeSpan.FromSeconds(6));
        }
        catch (Exception flushException)
        {
            _logger.Error($"刷新 Sentry 事件失败：{flushException}");
        }
    }
}