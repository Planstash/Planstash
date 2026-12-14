namespace Planstash.Core.Models;

/// <summary>One run of a plan's verify command: whether it passed, and the end of what it printed.</summary>
public sealed record VerifyRun(
    string At, string Command, bool Passed, int? ExitCode, long DurationMs, string OutputTail, string Actor);
