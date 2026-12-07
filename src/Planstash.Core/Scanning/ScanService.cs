using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Data.Entities;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Scanning;

/// <summary>One scan per root at a time, across processes, guarded by a lease row.</summary>
internal sealed class ScanService(CatalogDatabase database) : IScanService
{
    private readonly ScanResultWriter _writer = new(database);

    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(60);

    public ScanReport Scan(string root, CancellationToken cancellation) => Scan(root, add: true, cancellation);

    public ScanReport Rescan(string root, CancellationToken cancellation) => Scan(root, add: false, cancellation);

    private ScanReport Scan(string root, bool add, CancellationToken cancellation)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var owner = Guid.NewGuid().ToString("N");
        // Taking the lease is one transaction, so two processes cannot both get it.
        var (rootId, leased) = database.Write(db =>
        {
            var entity = db.Roots.FirstOrDefault(r => r.Path == root);
            if (!add && (entity is null || entity.RemovedAt is not null)) return (0L, (bool?)null);
            if (entity is null)
            {
                if (!Directory.Exists(root)) throw new PlanstashException("invalid_input", $"Folder not found: {root}");
                db.Roots.Add(entity = new RootEntity { Path = root });
                db.SaveChanges();
            }
            else if (entity.RemovedAt is not null)
            {
                // Adding a removed folder again brings its plans back.
                entity.RemovedAt = null;
                db.SaveChanges();
                db.Touch();
            }

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var lease = db.ScanLeases.FirstOrDefault(l => l.RootId == entity.Id);
            if (lease is not null && lease.ExpiresAt >= now) return (entity.Id, false);
            if (lease is null) db.ScanLeases.Add(lease = new ScanLeaseEntity { RootId = entity.Id, Owner = owner });
            (lease.Owner, lease.ExpiresAt) = (owner, now + (long)Lease.TotalSeconds);
            return (entity.Id, true);
        });
        if (leased is null) return new(root, true, 0, 0, 0, 0, 0, 0, []);
        if (leased is false) return Incomplete(root, "Another Planstash process is scanning this folder.");

