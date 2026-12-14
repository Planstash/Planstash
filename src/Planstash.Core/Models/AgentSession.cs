namespace Planstash.Core.Models;

/// <summary>Registered only where the caller is an agent; its profile limits what the catalog shows and changes.</summary>
public sealed record AgentSession(string? ProfileName);
