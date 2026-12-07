using Planstash.Core.Models;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed record BackupRow(BackupInfo Backup)
{
    public string Date => Backup.CreatedAtUtc.ToLocalTime().ToString("d MMM yyyy HH:mm", Strings.Culture);

    public string Detail => $"{Reason} · {Backup.Size / 1024} KiB";

    private string Reason => Backup.Reason switch
    {
        BackupReason.Daily => Strings.BackupDaily,
        BackupReason.PreMigrate => Strings.BackupPreMigrate,
        BackupReason.PreRestore => Strings.BackupPreRestore,
        _ => Strings.BackupManual,
    };
}
