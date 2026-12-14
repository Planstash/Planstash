using System.Text.Json;
using Microsoft.Data.Sqlite;
using ModelContextProtocol.Protocol;
using Planstash.Core.Exceptions;

namespace Planstash.Cli.Mcp;

/// <summary>Every tool answers with the same JSON as text and as structured content.</summary>
internal static class ToolResults
{
    internal static readonly JsonSerializerOptions Json = new()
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
        catch (Exception e) when (e is SqliteException { SqliteErrorCode: 5 or 6 }
                                  || e.InnerException is SqliteException { SqliteErrorCode: 5 or 6 })
        {
            // A read can hit a lock too; writes already report it this way.
            return Result(new { error = "busy", message = "The catalog is busy. Try again.", retryable = true, current_revision = (long?)null },
                isError: true);
        }
        catch (PlanstashException e) when (e.Similar is not null)
        {
            return Result(new { error = e.Code, message = e.Message, retryable = e.Retryable, similar_plans = e.Similar }, isError: true);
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
