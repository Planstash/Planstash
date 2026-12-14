using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

/// <summary>Picks the level-2 sections of a plan and makes each checked one a plan of its own.</summary>
public sealed partial class SplitViewModel : ObservableObject
{
    private const int Level = 2;

    private readonly ISplitService _splits;
    private readonly string _plan;

    public SplitViewModel(ISplitService splits, string plan)
    {
        _splits = splits;
        _plan = plan;
        try
        {
            foreach (var section in splits.Sections(plan, Level)) Sections.Add(new(section));
        }
        catch (PlanstashException error)
        {
            Notice = error.Message;
        }
        Notice ??= Sections.Count == 0 ? Strings.SplitNoSections : null;
    }

    public ObservableCollection<SplitSectionRow> Sections { get; } = [];

    public bool HasSections => Sections.Count > 0;

    /// <summary>Why nothing can be picked, when that is so.</summary>
    public string? Notice { get; private set; }

    /// <summary>The group the new plans join; empty means the source's own group, or one named after it.</summary>
    [ObservableProperty] public partial string GroupName { get; set; } = "";

    [ObservableProperty] public partial bool Chain { get; set; }

    /// <summary>Makes a plan of each checked section. Throws when nothing is checked or the catalog refuses.</summary>
    public SplitResult Split()
    {
        var parts = Sections.Where(s => s.IsChecked)
            .Select(s => new SplitPart(s.Section.Title, s.Section.Markdown))
            .ToList();
        if (parts.Count == 0) throw new PlanstashException("invalid_input", Strings.SplitNothingChecked);
        return _splits.Split(_plan, parts, string.IsNullOrWhiteSpace(GroupName) ? null : GroupName, Chain);
    }
}
