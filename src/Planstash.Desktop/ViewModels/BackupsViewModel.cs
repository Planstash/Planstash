using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed partial class BackupsViewModel(IBackupService backups) : ObservableObject
{
    public ObservableCollection<BackupRow> Rows { get; } = [];

    [ObservableProperty] public partial string Message { get; set; } = "";

    public string Folder => backups.Folder;

    public void Refresh()
    {
        Rows.Clear();
        foreach (var backup in backups.List()) Rows.Add(new(backup));
    }

    [RelayCommand]
    private void Create() => Run(() => backups.Create(), () => Strings.BackupCreated);

    public void Restore(BackupRow row) => Run(() => backups.Restore(row.Backup.Name), () => Strings.BackupRestored);

    private void Run(Action action, Func<string> done)
    {
        try
        {
            action();
            Message = done();
        }
        catch (Exception e) when (e is PlanstashException or IOException or UnauthorizedAccessException)
        {
            Message = e.Message;
        }
        Refresh();
    }
}
