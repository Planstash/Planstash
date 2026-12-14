namespace Planstash.Desktop.ViewModels;

/// <summary>What the graph covers. Both null stands for every plan.</summary>
public sealed record GraphScope(string Label, string? Group, long? RepoId);
