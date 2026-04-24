using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using GavK.LiteLLM.Client.Models;

namespace GavK.LiteLLM.Client;

/// <summary>
/// Typed .NET client for LiteLLM's proxy / MCP gateway.
///
/// Supports:
///   • OpenAI-compatible chat completions against 100+ providers (OpenAI, Anthropic,
///     Gemini, Bedrock, Azure, Mistral, local Ollama, …) via a single LiteLLM endpoint.
///   • Server-Sent-Events streaming surfaced as <see cref="IAsyncEnumerable{T}"/>.
///   • The MCP tools endpoints LiteLLM exposes (<c>/mcp/tools</c>, <c>/mcp/tools/call</c>).
/// </summary>
public class LiteLlmClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
    };

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly LiteLlmClientOptions _options;

    public LiteLlmClient(LiteLlmClientOptions options) : this(options, new HttpClient(), ownsHttp: true) { }

    public LiteLlmClient(LiteLlmClientOptions options, HttpClient httpClient)
        : this(options, httpClient, ownsHttp: false) { }

    private LiteLlmClient(LiteLlmClientOptions options, HttpClient httpClient, bool ownsHttp)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _ownsHttp = ownsHttp;

        if (_http.BaseAddress is null)
            _http.BaseAddress = EnsureTrailingSlash(options.BaseUrl);
        if (options.Timeout is { } t)
            _http.Timeout = t;

        if (!string.IsNullOrWhiteSpace(options.ApiKey))
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);

        foreach (var kv in options.DefaultHeaders)
            _http.DefaultRequestHeaders.TryAddWithoutValidation(kv.Key, kv.Value);

        if (!_http.DefaultRequestHeaders.UserAgent.Any())
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("GavK.LiteLLM.Client/0.1.0");
    }

    private static Uri EnsureTrailingSlash(Uri u)
        => u.AbsoluteUri.EndsWith("/") ? u : new Uri(u.AbsoluteUri + "/");

    // ───────────────────────────── Chat completions ─────────────────────────────

    /// <summary>Create a (non-streaming) chat completion.</summary>
    public async Task<ChatCompletionResponse> CreateChatCompletionAsync(
        ChatCompletionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        request.Stream = false;

        using var http = BuildJsonRequest(HttpMethod.Post, "chat/completions", request);
        using var resp = await _http.SendAsync(http, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(resp, cancellationToken).ConfigureAwait(false);

#if NET5_0_OR_GREATER
        await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
#else
        using var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
#endif
        var parsed = await JsonSerializer.DeserializeAsync<ChatCompletionResponse>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
        return parsed ?? throw new LiteLlmException(resp.StatusCode, null, "Empty response body");
    }

    /// <summary>
    /// Create a streaming chat completion. Each yielded <see cref="ChatCompletionResponse"/>
    /// carries <c>Choices[i].Delta</c> with incremental content.
    /// </summary>
    public async IAsyncEnumerable<ChatCompletionResponse> StreamChatCompletionAsync(
        ChatCompletionRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        request.Stream = true;

        using var http = BuildJsonRequest(HttpMethod.Post, "chat/completions", request);
        http.Headers.Accept.Clear();
        http.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var resp = await _http.SendAsync(http, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(resp, cancellationToken).ConfigureAwait(false);

#if NET5_0_OR_GREATER
        await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
#else
        using var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
#endif
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (!reader.EndOfStream)
        {
            cancellationToken.ThrowIfCancellationRequested();
#if NET7_0_OR_GREATER
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
#else
            var line = await reader.ReadLineAsync().ConfigureAwait(false);
#endif
            if (line is null) break;
            if (line.Length == 0) continue;
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;

            var payload = line.Substring(5).TrimStart();
            if (payload.Length == 0) continue;
            if (payload == "[DONE]") yield break;

            ChatCompletionResponse? chunk;
            try
            {
                chunk = JsonSerializer.Deserialize<ChatCompletionResponse>(payload, JsonOptions);
            }
            catch (JsonException)
            {
                continue; // skip malformed keep-alive / comment frames
            }
            if (chunk is not null) yield return chunk;
        }
    }

    // ───────────────────────────── Models ─────────────────────────────

    /// <summary>List models the gateway exposes.</summary>
    public async Task<ModelsResponse> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        using var resp = await _http.GetAsync("models", cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(resp, cancellationToken).ConfigureAwait(false);
#if NET5_0_OR_GREATER
        await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
#else
        using var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
#endif
        return (await JsonSerializer.DeserializeAsync<ModelsResponse>(stream, JsonOptions, cancellationToken).ConfigureAwait(false))
               ?? new ModelsResponse();
    }

    // ───────────────────────────── MCP tools ─────────────────────────────

    /// <summary>List MCP tools exposed by the LiteLLM MCP gateway (<c>GET /mcp/tools</c>).</summary>
    public async Task<IReadOnlyList<McpTool>> ListMcpToolsAsync(CancellationToken cancellationToken = default)
    {
        using var resp = await _http.GetAsync("mcp/tools", cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(resp, cancellationToken).ConfigureAwait(false);
#if NET5_0_OR_GREATER
        await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
#else
        using var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
#endif
        // Gateway may return either { "tools": [...] } or a bare array; accept both.
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            return JsonSerializer.Deserialize<List<McpTool>>(doc.RootElement.GetRawText(), JsonOptions)
                   ?? new List<McpTool>();
        }
        var wrapped = JsonSerializer.Deserialize<McpToolsResponse>(doc.RootElement.GetRawText(), JsonOptions);
        return (IReadOnlyList<McpTool>)(wrapped?.Tools ?? new List<McpTool>());
    }

    /// <summary>Invoke an MCP tool (<c>POST /mcp/tools/call</c>).</summary>
    public async Task<McpCallToolResponse> CallMcpToolAsync(
        string name,
        IDictionary<string, object?> arguments,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Tool name required.", nameof(name));
        var body = new McpCallToolRequest { Name = name, Arguments = arguments ?? new Dictionary<string, object?>() };
        using var http = BuildJsonRequest(HttpMethod.Post, "mcp/tools/call", body);
        using var resp = await _http.SendAsync(http, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(resp, cancellationToken).ConfigureAwait(false);
#if NET5_0_OR_GREATER
        await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
#else
        using var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
#endif
        return (await JsonSerializer.DeserializeAsync<McpCallToolResponse>(stream, JsonOptions, cancellationToken).ConfigureAwait(false))
               ?? new McpCallToolResponse();
    }

    // ───────────────────────────── Internals ─────────────────────────────

    private static HttpRequestMessage BuildJsonRequest<T>(HttpMethod method, string relativePath, T body)
    {
        var req = new HttpRequestMessage(method, relativePath)
        {
            Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json"),
        };
        return req;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        if (resp.IsSuccessStatusCode) return;
#if NET5_0_OR_GREATER
        var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
#else
        var body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
#endif
        throw new LiteLlmException(resp.StatusCode, body, $"LiteLLM request failed: {(int)resp.StatusCode} {resp.ReasonPhrase}");
    }

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }
}
