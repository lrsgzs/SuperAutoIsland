using System.ComponentModel;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using SuperAutoIsland.Abstractions;
using SuperAutoIsland.Attributes;

namespace SuperAutoIsland.Models.Settings;

/// <summary>
///     主设置模型
/// </summary>
public partial class MainConfigModel : RestartAwareObservableObject
{
    [ObservableProperty]
    private bool _enableEasterEggs;

    /// <summary>
    ///     构造函数。
    ///     <para>
    ///         属性初始化器会直接写入后备字段、不会经过 setter，因此这里需要为初始实例补上子配置的变更订阅，
    ///         否则子项变化不会冒泡到 <see cref="ObservableObject.PropertyChanged" />，配置也不会即时保存。
    ///     </para>
    /// </summary>
    public MainConfigModel()
    {
        ProfileFeatures.PropertyChanged += OnProfileFeaturesChanged;
        AppSettingsBlocks.PropertyChanged += OnAppSettingsBlocksChanged;
        BlocklyCategories.PropertyChanged += OnBlocklyCategoriesChanged;
    }

    /// <summary>
    ///     服务器端口号
    /// </summary>
    [ObservableProperty]
    [property: RestartRequired]
    private string _serverPort = "21870";
    
    /// <summary>
    ///     是否启用遥测
    /// </summary>
    [ObservableProperty]
    [property: RestartRequired]
    private bool _enableSentry = true;
    
    /// <summary>
    ///     是否启用 MCP
    /// </summary>
    [ObservableProperty]
    [property: RestartRequired]
    private bool _enableMcpServer = false;
    
    /// <summary>
    ///     MCP 服务器端口号
    /// </summary>
    [ObservableProperty]
    [property: RestartRequired]
    private string _mcpServerPort = "21879";

    /// <summary>
    ///     是否启用档案功能
    /// </summary>
    [ObservableProperty]
    [property: RestartRequired]
    private bool _enableProfileFeatures;

    /// <summary>
    ///     档案功能设置（板块的读写开关）。子功能开关无需重启即可生效。
    /// </summary>
    public ProfileFeaturesModel ProfileFeatures
    {
        get;
        set
        {
            if (value is null || ReferenceEquals(value, field)) return;
            field.PropertyChanged -= OnProfileFeaturesChanged;
            field = value;
            field.PropertyChanged += OnProfileFeaturesChanged;
            OnPropertyChanged();
        }
    } = new();

    /// <summary>
    ///     是否启用应用设置积木（实验性功能）。
    /// </summary>
    [ObservableProperty]
    [property: RestartRequired]
    private bool _enableAppSettingsBlocks;

    /// <summary>
    ///     是否启用「SAI 文件操作」积木（实验性功能）。
    /// </summary>
    [ObservableProperty]
    [property: RestartRequired]
    private bool _enableFileBlocks;

    /// <summary>
    ///     应用设置积木设置（要展示的设置项）。子项变化无需重启即可生效。
    /// </summary>
    public AppSettingsBlocksModel AppSettingsBlocks
    {
        get;
        set
        {
            if (value is null || ReferenceEquals(value, field)) return;
            field.PropertyChanged -= OnAppSettingsBlocksChanged;
            field = value;
            field.PropertyChanged += OnAppSettingsBlocksChanged;
            OnPropertyChanged();
        }
    } = new();

    /// <summary>
    ///     是否使用应用内编辑器（实验性功能）。
    /// </summary>
    [ObservableProperty]
    private bool _enableInAppBlocklyEditor = false;

    /// <summary>
    ///     是否使用应用内 JS 编辑器（实验性功能）。
    /// </summary>
    [ObservableProperty]
    private bool _enableInAppJsEditor = false;

    /// <summary>
    ///     实际是否使用应用内 JS 编辑器。
    /// </summary>
    [JsonIgnore]
    public bool IsInAppJsEditorEnabled => EnableInAppJsEditor || OperatingSystem.IsAndroid();

    /// <summary>
    ///     Blockly 分类展示设置（工具箱中的顺序与是否展示）。子项变化无需重启即可生效。
    /// </summary>
    public BlocklyCategoriesModel BlocklyCategories
    {
        get;
        set
        {
            if (value is null || ReferenceEquals(value, field)) return;
            field.PropertyChanged -= OnBlocklyCategoriesChanged;
            field = value;
            field.PropertyChanged += OnBlocklyCategoriesChanged;
            OnPropertyChanged();
        }
    } = new();

    /// <summary>
    ///     脚本 localStorage 的数据（键值都是字符串）。
    /// </summary>
    public Dictionary<string, string> ScriptLocalStorage
    {
        get;
        // 配置文件里没有这一项、或者被写成 null 时兜住，避免脚本侧空引用
        set => field = value ?? [];
    } = [];

    /// <summary>
    ///     脚本改动了 <see cref="ScriptLocalStorage" /> 之后调用，触发主配置保存。
    /// </summary>
    public void NotifyScriptLocalStorageChanged()
    {
        OnPropertyChanged(nameof(ScriptLocalStorage));
    }

    /// <summary>
    ///     档案功能子开关变化时保存配置（不请求重启）。
    /// </summary>
    private void OnProfileFeaturesChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ProfileFeatures));
    }

    /// <summary>
    ///     应用设置积木的选择变化时向上转发，便于配置保存与积木重建（不请求重启）。
    /// </summary>
    private void OnAppSettingsBlocksChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(AppSettingsBlocks));
    }

    /// <summary>
    ///     分类顺序或显示选择变化时向上转发，便于配置保存与积木分类重建（不请求重启）。
    /// </summary>
    private void OnBlocklyCategoriesChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(BlocklyCategories));
    }
}