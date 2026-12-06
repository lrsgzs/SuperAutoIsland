using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Enums.SettingsWindow;
using ClassIsland.Core.Icons;
using ClassIsland.Shared;
using SuperAutoIsland.Services;
using SuperAutoIsland.Services.Mcp;

namespace SuperAutoIsland.Views.SettingPages;

/// <summary>
///     「SuperAutoIsland 调试」视图：查看元素元数据，手动调用 MCP 工具。
/// </summary>
[SettingsPageInfo("sai.settings.debug", "SuperAutoIsland 调试",
                  FluentIcons.VehicleCarRegular, FluentIcons.VehicleCarFilled,
                  SettingsPageCategory.Debug)]
public partial class DebugSettingsPage : SettingsPageBase
{
    private static readonly JsonSerializerOptions PrettyJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly JsonSerializerOptions TemplateJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly Dictionary<string, McpTool> _tools = new(StringComparer.Ordinal);
    private bool _elementListsLoaded;

    public DebugSettingsPage()
    {
        InitializeComponent();

        // 元素信息调试
        Loaded += OnLoadedAsync;

        // MCP 调试
        var server = Server;
        if (server is null)
        {
            RunToolItem.IsEnabled = false;
            StatusText.Text = "MCP 服务不可用（插件可能尚未加载完成）";
            return;
        }

        var names = new List<string>();
        foreach (var tool in server.Tools.OrderBy(tool => tool.Name, StringComparer.Ordinal))
        {
            _tools[tool.Name] = tool;
            names.Add(tool.Name);
        }

        ToolComboBox.ItemsSource = names;
        if (names.Count > 0)
        {
            ToolComboBox.SelectedIndex = 0;
        }
        else
        {
            RunToolItem.IsEnabled = false;
            StatusText.Text = "没有可用的工具";
        }
    }

    private static SaiMcpServer? Server
    {
        get
        {
            try
            {
                return IAppHost.Host is null ? null : IAppHost.GetService<SaiMcpServer>();
            }
            catch
            {
                return null;
            }
        }
    }

    private async void OnLoadedAsync(object? sender, RoutedEventArgs e)
    {
        await LoadElementListsAsync();
    }

    /// <summary>
    ///     四个下拉框的候选项都来自 sai_list_elements，按 kind 各拉一次。
    /// </summary>
    private async Task LoadElementListsAsync()
    {
        if (_elementListsLoaded) return;
        _elementListsLoaded = true;

        var server = Server;
        if (server is null)
        {
            InfoTextBox.Text = "MCP 服务不可用（插件可能尚未加载完成）";
            return;
        }

        try
        {
            ActionsComboBox.ItemsSource = await ListElementsAsync(server, "action");
            RulesComboBox.ItemsSource = await ListElementsAsync(server, "rule");
            TriggersComboBox.ItemsSource = await ListElementsAsync(server, "trigger");
            BlocksComboBox.ItemsSource = await ListElementsAsync(server, "block");

            if (ActionsComboBox.ItemCount > 0) ActionsComboBox.SelectedIndex = 0;
            if (RulesComboBox.ItemCount > 0) RulesComboBox.SelectedIndex = 0;
            if (TriggersComboBox.ItemCount > 0) TriggersComboBox.SelectedIndex = 0;
            if (BlocksComboBox.ItemCount > 0) BlocksComboBox.SelectedIndex = 0;
        }
        catch (Exception exception)
        {
            InfoTextBox.Text = "读取元素列表失败：\n" + exception.Message;
        }
    }

    private static async Task<List<ElementItem>> ListElementsAsync(SaiMcpServer server, string kind)
    {
        // 放到线程池：工具处理器会同步读注册表，别卡在 UI 线程上
        var result = await Task.Run(() => server.InvokeToolAsync("sai_list_elements",
                                                                 new JsonObject
                                                                 {
                                                                     ["kind"] = kind,
                                                                     ["limit"] = 1000
                                                                 }));

        if (result.IsError)
        {
            throw new InvalidOperationException(result.Text);
        }

        var items = result.Structured?["items"] as JsonArray;
        if (items is null) return [];

        var list = new List<ElementItem>(items.Count);
        foreach (var node in items)
        {
            if (node is not JsonObject item) continue;
            var id = item["id"]?.GetValue<string>();
            if (string.IsNullOrEmpty(id)) continue;
            list.Add(new ElementItem(id, item["name"]?.GetValue<string>() ?? id));
        }

        return list;
    }

    private async void GetActionInfo_OnClick(object? sender, RoutedEventArgs e)
    {
        var kind = (sender as Button)?.Tag as string;
        var comboBox = kind switch
        {
            "action"  => ActionsComboBox,
            "rule"    => RulesComboBox,
            "trigger" => TriggersComboBox,
            "block"   => BlocksComboBox,
            _         => null
        };

        if (kind is null || comboBox is null) return;

        if (comboBox.SelectedItem is not ElementItem item)
        {
            InfoTextBox.Text = "先选择一个元素";
            return;
        }

        var server = Server;
        if (server is null)
        {
            InfoTextBox.Text = "MCP 服务不可用";
            return;
        }

        InfoTextBox.Text = "读取中…";
        try
        {
            var result = await Task.Run(() => server.InvokeToolAsync("sai_element_info",
                                                                     new JsonObject
                                                                     {
                                                                         ["kind"] = kind,
                                                                         ["id"] = item.Id
                                                                     }));

            InfoTextBox.Text = result.IsError
                ? "读取失败：\n" + result.Text
                : result.Structured?.ToJsonString(PrettyJsonOptions) ?? result.Text;
        }
        catch (Exception exception)
        {
            InfoTextBox.Text = "读取失败：\n" + exception.Message;
        }
    }

