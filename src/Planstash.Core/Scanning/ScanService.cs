using System.Globalization;
using Microsoft.Data.Sqlite;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Scanning;

/// <summary>One scan per root at a time, across processes, guarded by a lease row.</summary>
internal sealed class ScanService(SqliteDatabase db) : IScanService
{
    private readonly ScanResultWriter _writer = new(db);

    public ScanReport Scan(string root, CancellationToken cancellation)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var owner = Guid.NewGuid().ToString("N");
        long rootId;
        using (var c = db.Open())
        {
            if (c.Scalar<long>("SELECT COUNT(*) FROM roots WHERE path = $p", null, ("$p", root)) == 0 && !Directory.Exists(root))
                throw new PlanstashException("invalid_input", $"Folder not found: {root}");
            c.Execute("INSERT OR IGNORE INTO roots (path) VALUES ($p)", null, ("$p", root));
            // Adding a removed folder again brings its plans back.
            if (c.Execute("UPDATE roots SET removed_at = NULL WHERE path = $p AND removed_at IS NOT NULL", null, ("$p", root)) > 0)
                c.Execute("UPDATE meta SET value = value + 1 WHERE key = 'change_seq'");
            rootId = c.Scalar<long>("SELECT id FROM roots WHERE path = $p", null, ("$p", root));

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var leased = c.Execute("""
                INSERT INTO scan_lease VALUES ($r, $o, $until)
                ON CONFLICT (root_id) DO UPDATE SET owner = $o, expires_at = $until WHERE expires_at < $now
                """, null, ("$r", rootId), ("$o", owner), ("$until", now + 60), ("$now", now));
            if (leased == 0) return Incomplete(root, "Another Planstash process is scanning this folder.");
        }

        try
        {
            return ScanLeased(root, rootId, cancellation);
        }
        catch (OperationCanceledException)
        {
            return Incomplete(root, "The scan did not finish in time.");
        }
        catch (SqliteException e) when (e.SqliteErrorCode is 5 or 6)
        {
            return Incomplete(root, "The catalog is busy.");
        }
        finally
        {
            using var c = db.Open();
            c.Execute("DELETE FROM scan_lease WHERE root_id = $r AND owner = $o", null, ("$r", rootId), ("$o", owner));
        }
    }

    public bool Refresh(TimeSpan maxAge, TimeSpan budget)
    {
        List<(string Path, string? Attempt)> roots;
        using (var c = db.Open())
            roots = c.Query("SELECT path, last_attempt_at FROM roots WHERE removed_at IS NULL", r => (r.GetString(0), r.Text(1)));

        using var timeout = new CancellationTokenSource(budget);
        var stale = false;
        foreach (var (path, attempt) in roots)
        {
            if (attempt is not null
                && DateTime.UtcNow - DateTime.Parse(attempt, null, DateTimeStyles.RoundtripKind) < maxAge) continue;
            stale |= !Scan(path, timeout.Token).Completed;
        }
        return stale;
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
        using (var c = db.Open()) rules = RuleRows.Load(c);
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
        using (var c = db.Open()) rules = RuleRows.Load(c);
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
        using var c = db.Open();
        var result = c.Query("SELECT path FROM repos WHERE root_id = $r", r => r.GetString(0), null, ("$r", rootId))
            .ToDictionary(p => p, _ => new List<KnownPlan>());
        foreach (var (repo, plan) in c.Query("""
            SELECT r.path, p.id, p.rel_path, p.content_hash, p.size, p.mtime, p.title,
                   p.file_status, p.local_status, p.local_snapshot, p.availability
            FROM plans p JOIN repos r ON r.id = p.repo_id WHERE r.root_id = $r AND p.source = 'file'
            """,
            r => (r.GetString(0), new KnownPlan(r.GetInt64(1), r.GetString(2), r.Text(3), r.Long(4), r.Long(5), r.GetString(6),
                r.Text(7), r.Text(8), r.Text(9), r.GetString(10))), null, ("$r", rootId)))
            result[repo].Add(plan);
        return result;
    }
}
