# GavK.LiteLLM.Client

[![NuGet](https://img.shields.io/nuget/v/GavK.LiteLLM.Client.svg?label=NuGet)](https://www.nuget.org/packages/GavK.LiteLLM.Client)
[![NuGet Downloads](https://img.shields.io/nuget/dt/GavK.LiteLLM.Client.svg?label=downloads)](https://www.nuget.org/packages/GavK.LiteLLM.Client)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![.NET](https://img.shields.io/badge/.NET-8.0%20%7C%20Standard%202.1-512BD4)](#)

A tiny, typed **.NET client SDK** for [LiteLLM](https://github.com/BerriAI/litellm)'s proxy and **MCP gateway**. Gives C# developers:

- 🎯 **Typed access to 100+ LLMs** (OpenAI, Anthropic, Gemini, Bedrock, Azure, Mistral, Cohere, Groq, local Ollama, …) through LiteLLM's unified `/chat/completions` endpoint.
- 🌊 **Streaming** via `IAsyncEnumerable<ChatCompletionResponse>` — natural `await foreach` in your app.
- 🔧 **MCP tools** exposed by the LiteLLM MCP gateway — list them, call them, feed their results back into a completion.
- 🔌 Bring your own `HttpClient` (DI-friendly) or let the SDK create one.
- 📦 Targets **.NET 8** and **.NET Standard 2.1**.

## 🔗 Live Links

| Resource | URL |
|---|---|
| 📦 **NuGet package** | <https://www.nuget.org/packages/GavK.LiteLLM.Client> |
| 📌 **Latest version (0.1.0)** | <https://www.nuget.org/packages/GavK.LiteLLM.Client/0.1.0> |
| 🐙 **GitHub repository** | <https://github.com/gavksingh/.NET-SDK-Client> |
| 🐛 **Issues / bug reports** | <https://github.com/gavksingh/.NET-SDK-Client/issues> |
| 📝 **Releases & changelog** | <https://github.com/gavksingh/.NET-SDK-Client/releases> |
| ⬇️ **Download `.nupkg` directly** | <https://www.nuget.org/api/v2/package/GavK.LiteLLM.Client/0.1.0> |
| 🧭 **NuGet v3 flat-container (JSON)** | <https://api.nuget.org/v3-flatcontainer/gavk.litellm.client/index.json> |
| 🔌 **LiteLLM (upstream project)** | <https://github.com/BerriAI/litellm> |

---

## Install

```bash
dotnet add package GavK.LiteLLM.Client
```

Or via the Visual Studio Package Manager console:

```powershell
Install-Package GavK.LiteLLM.Client
```

Or add directly to your `.csproj`:

```xml
<PackageReference Include="GavK.LiteLLM.Client" Version="0.1.0" />
```

## Quickstart

```csharp
using GavK.LiteLLM.Client;
using GavK.LiteLLM.Client.Models;

using var client = new LiteLlmClient(new LiteLlmClientOptions
{
    BaseUrl = new Uri("http://localhost:4000"),   // your LiteLLM proxy
    ApiKey  = Environment.GetEnvironmentVariable("LITELLM_API_KEY"),
});

var resp = await client.CreateChatCompletionAsync(new ChatCompletionRequest
{
    Model    = "gpt-4o-mini",     // or "claude-3-5-sonnet", "gemini-1.5-pro", "ollama/llama3", …
    Messages = new List<ChatMessage>
    {
        ChatMessage.System("You are concise."),
        ChatMessage.User("Name three planets."),
    },
    Temperature = 0.2,
});

Console.WriteLine(resp.Choices[0].Message!.Content);
```

## Streaming

```csharp
await foreach (var chunk in client.StreamChatCompletionAsync(new ChatCompletionRequest
{
    Model    = "claude-3-5-sonnet",
    Messages = new List<ChatMessage> { ChatMessage.User("Write a haiku about C#.") },
}))
{
    Console.Write(chunk.Choices.FirstOrDefault()?.Delta?.Content);
}
```

## List models

```csharp
var models = await client.ListModelsAsync();
foreach (var m in models.Data) Console.WriteLine(m.Id);
```

## MCP tools

The LiteLLM MCP gateway exposes tools from any registered MCP server as plain HTTP endpoints.

```csharp
// Discover tools
var tools = await client.ListMcpToolsAsync();
foreach (var t in tools) Console.WriteLine($"{t.Name}: {t.Description}");

// Invoke a tool directly
var result = await client.CallMcpToolAsync(
    name: "web_search",
    arguments: new Dictionary<string, object?> { ["query"] = "latest .NET release" });

foreach (var c in result.Content) Console.WriteLine(c.Text);
```

### Using MCP tools inside a chat completion

```csharp
var tools = await client.ListMcpToolsAsync();

var resp = await client.CreateChatCompletionAsync(new ChatCompletionRequest
{
    Model    = "gpt-4o-mini",
    Messages = new List<ChatMessage> { ChatMessage.User("What's the weather in SF?") },
    Tools    = tools.Select(t => new ToolDefinition
    {
        Function = new FunctionDefinition
        {
            Name        = t.Name,
            Description = t.Description,
            Parameters  = t.InputSchema,
        },
    }).ToList(),
});
```

## Dependency injection

```csharp
services.AddHttpClient<LiteLlmClient>(http =>
{
    http.BaseAddress = new Uri("http://localhost:4000/");
    http.DefaultRequestHeaders.Authorization =
        new AuthenticationHeaderValue("Bearer", builder.Configuration["LiteLLM:Key"]);
});
```

## Error handling

Non-2xx responses throw `LiteLlmException` with `StatusCode` and `ResponseBody` so you can inspect the gateway's error payload.

## Development

```bash
dotnet restore
dotnet build
dotnet test
```

## License

MIT © gavksingh
