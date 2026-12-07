namespace Planstash.Core.Models;

/// <summary>One finding. Suggestion says what to do when it is not OK.</summary>
public sealed record DoctorCheck(string Name, CheckLevel Level, string Detail, string? Suggestion = null);
