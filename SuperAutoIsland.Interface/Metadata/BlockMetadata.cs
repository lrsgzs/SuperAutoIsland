using System.Text.Json.Serialization;
using ClassIsland.Core.Icons;

namespace SuperAutoIsland.Interface.Metadata;

public class BlockMetadata(string id)
{
    /// <summary>
    /// 积木种类
    /// </summary>
    public required BlockKind Kind { get; set; }

    /// <summary>
    /// 积木 id
    /// </summary>
    public string Id { get; set; } = id;
    
    /// <summary>
    /// 积木名称
    /// </summary>
    public required string Name { get; set; }
    
    /// <summary>
    /// 积木图标。(GlyphName, Glyph)
    /// </summary>
    public (string, string) Icon { get; set; } = ("操作", FluentIcons.SettingsRegular);
    
    /// <summary>
    /// 积木工具提示（Blockly 可见）
    /// </summary>
    public string Tooltip { get; set; } = string.Empty;
    
    /// <summary>
    /// 积木描述（仅在 js 文档--future 和 mcp 可见，用于提醒如何正确传入参数）
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// 积木字段字典
    /// </summary>
    [JsonConverter(typeof(PolymerDictionaryConverter<string, Field>))]
    public Dictionary<string, Field> Fields { get; set; } = [];

    /// <summary>
    /// 内联显示积木 shadow block 参数？
    /// </summary>
    public bool InlineBlock { get; set; } = false;
    
    /// <summary>
    /// 内联显示积木字段？
    /// </summary>
    public bool InlineField { get; set; } = false;

    /// <summary>
    ///     数据块的输出结果类型（JS 类型名），用于前端 Blockly 的类型检查。
    /// </summary>
    /// <remarks>
    ///     输出 <c>Array</c> 时请返回真正的数组（例如 <c>string[]</c> / <c>object[]</c>）：
    ///     脚本跑在 Jint 上，<c>List&lt;T&gt;</c> 会被包装成 CLR 对象，虽然能取下标、读 <c>length</c>，
    ///     但 <c>.slice()</c> / <c>.sort()</c> 这类数组方法会失效（列表积木会直接报错）。
    /// </remarks>
    public string DataOutput { get; set; } = "String";
}