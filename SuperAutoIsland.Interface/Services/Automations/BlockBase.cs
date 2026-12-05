using ClassIsland.Core.Icons;
using SuperAutoIsland.Interface.Metadata;

namespace SuperAutoIsland.Interface.Services.Automations;

/// <summary>
///     请不要在客户端直接继承此类！！！！
/// </summary>
public abstract class BlockBase
{
    /// <summary>
    /// 积木种类
    /// </summary>
    public virtual BlockKind Kind => BlockKind.Label;

    /// <summary>
    /// 积木 id
    /// </summary>
    public abstract string Id { get; }
    
    /// <summary>
    /// 积木名称
    /// </summary>
    public abstract string Name { get; }
    
    /// <summary>
    /// 积木图标。(GlyphName, Glyph)
    /// </summary>
    public virtual (string, string) Icon => ("操作", FluentIcons.SettingsRegular);
    
    /// <summary>
    /// 积木工具提示（Blockly 可见）
    /// </summary>
    public virtual string Tooltip => string.Empty;
    
    /// <summary>
    /// 积木描述（仅在 js 文档--future 和 mcp 可见，用于提醒如何正确传入参数）
    /// </summary>
    public virtual string Description => string.Empty;

    /// <summary>
    /// 内联显示积木 shadow block 参数？
    /// </summary>
    public virtual bool InlineBlock => false;
    
    /// <summary>
    /// 内联显示积木字段？
    /// </summary>
    public virtual bool InlineField => false;

    /// <summary>
    ///     数据块的输出结果类型（JS 类型名），用于前端 Blockly 的类型检查。
    /// </summary>
    /// <remarks>
    ///     输出 <c>Array</c> 时请返回真正的数组（例如 <c>string[]</c> / <c>object[]</c>）：
    ///     脚本跑在 Jint 上，<c>List&lt;T&gt;</c> 会被包装成 CLR 对象，虽然能取下标、读 <c>length</c>，
    ///     但 <c>.slice()</c> / <c>.sort()</c> 这类数组方法会失效（列表积木会直接报错）。
    /// </remarks>
    public virtual string DataOutput => "String";

    /// <summary>
    /// 字段获取方法
    /// </summary>
    /// <param name="it">字段注册器</param>
    public virtual void GetFields(FieldsRegister it) { }
}