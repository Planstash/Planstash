namespace Planstash.Core.Models;

/// <summary>An existing plan whose text resembles a new one. <see cref="Score"/> runs from 0 to 1.</summary>
public sealed record SimilarPlan(string Id, string Title, string Status, double Score);
