using System.Net;
using System.Text.Json;
using GavK.LiteLLM.Client;
using GavK.LiteLLM.Client.Models;
using Xunit;

namespace GavK.LiteLLM.Client.Tests;

public class LiteLlmClientTests
{
    private static (LiteLlmClient client, MockHttpHandler handler) Build(string apiKey = "sk-test")
    {
        var handler = new MockHttpHandler();
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:4000/") };
        var client = new LiteLlmClient(new LiteLlmClientOptions { BaseUrl = http.BaseAddress!, ApiKey = apiKey }, http);
        return (client, handler);
    }

    [Fact]
    public async Task CreateChatCompletion_ParsesResponse_And_SendsBearer()
    {
        var (client, handler) = Build();
        handler.Responder = (_, _) => Task.FromResult(MockHttpHandler.Json(
            "{\"id\":\"chat-1\",\"object\":\"chat.completion\",\"created\":1,\"model\":\"gpt-4o-mini\"," +
            "\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"hi\"},\"finish_reason\":\"stop\"}]," +
            "\"usage\":{\"prompt_tokens\":3,\"completion_tokens\":1,\"total_tokens\":4}}"));

        var resp = await client.CreateChatCompletionAsync(new ChatCompletionRequest
        {
            Model = "gpt-4o-mini",
            Messages = new List<ChatMessage> { ChatMessage.User("hello") },
        });

        Assert.Equal("chat-1", resp.Id);
        Assert.Single(resp.Choices);
        Assert.Equal("hi", resp.Choices[0].Message!.Content);
        Assert.Equal(4, resp.Usage!.TotalTokens);

        var req = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.EndsWith("/chat/completions", req.RequestUri!.AbsolutePath);
        Assert.Equal("Bearer", req.Headers.Authorization!.Scheme);
        Assert.Equal("sk-test", req.Headers.Authorization.Parameter);
    }

    [Fact]
    public async Task CreateChatCompletion_ErrorResponse_ThrowsLiteLlmException()
    {
        var (client, handler) = Build();
        handler.Responder = (_, _) => Task.FromResult(MockHttpHandler.Json(
            "{\"error\":{\"message\":\"bad key\"}}", HttpStatusCode.Unauthorized));

        var ex = await Assert.ThrowsAsync<LiteLlmException>(() => client.CreateChatCompletionAsync(new ChatCompletionRequest
        {
            Model = "gpt-4o-mini",
            Messages = new List<ChatMessage> { ChatMessage.User("hi") },
        }));

        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.Contains("bad key", ex.ResponseBody);
    }

    [Fact]
    public async Task StreamChatCompletion_ParsesSseChunks_AndStopsOnDone()
    {
        var (client, handler) = Build();
        var sse =
            "data: {\"id\":\"c1\",\"object\":\"chat.completion.chunk\",\"created\":1,\"model\":\"m\"," +
              "\"choices\":[{\"index\":0,\"delta\":{\"role\":\"assistant\",\"content\":\"Hel\"}}]}\n\n" +
            ": keep-alive\n\n" +
            "data: {\"id\":\"c1\",\"object\":\"chat.completion.chunk\",\"created\":1,\"model\":\"m\"," +
              "\"choices\":[{\"index\":0,\"delta\":{\"content\":\"lo\"},\"finish_reason\":null}]}\n\n" +
            "data: [DONE]\n\n";
        handler.Responder = (_, _) => Task.FromResult(MockHttpHandler.Sse(sse));

        var chunks = new List<string>();
        await foreach (var c in client.StreamChatCompletionAsync(new ChatCompletionRequest
        {
            Model = "m",
            Messages = new List<ChatMessage> { ChatMessage.User("hi") },
        }))
        {
            var delta = c.Choices.FirstOrDefault()?.Delta?.Content;
            if (!string.IsNullOrEmpty(delta)) chunks.Add(delta);
        }

        Assert.Equal(new[] { "Hel", "lo" }, chunks);

        Assert.Single(handler.Requests);
        using var body = JsonDocument.Parse(handler.RequestBodies[0]!);
        Assert.True(body.RootElement.GetProperty("stream").GetBoolean());
    }

    [Fact]
    public async Task ListModels_ReturnsData()
    {
        var (client, handler) = Build();
        handler.Responder = (_, _) => Task.FromResult(MockHttpHandler.Json(
            "{\"object\":\"list\",\"data\":[{\"id\":\"gpt-4o\",\"object\":\"model\",\"owned_by\":\"openai\"}]}"));

        var models = await client.ListModelsAsync();

        Assert.Single(models.Data);
        Assert.Equal("gpt-4o", models.Data[0].Id);
        Assert.EndsWith("/models", handler.Requests[0].RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task ListMcpTools_AcceptsWrappedAndBareArray()
    {
        // Wrapped form
        var (c1, h1) = Build();
        h1.Responder = (_, _) => Task.FromResult(MockHttpHandler.Json(
            "{\"tools\":[{\"name\":\"search\",\"description\":\"web search\"}]}"));
        var wrapped = await c1.ListMcpToolsAsync();
        Assert.Single(wrapped);
        Assert.Equal("search", wrapped[0].Name);

        // Bare-array form
        var (c2, h2) = Build();
        h2.Responder = (_, _) => Task.FromResult(MockHttpHandler.Json(
            "[{\"name\":\"calc\",\"description\":\"calculator\"}]"));
        var bare = await c2.ListMcpToolsAsync();
        Assert.Single(bare);
        Assert.Equal("calc", bare[0].Name);
    }

    [Fact]
    public async Task CallMcpTool_PostsNameAndArgs_AndParsesContent()
    {
        var (client, handler) = Build();
        handler.Responder = (_, _) => Task.FromResult(MockHttpHandler.Json(
            "{\"content\":[{\"type\":\"text\",\"text\":\"42\"}],\"isError\":false}"));

        var result = await client.CallMcpToolAsync("calc", new Dictionary<string, object?> { ["expr"] = "6*7" });

        Assert.False(result.IsError);
        Assert.Equal("42", result.Content[0].Text);

        var req = Assert.Single(handler.Requests);
        Assert.EndsWith("/mcp/tools/call", req.RequestUri!.AbsolutePath);
        using var body = JsonDocument.Parse(handler.RequestBodies[0]!);
        Assert.Equal("calc", body.RootElement.GetProperty("name").GetString());
        Assert.Equal("6*7", body.RootElement.GetProperty("arguments").GetProperty("expr").GetString());
    }

    [Fact]
    public async Task NullRequest_Throws()
    {
        var (client, _) = Build();
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.CreateChatCompletionAsync(null!));
    }
}
