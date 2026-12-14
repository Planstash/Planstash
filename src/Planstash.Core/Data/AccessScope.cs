using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

internal sealed record AccessScope(string? Profile, string Access, IReadOnlyList<long>? RepoIds, bool IncludeUnassigned)
{
    public static readonly AccessScope Everything = new(null, ProfileAccess.Manage, null, true);

    public bool Restricted => RepoIds is not null;

    public bool Allows(long? repoId) =>
        RepoIds is null || (repoId is { } id ? RepoIds.Contains(id) : IncludeUnassigned);

    public void Require(string needed)
    {
        if (Rank(Access) >= Rank(needed)) return;
        throw new PlanstashException("forbidden",
            $"The profile '{Profile}' of this connection has {Access} access; this needs {needed}. Tell the user.");
    }

    private static int Rank(string access) => access switch
    {
        ProfileAccess.Manage => 2,
        ProfileAccess.Work => 1,
        _ => 0,
    };
}
