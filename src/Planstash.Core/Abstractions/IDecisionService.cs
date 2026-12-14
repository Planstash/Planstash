using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Decision notes across plans, newest first, limited to the plans the caller may see.</summary>
public interface IDecisionService
{
    /// <summary>
    /// Decisions of the plans in one repository, or of all visible plans. <paramref name="query"/> searches the
    /// decision text, the plan title, its id and repository. The cursor is the note id that
    /// <see cref="DecisionPage.NextCursor"/> returned.
    /// </summary>
    DecisionPage ListDecisions(
        long? repoId = null,
        string? query = null,
        DecisionFilter filter = DecisionFilter.Active,
        int limit = 25,
        string? cursor = null);

    /// <summary>Marks a decision as superseded, or makes it current again. It stays in the catalog either way.</summary>
    void SetSuperseded(long noteId, bool superseded);
}
