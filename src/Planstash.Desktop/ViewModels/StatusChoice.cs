using CommunityToolkit.Mvvm.ComponentModel;

namespace Planstash.Desktop.ViewModels;

public sealed partial class StatusChoice(string value, string label) : ObservableObject
{
    public string Value { get; } = value;
    public string Label { get; } = label;
    [ObservableProperty] public partial bool IsCurrent { get; set; }
}
