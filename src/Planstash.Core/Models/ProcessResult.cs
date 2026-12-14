namespace Planstash.Core.Models;

/// <summary>What a finished process left: its exit code (null when it did not finish), its output and how long it ran.</summary>
public sealed record ProcessResult(int? ExitCode, bool TimedOut, string Output, TimeSpan Duration);
