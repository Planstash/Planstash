using CommunityToolkit.Mvvm.ComponentModel;
using Planstash.Core.Models;
using Planstash.Desktop.Localization;

namespace Planstash.Desktop.ViewModels;

public sealed partial class FilePreviewRow(FilePreview file) : ObservableObject
{
    public FilePreview File { get; } = file;

    public string Path => File.Path;

    public string Detail => File.Status is null ? File.Title : $"{File.Title} · {Localizer.Status(File.Status)}";

    private bool _following;

    [ObservableProperty] public partial bool IsSelected { get; set; }

    /// <summary>The user's own tick, which outlives pattern edits. Null follows the rules.</summary>
    public bool? Choice { get; set; }

    /// <summary>Sets the tick the rules imply, without counting it as the user's choice.</summary>
    public void Follow(bool tracked)
    {
        _following = true;
        IsSelected = tracked;
        _following = false;
    }

    partial void OnIsSelectedChanged(bool value)
    {
        if (!_following) Choice = value;
    }

    /// <summary>False when an exclude pattern leaves the file out, which a tick cannot override.</summary>
    [ObservableProperty] public partial bool CanSelect { get; set; } = true;
}
