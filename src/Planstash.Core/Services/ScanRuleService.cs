using Microsoft.EntityFrameworkCore;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Data.Entities;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class ScanRuleService(CatalogDatabase database) : IScanRuleService
{
    public RepoRules RulesFor(string repositoryPath)
    {
        using var db = database.Open();
        return RuleRows.Load(db).GetValueOrDefault(repositoryPath, RepoRules.Default);
    }

    public void Save(string repositoryPath, RepoRules rules) => database.Write(db =>
    {
        db.RepoRules.Where(r => r.RepoPath == repositoryPath).ExecuteDelete();
        var rows = rules.Include.Select(p => (Kind: RuleRows.Include, Pattern: p.Trim()))
            .Concat(rules.Exclude.Select(p => (Kind: RuleRows.Exclude, Pattern: p.Trim())))
            .Where(r => r.Pattern.Length > 0);
        if (rules.Skip) rows = rows.Append((RuleRows.Skip, ""));
        if (rules.TrackLinked) rows = rows.Append((RuleRows.Track, ""));
        db.RepoRules.AddRange(rows.Distinct()
            .Select(r => new RepoRuleEntity { RepoPath = repositoryPath, Kind = r.Kind, Pattern = r.Pattern }));
        db.Touch();
        return true;
    });
}
