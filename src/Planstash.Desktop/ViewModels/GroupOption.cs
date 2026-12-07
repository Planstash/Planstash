namespace Planstash.Desktop.ViewModels;

/// <summary>A sidebar group filter. A null name stands for every plan.</summary>
public sealed record GroupOption(string? Name, string Label, string Progress);