    private void ToolComboBox_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ToolComboBox.SelectedItem is not string name || !_tools.TryGetValue(name, out var tool))
        {
            return;
        }

        ToolDescriptionItem.Description = tool.Description;
        ToolArgumentsItem.Description = DescribeArguments(tool);
        ArgumentsTextBox.Text = BuildArgumentsTemplate(tool.InputSchema);
        StatusText.Text = "";
    }

    private async void RunToolItem_OnClick(object? sender, RoutedEventArgs e)
    {
        var server = Server;
        if (server is null)
        {
            StatusText.Text = "MCP 服务不可用";
            return;
        }

        if (ToolComboBox.SelectedItem is not string toolName)
        {
            StatusText.Text = "先选一个工具";
            return;
        }

        JsonObject? arguments = null;
        if (!string.IsNullOrWhiteSpace(ArgumentsTextBox.Text))
        {
            try
            {
                arguments = JsonNode.Parse(ArgumentsTextBox.Text) as JsonObject
                            ?? throw new FormatException("顶层必须是 JSON 对象，例如 { \"id\": \"classisland.app.quit\" }");
            }
            catch (Exception exception)
            {
                ResultTextBox.Text = "参数解析失败：\n" + exception.Message;
                StatusText.Text = "参数不是合法的 JSON 对象";
                return;
            }
        }

        RunToolItem.IsEnabled = false;
        StatusText.Text = "执行中…";

        var stopwatch = Stopwatch.StartNew();
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        try
        {
            // 放到线程池：sai_run_js 这类工具会在调用线程上同步跑 Jint，不能让它卡住 UI 线程
            var result = await Task.Run(() => server.InvokeToolAsync(toolName, arguments, cts.Token), cts.Token);
            ResultTextBox.Text = result.Structured?.ToJsonString(PrettyJsonOptions) ?? result.Text;
            StatusText.Text = (result.IsError ? "工具返回错误" : "完成") + $" · {stopwatch.ElapsedMilliseconds} ms";
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            ResultTextBox.Text = "执行超时（5 分钟）";
            StatusText.Text = "超时";
        }
        catch (Exception exception)
        {
            ResultTextBox.Text = exception.ToString();
            StatusText.Text = "异常 · " + stopwatch.ElapsedMilliseconds + " ms";
        }
        finally
        {
            RunToolItem.IsEnabled = true;
        }
    }

    /// <summary>
    ///     把工具的 inputSchema 摊成参数列表（名称、类型、必填与否、说明、可选值），
    ///     否则界面上只有一个按必填项生成的模板，看不出还有哪些可选参数。
    /// </summary>
    private static string DescribeArguments(McpTool tool)
    {
        if (tool.InputSchema["properties"] is not JsonObject properties || properties.Count == 0)
        {
            return "这个工具没有参数，留空或 {} 即可。";
        }

        var required = tool.InputSchema["required"] as JsonArray;
        var requiredCount = required?.Count ?? 0;

        var builder = new StringBuilder();
        builder.Append("参数（").Append(properties.Count).Append(" 个，必填 ").Append(requiredCount).Append(" 个）：");

        foreach (var (name, node) in properties)
        {
            var type = node?["type"]?.GetValue<string>() ?? "any";
            var isRequired = required?.Any(item => item?.GetValue<string>() == name) == true;
            var description = node?["description"]?.GetValue<string>();

            builder.AppendLine();
            builder.Append("· ").Append(name).Append(": ").Append(type).Append(isRequired ? "，必填" : "，可选");
            if (!string.IsNullOrWhiteSpace(description)) builder.Append(" — ").Append(description);

            if (node?["enum"] is JsonArray choices && choices.Count > 0)
            {
                var values = choices.Select(item => item?.GetValue<string>()).Where(item => !string.IsNullOrEmpty(item));
                builder.AppendLine().Append("  可选值：").Append(string.Join(" / ", values));
            }

            if (node?["default"] is { } defaultValue)
            {
                builder.AppendLine().Append("  默认值：").Append(defaultValue.ToJsonString());
            }
        }

        builder.AppendLine().Append("模板里只放了必填参数；可选参数往 JSON 里加同名键即可。");
        return builder.ToString();
    }

    /// <summary>
    ///     按 inputSchema 的必填项生成一份参数模板，省得用户自己照着 schema 敲键名。
    /// </summary>
    private static string BuildArgumentsTemplate(JsonObject inputSchema)
    {
        if (inputSchema["required"] is not JsonArray required || required.Count == 0)
        {
            return "{}";
        }

        var properties = inputSchema["properties"] as JsonObject;
        var template = new JsonObject();
        foreach (var item in required)
        {
            var name = item?.GetValue<string>();
            if (string.IsNullOrEmpty(name)) continue;
            template[name] = Placeholder(properties?[name]);
        }

        return template.ToJsonString(TemplateJsonOptions);
    }

    private static JsonNode? Placeholder(JsonNode? property)
    {
        return property?["type"]?.GetValue<string>() switch
        {
            "integer" or "number" => 0,
            "boolean"             => false,
            "array"               => new JsonArray(),
            "object"              => new JsonObject(),
            _                     => ""
        };
    }

    private sealed record ElementItem(string Id, string Name)
    {
        public override string ToString() => $"{Name}（{Id}）";
    }

    private void ButtonCrash_OnClick(object? sender, RoutedEventArgs e)
    {
        throw new Exception("Crash test.");
    }
}
