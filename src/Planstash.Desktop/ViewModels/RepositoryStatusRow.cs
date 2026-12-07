using Planstash.Core.Models;
using Planstash.Desktop.Formatting;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed record RepositoryStatusRow(RepositoryStatus Status)
{
    public string Name => Status.Repo ?? Strings.NoRepository;

    public int Open => Status.Open;

    public int InProgress => Status.InProgress;

    public int Unknown => Status.Unknown;

    public int Stuck => Status.Stuck;

    public int Blocked => Status.Blocked;

    public string LastActivity => HistoryFormatter.Date(Status.LastActivityAt);

    public IReadOnlyList<string> Holders => Status.Holders.Select(HistoryFormatter.Actor).Distinct().ToList();
}
