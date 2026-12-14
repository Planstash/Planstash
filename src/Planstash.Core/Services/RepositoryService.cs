using Microsoft.EntityFrameworkCore;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Exceptions;
using Planstash.Core.Files;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class RepositoryService(CatalogDatabase database) : IRepositoryService
{
    public IReadOnlyList<RepositoryInfo> ListRepositories(string? query = null)
    {
        using var db = database.Open();
        CatalogRules.RequireInitialized(db);
        return PlanQueries.ActiveRepos(db)
            .Where(r => !db.RepoRules.Any(x => x.RepoPath == r.Path && x.Kind == RuleRows.Skip))
            .OrderBy(r => r.Name).ThenBy(r => r.Path)
            .Select(r => new RepositoryInfo(r.Id, r.Name, r.RelPath, r.Path))
            .AsEnumerable()
            .Where(r => CatalogRules.Matches(query, r.Name, r.RelativePath))
            .ToList();
    }

    public RepositoryInfo FindRepository(string path)
    {
        if (!Path.IsPathFullyQualified(path))
            throw new PlanstashException("invalid_input", "path must be an absolute folder path.");
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var repositories = ListRepositories();

        RepositoryInfo? Containing(string folder) => repositories
            .Where(r => WorkingDirectory.IsInside(folder, r.Path))
            .MaxBy(r => r.Path.Length);

        // A worktree is a copy of its main checkout even when it sits inside another tracked folder.
        var main = WorkingDirectory.MainCheckout(full);
        return (main is null ? null : Containing(main)) ?? Containing(full)
            ?? throw new PlanstashException("not_found",
                $"No tracked repository contains {full}. Call list_repositories, or ask the user to add the folder.");
    }

    public IReadOnlyList<string> Roots()
    {
        using var db = database.Open();
        return db.Roots.Where(r => r.RemovedAt == null).OrderBy(r => r.Path).Select(r => r.Path).ToList();
    }

    public void RemoveRoot(string path) => database.Write(db =>
    {
        var root = db.Roots.FirstOrDefault(r => r.Path == path && r.RemovedAt == null);
        if (root is null) return false;
        // A running scan would write its results back under the removed folder.
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (db.ScanLeases.Any(l => l.RootId == root.Id && l.ExpiresAt >= now))
            throw new PlanstashException("busy", "This folder is being scanned. Try again.", retryable: true);

        // Claims end; plans, notes and history stay and return if the folder is added again.
        var plans = db.Plans.Where(p => p.Source == PlanSource.File && p.Repo!.RootId == root.Id).Select(p => p.Id);
        db.Claims.Where(k => plans.Contains(k.PlanId)).ExecuteDelete();
        db.ScanLeases.Where(l => l.RootId == root.Id).ExecuteDelete();
        root.RemovedAt = ContextExtensions.Now();
        db.Touch();
        return true;
    });

    public string? LastScanAt()
    {
        using var db = database.Open();
        return db.Roots.Where(r => r.RemovedAt == null).Min(r => r.LastSuccessAt);
    }

    public IReadOnlyList<string> ScanErrors()
    {
        using var db = database.Open();
        if (db.Scope.Restricted) return [];
        return db.Roots.Where(r => r.RemovedAt == null && r.LastError != null)
            .Select(r => r.Path + ": " + r.LastError)
            .ToList();
    }

    public long ChangeSequence()
    {
        using var db = database.Open();
        return db.Meta.Where(m => m.Key == PlanstashDbContext.ChangeSequence).Select(m => m.Value).Single();
    }
}
