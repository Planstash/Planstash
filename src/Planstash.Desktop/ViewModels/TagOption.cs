namespace Planstash.Desktop.ViewModels;

/// <summary>A sidebar tag filter. A null name stands for every plan.</summary>
public sealed record TagOption(string? Name, string Label, int? Count);
