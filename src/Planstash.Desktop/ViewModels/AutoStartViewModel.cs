using CommunityToolkit.Mvvm.ComponentModel;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed partial class AutoStartViewModel(IAutoStart autoStart) : ObservableObject
{
    private bool _refreshing;

    [ObservableProperty] public partial bool IsSupported { get; set; }

    [ObservableProperty] public partial bool IsEnabled { get; set; }

    [ObservableProperty] public partial string Message { get; set; } = "";

    public void Refresh()
    {
        _refreshing = true;
        IsSupported = autoStart.IsSupported;
        IsEnabled = autoStart.IsEnabled;
        _refreshing = false;
        Message = IsSupported ? "" : Strings.StartAtLoginUnavailable;
    }

    /// <summary>Points an existing entry at this copy of the app, which may have been moved or updated.</summary>
    public void Repair()
    {
        if (autoStart.IsSupported && autoStart.IsEnabled) Apply(true);
    }

    partial void OnIsEnabledChanged(bool value)
    {
        if (!_refreshing) Apply(value);
    }

    private void Apply(bool enabled)
    {
        try
        {
            autoStart.SetEnabled(enabled);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Refresh();
            Message = e.Message;
        }
    }
}
