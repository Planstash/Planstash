using CommunityToolkit.Mvvm.ComponentModel;
using Planstash.Core.Models;

namespace Planstash.Desktop.ViewModels;

/// <summary>One level-2 section of a plan that can become a plan of its own.</summary>
public sealed partial class SplitSectionRow(MarkdownSection section) : ObservableObject
{
    public MarkdownSection Section { get; } = section;

    public string Title => Section.Title;

    /// <summary>The first line of text under the heading, so that the section can be told apart.</summary>
    public string Preview
    {
        get
        {
            var lines = Section.Markdown.Split('\n').Skip(1).Select(l => l.Trim());
            var first = lines.FirstOrDefault(l => l.Length > 0) ?? "";
            return first.Length > 120 ? first[..120] + "…" : first;
        }
    }

    [ObservableProperty] public partial bool IsChecked { get; set; } = true;
}