        using var heartbeat = new Timer(_ => Renew(rootId, owner), null, Lease / 3, Lease / 3);
        try
        {
            return ScanLeased(root, rootId, cancellation);
        }
        catch (OperationCanceledException)
        {
            return Incomplete(root, "The scan did not finish in time.");
        }
        catch (Exception e) when (CatalogDatabase.IsBusy(e) || e is PlanstashException { Code: "busy" })
        {
            return Incomplete(root, "The catalog is busy.");
        }
        finally
        {
            Release(rootId, owner);
        }
    }

    private void Renew(long rootId, string owner)
    {
        try
        {
            var expires = DateTimeOffset.UtcNow.Add(Lease).ToUnixTimeSeconds();
            using var db = database.Open();
            db.ScanLeases.Where(l => l.RootId == rootId && l.Owner == owner)
                .ExecuteUpdate(s => s.SetProperty(l => l.ExpiresAt, expires));
        }
        catch (Exception)
        {
            // Tried again at the next beat; this runs on a timer thread, where a throw ends the process.
        }
    }

    private void Release(long rootId, string owner)
    {
        try
        {
            using var db = database.Open();
            db.ScanLeases.Where(l => l.RootId == rootId && l.Owner == owner).ExecuteDelete();
        }
        catch (Exception e) when (CatalogDatabase.IsBusy(e))
        {
            // The lease expires on its own.
        }
    }

    public bool Refresh(TimeSpan maxAge, TimeSpan budget)
    {
        List<(string Path, string? Attempt)> roots;
        using (var db = database.Open())
            roots = db.Roots.Where(r => r.RemovedAt == null).Select(r => new { r.Path, r.LastAttemptAt })
                .AsEnumerable().Select(r => (r.Path, r.LastAttemptAt)).ToList();

        var due = roots
            .Where(r => r.Attempt is null || DateTime.UtcNow - DateTime.Parse(r.Attempt, null, DateTimeStyles.RoundtripKind) >= maxAge)
            .Select(r => r.Path)
            .ToList();

        // A scan that outlasts the budget is not cancelled: it finishes behind the caller, so that large folders
        // are brought up to date too. Until then its lease makes the next calls return at once.
        var scans = Task.Run(() => due.Aggregate(true, (all, path) => Rescan(path, CancellationToken.None).Completed && all));
        return Task.WaitAny(new Task[] { scans }, (int)budget.TotalMilliseconds) < 0 || !scans.GetAwaiter().GetResult();
    }

    public IReadOnlyList<RepositoryPreview> Preview(string root, CancellationToken cancellation = default)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (RepositoryDiscovery.ProbeDirectory(root) is { } error) throw new PlanstashException("invalid_input", error);

        var paths = new SortedSet<string>(StringComparer.Ordinal);
        var linked = new SortedSet<string>(StringComparer.Ordinal);
        RepositoryDiscovery.Discover(root, 0, paths, linked, [], cancellation);
        if (paths.Count == 0 && linked.Count == 0) paths.Add(root);

        Dictionary<string, RepoRules> rules;
        using (var db = database.Open()) rules = RuleRows.Load(db);
        return paths.Concat(linked).Select(path =>
        {
            var isLinked = linked.Contains(path);
            return new RepositoryPreview(path, Path.GetFileName(path), RepositoryWalker.Relative(root, path), isLinked,
                rules.GetValueOrDefault(path, RepoRules.Default), RepositoryPreviewer.Files(path, cancellation));
        }).ToList();
    }

    private static ScanReport Incomplete(string root, string reason) => new(root, false, 0, 0, 0, 0, 0, 0, [reason]);

    private ScanReport ScanLeased(string root, long rootId, CancellationToken cancellation)
    {
        var issues = new List<string>();
        var known = LoadKnown(rootId);
        var rootError = RepositoryDiscovery.ProbeDirectory(root);

        Dictionary<string, RepoRules> rules;
        using (var db = database.Open()) rules = RuleRows.Load(db);
        RepoRules RulesOf(string path) => rules.GetValueOrDefault(path, RepoRules.Default);

        var paths = new SortedSet<string>(StringComparer.Ordinal);
        var linked = new SortedSet<string>(StringComparer.Ordinal);
        if (rootError is null) RepositoryDiscovery.Discover(root, 0, paths, linked, issues, cancellation);
        // A folder without any Git working copy is tracked as a single folder source.
        if (rootError is null && paths.Count == 0 && linked.Count == 0 && known.Count == 0) paths.Add(root);
        foreach (var path in linked)
        {
            if (RulesOf(path).TrackLinked) paths.Add(path);
            else if (!RulesOf(path).Skip) issues.Add($"{path}: worktree or submodule, not included by default.");
        }
        // A skipped repository that was never tracked leaves no trace.
        paths.RemoveWhere(path => RulesOf(path).Skip && !known.ContainsKey(path));
        paths.UnionWith(known.Keys);

        var repos = paths
            .Select(path => RepositoryWalker.Walk(path, known.GetValueOrDefault(path) ?? [], RulesOf(path), issues, cancellation))
            .ToList();
        if (rootError is not null) issues.Add(rootError);
        cancellation.ThrowIfCancellationRequested();

        return _writer.Apply(root, rootId, repos, rootError, issues);
    }

    private Dictionary<string, List<KnownPlan>> LoadKnown(long rootId)
    {
        using var db = database.Open();
        var result = db.Repos.Where(r => r.RootId == rootId).Select(r => r.Path).ToList()
            .ToDictionary(p => p, _ => new List<KnownPlan>());
        var plans = db.Plans.AsNoTracking().Where(p => p.Source == "file" && p.Repo!.RootId == rootId)
            .Select(p => new { Repository = p.Repo!.Path, Plan = p })
            .ToList();
        foreach (var row in plans) result[row.Repository].Add(KnownPlan.From(row.Plan));
        return result;
    }
}
