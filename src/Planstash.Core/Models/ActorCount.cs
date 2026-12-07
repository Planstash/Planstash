namespace Planstash.Core.Models;

/// <summary>What one self-reported client did in the period.</summary>
public sealed record ActorCount(string Actor, int Actions, int Closed);
