using Planstash.Core.Models;
using Planstash.Desktop.Formatting;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed record RepositoryStatusRow(RepositoryStatus Status, int Overlaps = 0)
{
    public string Name => Status.Repo ?? Strings.NoRepository;

    /// <summary>Set when claims in this repository change the same files.</summary>
    public string? OverlapText => Overlaps > 0 ? Localizer.Format(Strings.RepoOverlaps, Overlaps) : null;

    public int Open => Status.Open;

    public int InProgress => Status.InProgress;

    public int Unknown => Status.Unknown;

    public int Stuck => Status.Stuck;

    public int Blocked => Status.Blocked;

    public string LastActivity => HistoryFormatter.Date(Status.LastActivityAt);

    public IReadOnlyList<string> Holders => Status.Holders.Select(HistoryFormatter.Actor).Distinct().ToList();
}
