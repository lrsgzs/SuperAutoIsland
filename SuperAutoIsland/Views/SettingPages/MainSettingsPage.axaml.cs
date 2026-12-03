using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Helpers.UI;
using ClassIsland.Core.Icons;
using ClassIsland.Core.Models.UI;
using ClassIsland.Shared;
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
        if (propertyName != nameof(MainConfigModel.ServerPort))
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