using SuperAutoIsland.Services.Config;

namespace SuperAutoIsland.Shared;

/// <summary>
///     公开常量
/// </summary>
public static class GlobalConstants
{
    /// <summary>
    ///     插件路径
    /// </summary>
    public static string? PluginFolder { get; set; }

    /// <summary>
    ///     插件配置路径
    /// </summary>
    public static string? PluginConfigFolder { get; set; }

    public static string Codename => "Sandrone";
    public static string Version => Plugin.Current!.Info.Manifest.Version;
    public static string DisplayVersion => $"{Version} (Codename {Codename})";

#if DEBUG
    public static string Environment => "debug";
#else
    public static string Environment => "prod";
#endif

    /// <summary>
    ///     配置集
    /// </summary>
    public static class Configs
    {
        public static MainConfigHandler? MainConfig { get; set; }
        public static ProjectConfigHandler? ProjectConfig { get; set; }
    }

    /// <summary>
    ///     资源
    /// </summary>
    public static class Assets
    {
        public static readonly string AsciiLogo = "稍后再说";
        public static readonly Guid ProjectNullGuid = Guid.Parse("8ca34af7-03cb-47ab-a630-0083dc942135");
    }

    /// <summary>
    ///     JavaScript 空文件
    /// </summary>
    public const string JavaScriptEmptyFile = """
                                              (async () => {
                                                  // Write Your Code Here.
                                              })();
                                              """;
}