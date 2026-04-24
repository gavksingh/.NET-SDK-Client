using System.Net;

namespace GavK.LiteLLM.Client;

/// <summary>Thrown when the LiteLLM gateway returns a non-success status.</summary>
public sealed class LiteLlmException : Exception
{
    public HttpStatusCode StatusCode { get; }
    public string? ResponseBody { get; }

    public LiteLlmException(HttpStatusCode statusCode, string? responseBody, string message)
        : base(message)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }
}
