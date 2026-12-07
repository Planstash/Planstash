using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Exceptions;
using Planstash.Core.Files;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class RepositoryService(SqliteDatabase db) : IRepositoryService
{
    public IReadOnlyList<RepositoryInfo> ListRepositories(string? query = null)
    {
        using var c = db.Open();
        CatalogRules.RequireInitialized(c);
        return c.Query("SELECT id, name, rel_path, path FROM repos ORDER BY name, path",
                r => new RepositoryInfo(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3)))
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
        using var c = db.Open();
        return c.Query("SELECT path FROM roots ORDER BY path", r => r.GetString(0));
    }

    public void RemoveRoot(string path) => db.Write((c, tx) =>
    {
        var id = c.Scalar<long?>("SELECT id FROM roots WHERE path = $p", tx, ("$p", path));
        if (id is null) return false;
        // A running scan would write its results back under the removed folder.
        if (c.Scalar<long>("SELECT COUNT(*) FROM scan_lease WHERE root_id = $r AND expires_at >= $now", tx,
                ("$r", id), ("$now", DateTimeOffset.UtcNow.ToUnixTimeSeconds())) > 0)
            throw new PlanstashException("busy", "This folder is being scanned. Try again.", retryable: true);

        const string repos = "(SELECT id FROM repos WHERE root_id = $r)";
        const string files = $"(SELECT id FROM plans WHERE source = 'file' AND repo_id IN {repos})";
        c.Execute($"DELETE FROM events WHERE plan_id IN {files}", tx, ("$r", id));
        c.Execute($"DELETE FROM accesses WHERE plan_id IN {files}", tx, ("$r", id));
        c.Execute($"DELETE FROM plan_claims WHERE plan_id IN {files}", tx, ("$r", id));
        c.Execute($"DELETE FROM plan_notes WHERE plan_id IN {files}", tx, ("$r", id));
        c.Execute($"DELETE FROM plans WHERE source = 'file' AND repo_id IN {repos}", tx, ("$r", id));
        c.Execute($"UPDATE plans SET repo_id = NULL WHERE repo_id IN {repos}", tx, ("$r", id));
        c.Execute("DELETE FROM repos WHERE root_id = $r", tx, ("$r", id));
        c.Execute("DELETE FROM scan_lease WHERE root_id = $r", tx, ("$r", id));
        c.Execute("DELETE FROM roots WHERE id = $r", tx, ("$r", id));
        c.Touch(tx);
        return true;
    });

    public string? LastScanAt()
    {
        using var c = db.Open();
        return c.Scalar<string>("SELECT MIN(last_success_at) FROM roots");
    }

    public IReadOnlyList<string> ScanErrors()
    {
        using var c = db.Open();
        return c.Query("SELECT path || ': ' || last_error FROM roots WHERE last_error IS NOT NULL", r => r.GetString(0));
    }

    public long ChangeSequence()
    {
        using var c = db.Open();
        return c.Scalar<long>("SELECT value FROM meta WHERE key = 'change_seq'");
    }
}
