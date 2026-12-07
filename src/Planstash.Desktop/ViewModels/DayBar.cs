namespace Planstash.Desktop.ViewModels;

/// <summary>One day of the chart; heights are in device-independent pixels.</summary>
public sealed record DayBar(string Day, string Tooltip, double OpenedHeight, double ClosedHeight);
