using Microsoft.EntityFrameworkCore;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Data.Entities;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class ProfileService(CatalogDatabase database, AgentSession? session = null) : IProfileService
{
    public IReadOnlyList<Profile> List()
    {
        using var db = database.Open();
        return db.Profiles.AsNoTracking().Include(p => p.Repos).OrderBy(p => p.Name).AsEnumerable()
            .Select(p => new Profile(p.Name, p.Access, p.AllRepositories, p.IncludeUnassigned,
                p.Repos.Select(r => r.RepoPath).Order(StringComparer.Ordinal).ToList()))
            .ToList();
    }

    public void Save(Profile profile)
    {
        RequireUser();
        if (!ProfileName.IsValid(profile.Name))
            throw Invalid($"A profile name is up to {ProfileName.MaxLength} letters, digits, '-' or '_'.");
        if (!ProfileAccess.All.Contains(profile.Access))
            throw Invalid($"access must be one of: {string.Join(", ", ProfileAccess.All)}.");

        database.Write(db =>
        {
            var entity = db.Profiles.Include(p => p.Repos).FirstOrDefault(p => p.Name == profile.Name);
            if (entity is null) db.Profiles.Add(entity = new() { Name = profile.Name, Access = profile.Access });
            entity.Access = profile.Access;
            entity.AllRepositories = profile.AllRepositories;
            entity.IncludeUnassigned = profile.IncludeUnassigned;

            var wanted = profile.AllRepositories ? [] : profile.Repositories.Distinct(StringComparer.Ordinal).ToList();
            foreach (var repo in entity.Repos.Where(r => !wanted.Contains(r.RepoPath)).ToList()) entity.Repos.Remove(repo);
            foreach (var path in wanted.Where(path => entity.Repos.All(r => r.RepoPath != path)))
                entity.Repos.Add(new ProfileRepoEntity { RepoPath = path });
            db.SaveChanges();
            db.Touch();
            return true;
        });
    }

    public void Delete(string name)
    {
        RequireUser();
        database.Write(db =>
        {
            var entity = Find(db, name);
            if (db.Meta.Any(m => m.Key == Profiles.DefaultKey && m.Value == entity.Id))
                throw Invalid($"'{entity.Name}' is the default profile. Choose another default first.");
            db.Profiles.Remove(entity);
            db.SaveChanges();
            db.Touch();
            return true;
        });
    }

    public string? DefaultName()
    {
        using var db = database.Open();
        var id = db.Meta.Where(m => m.Key == Profiles.DefaultKey).Select(m => (long?)m.Value).FirstOrDefault();
        return id is null ? null : db.Profiles.Where(p => p.Id == id).Select(p => p.Name).Single();
    }

    public void SetDefault(string? name)
    {
        RequireUser();
        database.Write(db =>
        {
            var id = name is null ? (long?)null : Find(db, name).Id;
            db.Meta.Where(m => m.Key == Profiles.DefaultKey).ExecuteDelete();
            if (id is { } value) db.Meta.Add(new MetaEntity { Key = Profiles.DefaultKey, Value = value });
            db.SaveChanges();
            db.Touch();
            return true;
        });
    }

    public string? Current()
    {
        using var db = database.Open();
        return db.Scope.Profile;
    }

    private void RequireUser()
    {
        if (session is not null) throw new PlanstashException("forbidden", "Only the user changes profiles.");
    }

    private static ProfileEntity Find(PlanstashDbContext db, string name) =>
        db.Profiles.FirstOrDefault(p => p.Name == name)
        ?? throw new PlanstashException("not_found", $"No profile '{name}'.");

    private static PlanstashException Invalid(string message) => new("invalid_input", message);
}
