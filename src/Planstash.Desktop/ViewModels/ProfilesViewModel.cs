using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed partial class ProfilesViewModel(IProfileService profiles, IRepositoryService repositories) : ObservableObject
{
    private IReadOnlyList<Profile> _saved = [];
    private bool _loading;

    /// <summary>The saved profiles; the first entry starts a new one.</summary>
    public ObservableCollection<ProfileOption> Editable { get; } = [];

    public ObservableCollection<ProfileOption> Defaults { get; } = [];

    public ObservableCollection<ProfileOption> Levels { get; } = [];

    public ObservableCollection<RepoChoice> Repositories { get; } = [];

    [ObservableProperty] public partial ProfileOption? Selected { get; set; }

    [ObservableProperty] public partial ProfileOption? Default { get; set; }

    [ObservableProperty] public partial ProfileOption? Level { get; set; }

    [ObservableProperty] public partial string Name { get; set; } = "";

    [ObservableProperty] public partial bool AllRepositories { get; set; }

    [ObservableProperty] public partial bool IncludeUnassigned { get; set; }

    [ObservableProperty] public partial bool IsNew { get; set; }

    [ObservableProperty] public partial string Message { get; set; } = "";

    public void Refresh() => Load(Selected?.Value ?? "");

    public void Save()
    {
        // "New profile" must not overwrite one that is already there.
        var existing = Editable.FirstOrDefault(o => string.Equals(o.Value, Name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (IsNew && existing is not null)
        {
            Selected = existing;
            return;
        }
        Change(Name.Trim(), () => profiles.Save(new(
            Name.Trim(), Level?.Value ?? ProfileAccess.Read, AllRepositories, IncludeUnassigned,
            Repositories.Where(r => r.IsChecked).Select(r => r.Path).ToList())));
    }

    public void Delete() => Change("", () => profiles.Delete(Name));

    partial void OnSelectedChanged(ProfileOption? value)
    {
        if (!_loading && value is not null) Edit(value.Value);
    }

    partial void OnDefaultChanged(ProfileOption? value)
    {
        if (_loading || value is null) return;
        try
        {
            profiles.SetDefault(value.Value.Length == 0 ? null : value.Value);
            Message = "";
        }
        catch (PlanstashException e)
        {
            Message = e.Message;
        }
    }

    private void Change(string select, Action action)
    {
        try
        {
            action();
            Message = "";
            Load(select);
        }
        catch (PlanstashException e)
        {
            Message = e.Message;
        }
    }

    private void Load(string select)
    {
        _saved = profiles.List();
        var fallback = profiles.DefaultName() ?? "";
        var names = _saved.Select(p => new ProfileOption(p.Name, p.Name)).ToList();

        _loading = true;
        Fill(Editable, [new("", Strings.NewProfile), .. names]);
        Fill(Defaults, [new("", Strings.NoProfile), .. names]);
        Fill(Levels,
        [
            new(ProfileAccess.Read, Strings.AccessRead),
            new(ProfileAccess.Work, Strings.AccessWork),
            new(ProfileAccess.Manage, Strings.AccessManage),
        ]);
        Default = Defaults.FirstOrDefault(o => string.Equals(o.Value, fallback, StringComparison.OrdinalIgnoreCase));
        Selected = Editable.FirstOrDefault(o => string.Equals(o.Value, select, StringComparison.OrdinalIgnoreCase))
            ?? Editable[0];
        _loading = false;
        Edit(Selected.Value);
    }

    private void Edit(string name)
    {
        var profile = _saved.FirstOrDefault(p => p.Name == name);
        IsNew = profile is null;
        Name = profile?.Name ?? "";
        Level = Levels.FirstOrDefault(o => o.Value == (profile?.Access ?? ProfileAccess.Read));
        AllRepositories = profile?.AllRepositories ?? false;
        IncludeUnassigned = profile?.IncludeUnassigned ?? false;

        Repositories.Clear();
        foreach (var repository in Tracked())
            Repositories.Add(new(repository.Path, repository.Path)
            {
                IsChecked = profile?.Repositories.Contains(repository.Path) ?? false,
            });
    }

    private IReadOnlyList<RepositoryInfo> Tracked()
    {
        try
        {
            return repositories.ListRepositories();
        }
        catch (PlanstashException)
        {
            return [];
        }
    }

    private static void Fill(ObservableCollection<ProfileOption> target, IReadOnlyList<ProfileOption> options)
    {
        target.Clear();
        foreach (var option in options) target.Add(option);
    }
}
