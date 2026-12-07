using System.Text.Json;
using ModelContextProtocol.Protocol;
using Planstash.Core.Exceptions;

namespace Planstash.Cli.Mcp;

/// <summary>Every tool answers with the same JSON as text and as structured content.</summary>
internal static class ToolResults
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static CallToolResult Run<T>(Func<T> action)
    {
        try
        {
            return Result(action(), isError: false);
        }
        catch (PlanstashException e)
        {
            return Result(new { error = e.Code, message = e.Message, retryable = e.Retryable, current_revision = e.CurrentRevision }, isError: true);
        }
    }

    private static CallToolResult Result<T>(T value, bool isError)
    {
        var element = JsonSerializer.SerializeToElement(value, Json);
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = element.GetRawText() }],
            StructuredContent = element,
            IsError = isError,
        };
    }
}
