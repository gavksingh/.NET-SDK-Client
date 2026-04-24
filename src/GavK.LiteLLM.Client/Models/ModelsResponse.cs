using System.Text.Json.Serialization;

namespace GavK.LiteLLM.Client.Models;

public sealed class ModelsResponse
{
    [JsonPropertyName("object")]
    public string? Object { get; set; }

    [JsonPropertyName("data")]
    public IList<ModelInfo> Data { get; set; } = new List<ModelInfo>();
}

public sealed class ModelInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("object")]
    public string? Object { get; set; }

    [JsonPropertyName("owned_by")]
    public string? OwnedBy { get; set; }

    [JsonPropertyName("created")]
    public long Created { get; set; }
}
