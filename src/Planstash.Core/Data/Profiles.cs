using Microsoft.EntityFrameworkCore;
using Planstash.Core.Data.Entities;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

internal static class Profiles
{
    public const string DefaultKey = "default_profile";

    public static ProfileEntity? Effective(PlanstashDbContext db, AgentSession session)
    {
        var profiles = db.Profiles.AsNoTracking().Include(p => p.Repos);
        if (session.ProfileName is { } name)
            return profiles.FirstOrDefault(p => p.Name == name)
                ?? throw new PlanstashException("forbidden", $"There is no profile '{name}'. Tell the user.");

        var id = db.Meta.Where(m => m.Key == DefaultKey).Select(m => (long?)m.Value).FirstOrDefault();
        return id is null ? null : profiles.Single(p => p.Id == id);
    }

    public static AccessScope Scope(PlanstashDbContext db, AgentSession session)
    {
        if (Effective(db, session) is not { } profile) return AccessScope.Everything;
        if (profile.AllRepositories) return new(profile.Name, profile.Access, null, true);
        var paths = profile.Repos.Select(r => r.RepoPath).ToList();
        var ids = db.Repos.Where(r => paths.Contains(r.Path)).Select(r => r.Id).ToList();
        return new(profile.Name, profile.Access, ids, profile.IncludeUnassigned);
    }
}
