using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Planstash.Core.Models;
using Planstash.Core.Scanning;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

/// <summary>
/// One repository in the preview. Ticks are saved as single-file rules only where they differ from what
/// the default locations and the typed patterns already do.
/// </summary>
public sealed partial class RepositoryPreviewRow : ObservableObject
{
    private readonly RepositoryPreview _preview;

    public RepositoryPreviewRow(RepositoryPreview preview)
    {
        _preview = preview;
        Files = new(preview.Files.Select(f => new FilePreviewRow(f)));
        var paths = preview.Files.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Saved single files are shown as ticks; only real patterns go into the text boxes.
        IncludeText = string.Join('\n', preview.Rules.Include.Where(p => !paths.Contains(p)));
        ExcludeText = string.Join('\n', preview.Rules.Exclude.Where(p => !paths.Contains(p)));
        IsIncluded = !preview.Rules.Skip && (!preview.IsLinked || preview.Rules.TrackLinked);
        foreach (var row in Files)
        {
            if (preview.Rules.Include.Contains(row.Path, StringComparer.OrdinalIgnoreCase)) row.Choice = true;
            if (preview.Rules.Exclude.Contains(row.Path, StringComparer.OrdinalIgnoreCase)) row.Choice = false;
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(FilePreviewRow.IsSelected)) OnPropertyChanged(nameof(Summary));
            };
        }
        ApplyPatterns();
    }

    public string Path => _preview.Path;

    public string Name => _preview.RelativePath == "." ? _preview.Name : _preview.RelativePath;

    public string? Kind => _preview.IsLinked ? Strings.LinkedCheckout : null;

    public string Summary => Localizer.Format(Strings.SelectedFiles, Files.Count(f => f.IsSelected), Files.Count);

    public ObservableCollection<FilePreviewRow> Files { get; }

    [ObservableProperty] public partial bool IsIncluded { get; set; }

    [ObservableProperty] public partial string IncludeText { get; set; } = "";

    [ObservableProperty] public partial string ExcludeText { get; set; } = "";

    partial void OnIncludeTextChanged(string value) => ApplyPatterns();

    partial void OnExcludeTextChanged(string value) => ApplyPatterns();

    public RepoRules ToRules()
    {
        var include = Patterns(IncludeText);
        var exclude = Patterns(ExcludeText);
        var byDefault = new RepoRules(include, exclude);
        var added = Files.Where(f => f.IsSelected && !PathPattern.IsTracked(f.Path, byDefault, _preview.Name)).Select(f => f.Path);
        var removed = Files.Where(f => !f.IsSelected && PathPattern.IsTracked(f.Path, byDefault, _preview.Name)).Select(f => f.Path);
        return new([.. include, .. added], [.. exclude, .. removed],
            Skip: !IsIncluded, TrackLinked: _preview.IsLinked && IsIncluded);
    }

    // Ticks follow the patterns as they are typed, except where the user ticked or cleared a file.
    private void ApplyPatterns()
    {
        if (Files is null) return;
        var rules = new RepoRules(Patterns(IncludeText), Patterns(ExcludeText));
        foreach (var row in Files)
        {
            row.CanSelect = !PathPattern.MatchesAny(rules.Exclude, row.Path);
            row.Follow(row.CanSelect && (row.Choice ?? PathPattern.IsTracked(row.Path, rules, _preview.Name)));
        }
    }

    private static List<string> Patterns(string text) =>
        text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
}
