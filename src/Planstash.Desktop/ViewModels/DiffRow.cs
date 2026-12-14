using Planstash.Core.Models;

namespace Planstash.Desktop.ViewModels;

public sealed record DiffRow(DiffKind Kind, string Text)
{
    public string Marker => Kind switch { DiffKind.Added => "+", DiffKind.Removed => "−", _ => "" };

    public bool IsAdded => Kind == DiffKind.Added;

    public bool IsRemoved => Kind == DiffKind.Removed;
}
