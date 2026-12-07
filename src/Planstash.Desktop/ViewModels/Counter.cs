using CommunityToolkit.Mvvm.ComponentModel;

namespace Planstash.Desktop.ViewModels;

/// <summary>A sidebar status filter. An empty value stands for every status.</summary>
public sealed partial class Counter(string value) : ObservableObject
{
    public string Value { get; } = value;
    [ObservableProperty] public partial string Label { get; set; } = "";
    [ObservableProperty] public partial int Count { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}
