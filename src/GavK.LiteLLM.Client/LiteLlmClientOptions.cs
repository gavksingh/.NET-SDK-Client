namespace GavK.LiteLLM.Client;

/// <summary>Configuration for <see cref="LiteLlmClient"/>.</summary>
public sealed class LiteLlmClientOptions
{
    /// <summary>Base URL of the LiteLLM proxy / MCP gateway, e.g. <c>http://localhost:4000</c>.</summary>
    public Uri BaseUrl { get; set; } = new("http://localhost:4000");

    /// <summary>API key sent as <c>Authorization: Bearer …</c>. Optional if the gateway is open.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Per-request timeout. Defaults to 100 seconds (HttpClient default).</summary>
    public TimeSpan? Timeout { get; set; }

    /// <summary>Extra headers added to every request.</summary>
    public IDictionary<string, string> DefaultHeaders { get; } = new Dictionary<string, string>();
}
