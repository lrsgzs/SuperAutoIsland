using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Models.UI;
using FluentAvalonia.UI.Controls;
using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Views;

/// <summary>
///     「Blockly 编辑器」视图。
/// </summary>
public partial class BlocklyEditorView : ViewBase
{
    private const string ExitConfirmedResult = "exit";
    private const string ExitCancelledResult = "cancel";

    /// <summary>
    ///     可选的 CDP 远程调试端口。
    /// </summary>
    private static readonly string? RemoteDebuggingPort =
        Environment.GetEnvironmentVariable("SAI_WEBVIEW_REMOTE_DEBUG_PORT");

    private readonly Logger<BlocklyEditorView> _logger = new();

    private bool _isExitConfirmed;
    private bool _isExitConfirmationShowing;

    public BlocklyEditorView()
    {
        InitializeComponent();
        EditorWebView.EnvironmentRequested += OnWebViewEnvironmentRequested;
        Closing += OnClosing;
    }

    public void LoadEditor(Uri uri, string? title = null)
    {
        Header = string.IsNullOrWhiteSpace(title) ? "Blockly 编辑器" : $"Blockly 编辑器 - {title}";
        EditorWebView.Source = BuildEditorUri(uri);
    }

    /// <summary>
    ///     给编辑器地址补上宿主相关的查询参数。
    ///     <c>header=false</c>：窗口标题栏已经画了图标与标题，网页里不用再来一遍；
    ///     <c>dark=dark|light|auto</c>：把当前 Avalonia 主题告诉网页；
    ///     <c>webview=true</c>：告诉网页自己在 WebView 里跑（关窗确认由宿主弹，网页不插手）。
    /// </summary>
    private static Uri BuildEditorUri(Uri uri)
    {
        var builder = new UriBuilder(uri);
        var query = new List<string>();

        foreach (var pair in builder.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var key = pair.Split('=', 2)[0];
            if (key is "header" or "dark" or "webview")
            {
                continue;
            }

            query.Add(pair);
        }

        query.Add("header=false");
        query.Add($"dark={ResolveThemeMode()}");
        query.Add("webview=true");
        builder.Query = string.Join('&', query);
        return builder.Uri;
    }

    /// <summary>
    ///     放行 DevTools
    /// </summary>
    private static void OnWebViewEnvironmentRequested(object? sender, WebViewEnvironmentRequestedEventArgs e)
    {
        e.EnableDevTools = true;

        if (string.IsNullOrWhiteSpace(RemoteDebuggingPort) ||
            e is not WindowsWebView2EnvironmentRequestedEventArgs windowsArgs)
        {
            return;
        }

        windowsArgs.AdditionalBrowserArguments = $"--remote-debugging-port={RemoteDebuggingPort}";
    }

    private static string ResolveThemeMode()
    {
        var variant = Application.Current?.RequestedThemeVariant;
        if (variant == ThemeVariant.Dark)
        {
            return "dark";
        }

        return variant == ThemeVariant.Light ? "light" : "auto";
    }

    private void OnClosing(object? sender, ViewClosingEventArgs e)
    {
        if (OperatingSystem.IsAndroid() || _isExitConfirmed || !e.IsCancelable)
        {
            return;
        }

        e.Cancel = true;
        Dispatcher.UIThread.Post(() => _ = ConfirmExitAsync());
    }

    private async Task ConfirmExitAsync()
    {
        if (_isExitConfirmationShowing)
        {
            return;
        }

        var editorWindow = TopLevel;
        if (editorWindow == null)
        {
            _isExitConfirmed = true;
            return;
        }

        _isExitConfirmationShowing = true;
        try
        {
            var result = await new FATaskDialog
            {
                XamlRoot = editorWindow,
                Title = "退出 Blockly 编辑器",
                Content = "确定要退出 Blockly 编辑器吗？未保存的改动将会丢失。",
                Buttons =
                [
                    new FATaskDialogButton("退出", ExitConfirmedResult),
                    new FATaskDialogButton("取消", ExitCancelledResult)
                    {
                        IsDefault = true
                    }
                ]
            }.ShowAsync();

            if (!Equals(result, ExitConfirmedResult))
            {
                return;
            }

            _isExitConfirmed = true;
            Close();
        }
        catch (Exception exception)
        {
            _logger.Error("询问是否退出 Blockly 编辑器时出现异常。");
            _logger.FormatException(exception);
        }
        finally
        {
            _isExitConfirmationShowing = false;
        }
    }
}