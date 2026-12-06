using Avalonia.Interactivity;
using Avalonia.Platform;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Helpers.UI;
using SuperAutoIsland.Shared.Logger;

namespace SuperAutoIsland.Views;

/// <summary>
///     「SuperAutoIsland 隐私政策」视图
/// </summary>
public partial class PrivacyView : ViewBase
{
    private static readonly Uri PrivacyDocumentUri = new("avares://SuperAutoIsland/Assets/Privacy.md");

    private readonly Logger<PrivacyView> _logger = new();
    private bool _isDocumentLoaded;

    public PrivacyView()
    {
        InitializeComponent();
        Loaded += PrivacyView_OnLoaded;
    }

    /// <summary>
    ///     从程序集内嵌资源中读取隐私政策，并以 Markdown 渲染。
    /// </summary>
    private async void PrivacyView_OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (_isDocumentLoaded)
        {
            return;
        }

        _isDocumentLoaded = true;

        try
        {
            await using var stream = AssetLoader.Open(PrivacyDocumentUri);
            using var reader = new StreamReader(stream);
            MarkdownViewer.Markdown = await reader.ReadToEndAsync();
        }
        catch (Exception ex)
        {
            _logger.Error($"无法加载隐私政策文档：{PrivacyDocumentUri}");
            _logger.FormatException(ex);
            this.ShowErrorToast("无法加载隐私政策文档。", ex);
        }
    }
}
