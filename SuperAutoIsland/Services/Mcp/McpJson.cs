using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SuperAutoIsland.Services.Mcp;

/// <summary>
///     MCP 输出用的 JSON 序列化设置：工具结果主要是给人（和 agent）读的文本，
///     所以不转义中文和引号（默认编码器会把中文写成 \uXXXX）。
/// </summary>
public static class McpJson
{
    /// <summary>共用的序列化选项。</summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>序列化一个 JSON 节点。</summary>
    public static string Serialize(JsonNode node) => node.ToJsonString(Options);
}
