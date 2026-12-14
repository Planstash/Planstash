namespace Planstash.Desktop.ViewModels;

public sealed record RepoChoice(string Path, string Label)
{
    public bool IsChecked { get; set; }
}
