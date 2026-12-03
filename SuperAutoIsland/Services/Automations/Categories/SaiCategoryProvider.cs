using ClassIsland.Core.Icons;
using SuperAutoIsland.Interface.Metadata;
using SuperAutoIsland.Interface.Services;
using SuperAutoIsland.Models.Actions;
using SuperAutoIsland.Services.Automations.Blocks.Dialogs;
using SuperAutoIsland.Services.Automations.Blocks.DynamicText;
using SuperAutoIsland.Shared;

namespace SuperAutoIsland.Services.Automations.Categories;

/// <summary>
///     「SuperAutoIsland」分类提供方
/// </summary>
public class SaiCategoryProvider : ICategoryProvider
{
    /// <inheritdoc />
    public CategoryMetadata Metadata => new("SuperAutoIsland")
    {
        Icon = ("皮皮岛", FluentIcons.VehicleCarRegular),
        Colors = new CategoryColors("#3A608F")
    };

    /// <inheritdoc />
    public void Build(BlocksRegister it)
    {
        it
            .AddLabel("动态文本")
            .AddBlock(new BlockMetadata("sai.actions.setDynamicText")
            {
                Kind = BlockKind.Action,
                Name = "设置动态文本",
                Icon = ("文本编辑", FluentIcons.TextEditStyleRegular),
                Fields = new Dictionary<string, Field>
                {
                    ["Key"] = BasicFields.Text("编号"),
                    ["IncludeText"] = BasicFields.Boolean("包含文本?", true),
                    ["Value"] = BasicFields.Text("文本")
                }
            })
            .AddBlock(new BlockMetadata("sai.actions.setDynamicTextColor")
            {
                Kind = BlockKind.Action,
                Name = "设置动态文本颜色",
                Icon = ("文本颜色", FluentIcons.TextColorRegular),
                Fields = new Dictionary<string, Field>
                {
                    ["Key"] = BasicFields.Text("编号"),
                    ["UseDefaultColor"] =
                        BasicFields.Boolean("使用默认颜色?", true),
                    ["Color"] = BasicFields.Color("颜色")
                }
            })
            .AddBlock(new BlockMetadata("sai.actions.setDynamicTextIcon")
            {
                Kind = BlockKind.Action,
                Name = "设置动态文本图标",
                Icon = ("图标", FluentIcons.IconsRegular),
                Fields = new Dictionary<string, Field>
                {
                    ["Key"] = BasicFields.Text("编号"),
                    ["IncludeIcon"] = BasicFields.Boolean("包含图标?", true),
                    ["Icon"] = BasicFields.Icon(
                        "图标",
                        SetDynamicTextIconActionSettings.DefaultIcon)
                }
            })
            .AddBlock<GetDynamicTextBlock>()
            .AddBlock<GetDynamicTextIconBlock>()
            .AddBlock<GetDynamicTextColorBlock>()
            .AddLabel("项目")
            .AddBlock(new BlockMetadata("sai.actions.runBlockly")
            {
                Kind = BlockKind.Action,
                Name = "运行 Blockly 项目",
                Icon = ("Blockly 项目",
                        FluentIcons.AlignSpaceEvenlyVerticalRegular),
                Fields = new Dictionary<string, Field>
                {
                    ["ProjectGuid"] =
                        BasicFields.DynamicDropdown(
                            "", "sai.actions.runBlockly.options")
                }
            })
            .AddBlock(new BlockMetadata("sai.actions.runJavaScript")
            {
                Kind = BlockKind.Action,
                Name = "运行 JavaScript 行动",
                Icon = ("JavaScript 项目", FluentIcons.JavascriptRegular),
                Fields = new Dictionary<string, Field>
                {
                    ["ProjectGuid"] =
                        BasicFields.DynamicDropdown(
                            "", "sai.actions.runJavaScript.options")
                }
            })
            .AddBlock(new BlockMetadata("sai.actions.runActionSet")
            {
                Kind = BlockKind.Action,
                Name = "运行可复用的行动组",
                Icon = ("行动组", FluentIcons.AirplaneTakeOffRegular),
                Fields = new Dictionary<string, Field>
                {
                    ["ProjectGuid"] =
                        BasicFields.DynamicDropdown(
                            "", "sai.actions.runActionSet.options")
                }
            })
            .AddBlock(new BlockMetadata("sai.rules.runCiRuleset")
            {
                Kind = BlockKind.Rule,
                Name = "运行可复用的规则集",
                Icon = ("规则集", FluentIcons.TagMultipleRegular),
                Fields = new Dictionary<string, Field>
                {
                    ["ProjectGuid"] =
                        BasicFields.DynamicDropdown(
                            "", "sai.rules.runCiRuleset.options")
                }
            })
            .AddLabel("对话框")
            .AddBlock(new BlockMetadata("sai.rules.dialogs.yesNo")
            {
                Kind = BlockKind.Rule,
                Name = "YesNo 对话框",
                Icon = ("对话框", FluentIcons.WindowHeaderHorizontalRegular),
                Fields = new Dictionary<string, Field>
                {
                    ["dummy1"] = BasicFields.Dummy(""),
                    ["Header"] =
                        BasicFields.Text("标题", DialogDefaults.YesNoHeader),
                    ["Message"] =
                        BasicFields.Text("消息", DialogDefaults.YesNoMessage),
                    ["YesText"] = BasicFields.Text("「Yes」按钮文本", "是"),
                    ["NoText"] = BasicFields.Text("「No」按钮文本", "否"),
                    ["PreferYes"] =
                        BasicFields.Boolean("默认按钮为「Yes」？", true),
                    ["Topmost"] = BasicFields.Boolean("置顶？"),
                    ["CountdownEnabled"] = BasicFields.Boolean("启用倒计时？"),
                    ["CountdownMode"] = BasicFields.Dropdown("倒计时模式", [
                        ("可交互前倒计时", "0"), ("自动 Yes 倒计时", "1"),
                        ("自动 No 倒计时", "2")
                    ], true),
                    ["CountdownTime"] = BasicFields.Number("倒计时时长(s)", 5)
                }
            })
            .AddBlock<TextDialogBlock>()
            .AddBlock<SelectingDialogBlock>();
    }
}