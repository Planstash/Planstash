namespace Planstash.Core.Models;

public enum DiffKind
{
    Same,
    Added,
    Removed,

    /// <summary>Unchanged lines left out.</summary>
    Gap,
}
