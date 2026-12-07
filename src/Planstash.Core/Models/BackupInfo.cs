namespace Planstash.Core.Models;

public sealed record BackupInfo(string Name, string Path, DateTime CreatedAtUtc, string Reason, long Size);
