namespace Planstash.Core.Models;

/// <summary>The only place the claim token is returned.</summary>
public sealed record ClaimResult(string ClaimToken, PlanSummary Plan, PlanNote? LastHandoff);
