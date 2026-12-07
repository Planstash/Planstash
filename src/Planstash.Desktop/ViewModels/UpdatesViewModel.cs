using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Planstash.Core.Abstractions;
using Planstash.Core.Configuration;
using Planstash.Core.Models;
using Planstash.Core.Updates;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

/// <summary>The update banner and its preferences.</summary>
public sealed partial class UpdatesViewModel : ObservableObject
{
    private readonly IUpdateChecker _checker;
    private readonly ISettingsStore _settings;
    private bool _loading;

    public UpdatesViewModel(IUpdateChecker checker, ISettingsStore settings)
    {
        _checker = checker;
        _settings = settings;
        Refresh();
    }

    public ObservableCollection<FilterOption> Intervals { get; } = [];

    [ObservableProperty] public partial FilterOption? Interval { get; set; }
    [ObservableProperty] public partial bool IncludePrereleases { get; set; }
    [ObservableProperty] public partial UpdateInfo? Available { get; set; }
    [ObservableProperty] public partial string? Banner { get; set; }
    [ObservableProperty] public partial string Result { get; set; } = "";

    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Bound from XAML through the instance.")]
    public string Version => PlanstashVersion.Current;

    /// <summary>Rebuilds the texts, also after a language change.</summary>
    public void Refresh()
    {
        _loading = true;
        Intervals.Clear();
        foreach (var value in UpdateInterval.All)
            Intervals.Add(new(value, value switch
            {
                UpdateInterval.Off => Strings.UpdateOff,
                UpdateInterval.Startup => Strings.UpdateStartup,
                UpdateInterval.Weekly => Strings.UpdateWeekly,
                _ => Strings.UpdateDaily,
            }));
        Interval = Intervals.FirstOrDefault(i => i.Value == _settings.UpdateInterval) ?? Intervals[2];
        IncludePrereleases = _settings.IncludePrereleases;
        Banner = Available is null ? null : Localizer.Format(Strings.UpdateAvailable, Available.Version);
        Result = "";
        _loading = false;
    }

    partial void OnIntervalChanged(FilterOption? value)
    {
        if (!_loading && value?.Value is { } interval) _settings.UpdateInterval = interval;
    }

    partial void OnIncludePrereleasesChanged(bool value)
    {
        if (!_loading) _settings.IncludePrereleases = value;
    }

    /// <summary>The automatic check: only when the preference says it is time. Silent when nothing is found.</summary>
    public async Task CheckIfDueAsync(bool atStartup)
    {
        if (UpdateSchedule.DisabledByEnvironment
            || !UpdateSchedule.IsDue(_settings.UpdateInterval, _settings.LastUpdateCheckUtc, DateTime.UtcNow, atStartup))
            return;
        await LookAsync(showSkipped: false);
    }

    [RelayCommand]
    private async Task CheckNowAsync()
    {
        Result = Strings.UpdateChecking;
        await LookAsync(showSkipped: true);
        // A private repository, no network and "no newer release" look the same from here.
        Result = Available is null ? Strings.UpdateNone : Banner!;
    }

    [RelayCommand]
    private void Skip()
    {
        _settings.SkippedVersion = Available?.Version;
        Show(null);
    }

    private async Task LookAsync(bool showSkipped)
    {
        _settings.LastUpdateCheckUtc = DateTime.UtcNow;
        var found = await _checker.CheckAsync(_settings.IncludePrereleases);
        Show(found is not null && (showSkipped || found.Version != _settings.SkippedVersion) ? found : null);
    }

    private void Show(UpdateInfo? update)
    {
        Available = update;
        Banner = update is null ? null : Localizer.Format(Strings.UpdateAvailable, update.Version);
    }
}
