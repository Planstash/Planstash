namespace Planstash.Core.Exceptions;

public sealed class PlanstashException(string code, string message, bool retryable = false, long? currentRevision = null)
    : Exception(message)
{
    public string Code { get; } = code;
    public bool Retryable { get; } = retryable;
    public long? CurrentRevision { get; } = currentRevision;
}
