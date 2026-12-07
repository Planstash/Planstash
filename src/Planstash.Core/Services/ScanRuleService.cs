using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class ScanRuleService(SqliteDatabase db) : IScanRuleService
{
    public RepoRules RulesFor(string repositoryPath)
    {
        using var c = db.Open();
        return RuleRows.Load(c).GetValueOrDefault(repositoryPath, RepoRules.Default);
    }

    public void Save(string repositoryPath, RepoRules rules) => db.Write((c, tx) =>
    {
        c.Execute("DELETE FROM repo_rules WHERE repo_path = $p", tx, ("$p", repositoryPath));
        var rows = rules.Include.Select(p => (RuleRows.Include, p.Trim()))
            .Concat(rules.Exclude.Select(p => (RuleRows.Exclude, p.Trim())));
        if (rules.Skip) rows = rows.Append((RuleRows.Skip, ""));
        if (rules.TrackLinked) rows = rows.Append((RuleRows.Track, ""));
        foreach (var (kind, pattern) in rows.Distinct())
        {
            if (pattern.Length == 0 && kind is RuleRows.Include or RuleRows.Exclude) continue;
            c.Execute("INSERT INTO repo_rules (repo_path, kind, pattern) VALUES ($p, $k, $v)", tx,
                ("$p", repositoryPath), ("$k", kind), ("$v", pattern));
        }
        c.Touch(tx);
        return true;
    });
}
