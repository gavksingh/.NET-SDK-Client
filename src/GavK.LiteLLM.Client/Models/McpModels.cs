using System.Text.Json;
using System.Text.Json.Serialization;

namespace GavK.LiteLLM.Client.Models;

/// <summary>An MCP tool exposed through the LiteLLM MCP gateway.</summary>
public sealed class McpTool
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("inputSchema")]
    public JsonElement? InputSchema { get; set; }

    [JsonPropertyName("server_name")]
    public string? ServerName { get; set; }
}

public sealed class McpToolsResponse
{
    [JsonPropertyName("tools")]
    public IList<McpTool> Tools { get; set; } = new List<McpTool>();
}

public sealed class McpCallToolRequest
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("arguments")]
    public IDictionary<string, object?> Arguments { get; set; } = new Dictionary<string, object?>();
}

public sealed class McpCallToolResponse
{
    [JsonPropertyName("content")]
    public IList<McpContent> Content { get; set; } = new List<McpContent>();

    [JsonPropertyName("isError")]
    public bool IsError { get; set; }
}

public sealed class McpContent
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "text";

    [JsonPropertyName("text")]
    public string? Text { get; set; }
}
