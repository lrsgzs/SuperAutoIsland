using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Helpers.UI;
using ClassIsland.Core.Icons;
using ClassIsland.Core.Models.UI;
using ClassIsland.Shared;
using FluentAvalonia.UI.Controls;
using SuperAutoIsland.Interface.Services;
using SuperAutoIsland.Models.Settings;
using SuperAutoIsland.Shared;

namespace SuperAutoIsland.Views.SettingPages;

/// <summary>
///     「SuperAutoIsland 主页」视图
/// </summary>
[HidePageTitle]
[Group("sai.settings")]
[SettingsPageInfo("sai.settings.main", "主设置", FluentIcons.HomeRegular, FluentIcons.HomeFilled)]
public partial class MainSettingsPage : SettingsPageBase
{
    private int _clickCounts;
    private bool _isRequestedRestart;

    public MainSettingsPage()
    {
        Settings = GlobalConstants.Configs.MainConfig!.Data;
        InitializeComponent();

        Settings.RestartPropertyChanged += SettingsOnRestartPropertyChanged;
        Settings.PropertyChanged += SettingsOnPropertyChanged;

        DebugComboBox.ItemsSource = ActionSerializer.GetActionsId();
    }

    public MainConfigModel Settings { get; set; }

    /// <summary>
    ///     本页的某个开关需要重启才能生效：请求重启应用。
    ///     只响应本页展示的设置项，避免与其它设置页重复提示。
    /// </summary>
    private void SettingsOnRestartPropertyChanged(string propertyName)
    {
        if (propertyName is not (nameof(MainConfigModel.ServerPort)
            or nameof(MainConfigModel.EnableMcpServer)
            or nameof(MainConfigModel.McpServerPort)))
        {
            return;
        }

        if (_isRequestedRestart)
        {
            return;
        }

        RequestRestart();
        _isRequestedRestart = true;
    }

    /// <summary>
    ///     彩蛋开关变化时立即重置彩蛋界面并刷新积木元数据，
    ///     避免关闭彩蛋后 Sandrone 背景仍然显示、积木默认文案仍是旧值。
    /// </summary>
    private void SettingsOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainConfigModel.EnableEasterEggs))
        {
            return;
        }

        ResetEasterEggs();
        IAppHost.GetService<ISaiServer>().NotifyCategoryUpdated();
    }

    /// <summary>
    ///     重置彩蛋界面状态
    /// </summary>
    private void ResetEasterEggs()
    {
        ImageVisibility.IsVisible = false;
        ImageVisibility.IsChecked = false;
        _clickCounts = 0;
    }

    /// <summary>
    ///     查看日志点击事件
    /// </summary>
    private void ViewLogsButton_OnClick(object? sender, RoutedEventArgs e)
    {
        IAppHost.GetService<SaiLogsView>().Open();
    }

    /// <summary>
    ///     查看 MCP 连接说明：端点、客户端配置片段与注意事项。
    /// </summary>
    private async void ShowMcpInstructionButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!Settings.EnableMcpServer)
        {
            this.ShowWarningToast("当前未启用 MCP 服务器。请先启用再查看连接说明。");
            return;
        }

        var port = string.IsNullOrWhiteSpace(Settings.McpServerPort) ? "21879" : Settings.McpServerPort.Trim();
        var endpoint = $"http://localhost:{port}/mcp";
        var statusHint = Settings.EnableMcpServer
                             ? "MCP 已启用。若刚修改过开关或端口，请先重启 ClassIsland 再连接。"
                             : "当前未启用 MCP：请先打开上一个开关，重启 ClassIsland 后再连接。";

        var text = $"""
                    {statusHint}
                    要连接，请在在支持 MCP 的客户端里添加下方 Streamable HTTP 服务器，无需鉴权头。
                    端点：{endpoint}

                    如果你不知道如何连接，请咨询你使用的 Agent。
                    """;

        var dialog = new FAContentDialog
        {
            Title = "MCP 连接说明",
            Content = new SelectableTextBlock
            {
                MaxWidth = 560,
                TextWrapping = TextWrapping.Wrap,
                Text = text
            },
            PrimaryButtonText = "关闭",
            SecondaryButtonText = "复制并关闭",
            DefaultButton = FAContentDialogButton.Primary
        };

        var result = await dialog.ShowAsync(TopLevel.GetTopLevel(this));

        if (result == FAContentDialogResult.Primary)
        {
            return;
        }
        
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard == null)
            {
                this.ShowErrorToast("无法访问剪贴板。");
                return;
            }

            await clipboard.SetTextAsync(text);
            this.ShowSuccessToast($"复制连接说明成功。");
        }
        catch (Exception ex)
        {
            this.ShowErrorToast("复制连接说明失败。", ex);
        }
    }

    private void DebugGetInfo_OnClick(object? sender, RoutedEventArgs e)
    {
        var selectedItem = DebugComboBox.SelectedItem;
        if (selectedItem is not string actionId) return;

        DebugTextBox.Text = ActionSerializer.GetActionInfo(actionId);
    }

    private void EasterEggsItem_OnClick(object? sender, PointerPressedEventArgs e)
    {
        if (!Settings.EnableEasterEggs)
        {
            ResetEasterEggs();
            return;
        }

        _clickCounts++;

        if (_clickCounts >= 50)
        {
            ImageVisibility.IsVisible = true;
        }
    }

    private void ImageVisibility_OnIsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (!(ImageVisibility.IsChecked ?? false))
            return;

        this.ShowToast(new ToastMessage
        {
            Message = "SuperAutoIsland 1周年快乐。\n愿 SAI 能够继续前进，成就更好的自动化！",
            AutoClose = true,
            Duration = TimeSpan.FromSeconds(10)
        });

        var action = new Button
        {
            Content = "因为，我们本就是一个人啊...",
            Theme = this.FindResource("TransparentButton") as ControlTheme
        };

        action.Click += (_, _) =>
        {
            this.ShowToast(new ToastMessage
            {
                Title = "那些我们所留驻的...",
                Message = "留住珍贵之物的方法并不只有坚守你已有的东西。\n只要愿意伸出手去争取，那么你得到的会比你想的多得多。",
                AutoClose = true,
                Duration = TimeSpan.FromSeconds(5)
            });
        };

        this.ShowToast(new ToastMessage
        {
            Title = "我的...愿望是...",
            Message = "我知道的，我一直知道",
            ActionContent = action,
            AutoClose = true,
            Duration = TimeSpan.FromSeconds(5)
        });
    }
}