using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;

namespace Planstash.Desktop.ViewModels;

/// <summary>What a folder holds, before it is tracked or when its rules are changed.</summary>
public sealed partial class PreviewViewModel(IScanService scans, IScanRuleService rules, string root) : ObservableObject
{
    public string Root => root;

    public ObservableCollection<RepositoryPreviewRow> Repositories { get; } = [];

    [ObservableProperty] public partial bool IsLoading { get; set; } = true;

    [ObservableProperty] public partial string Message { get; set; } = "";

    [ObservableProperty] public partial bool CanSave { get; set; }

    public async Task LoadAsync()
    {
        try
        {
            var found = await Task.Run(() => scans.Preview(root));
            foreach (var repository in found) Repositories.Add(new(repository));
            CanSave = Repositories.Count > 0;
        }
        catch (Exception e) when (e is PlanstashException or IOException or UnauthorizedAccessException)
        {
            Message = e.Message;
        }
        IsLoading = false;
    }

    public bool Save()
    {
        try
        {
            foreach (var repository in Repositories) rules.Save(repository.Path, repository.ToRules());
            return true;
        }
        catch (Exception e) when (MainViewModel.IsCatalogError(e))
        {
            Message = e.Message;
            return false;
        }
    }
}
