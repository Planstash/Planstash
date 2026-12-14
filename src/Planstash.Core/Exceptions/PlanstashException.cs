using Planstash.Core.Models;

namespace Planstash.Core.Exceptions;

public sealed class PlanstashException(
    string code, string message, bool retryable = false, long? currentRevision = null, IReadOnlyList<SimilarPlan>? similar = null)
    : Exception(message)
{
    public string Code { get; } = code;
    public bool Retryable { get; } = retryable;
    public long? CurrentRevision { get; } = currentRevision;

    /// <summary>Open plans that a refused save resembles. Set only for duplicate_suspected.</summary>
    public IReadOnlyList<SimilarPlan>? Similar { get; } = similar;
}
