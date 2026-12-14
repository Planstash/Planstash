using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Data.Entities;
using Planstash.Core.Documents;
using Planstash.Core.Exceptions;
using Planstash.Core.Files;
using Planstash.Core.Models;
using Planstash.Core.Scanning;

namespace Planstash.Core.Services;

internal sealed class SplitService(CatalogDatabase database) : ISplitService
{
    private const int MaxParts = 50;
    private const int MaxGroupName = 80;

    public IReadOnlyList<MarkdownSection> Sections(string id, int level)
    {
        if (level is < 1 or > 6) throw Invalid("level must be between 1 and 6.");
        using var db = database.Open();
        var plan = PlanQueries.Find(db, PlanId.Parse(id));
        return MarkdownSections.AtLevel(ReadText(db, plan), level);
    }

    public SplitResult Split(
        string id, IReadOnlyList<SplitPart> parts, string? group = null, bool chain = false, string? requestId = null,
        string? claimToken = null, string actor = "user")
    {
        var key = PlanId.Parse(id);
        if (parts.Count is < 1 or > MaxParts) throw Invalid($"Pass 1 to {MaxParts} parts.");
        var name = group?.Trim() ?? "";
        if (name.Length > MaxGroupName) throw Invalid($"A group name is at most {MaxGroupName} characters.");
        foreach (var part in parts) Validate(part);
        requestId = string.IsNullOrEmpty(requestId) ? null : requestId;
        var fingerprint = Fingerprint(key, name, chain, parts);

        return database.Write(db =>
        {
            var source = PlanQueries.Find(db, key);
            db.Scope.Require(ProfileAccess.Manage);

            if (requestId is not null)
            {
                var earlier = Earlier(db, requestId);
                if (earlier.Count > 0)
                {
                    if (earlier.Any(p => p.RequestHash != fingerprint))
                        throw new PlanstashException("conflict", "request_id was already used with different content. Use a new request_id.");
                    return new SplitResult(PlanQueries.Find(db, key), earlier.Select(p => PlanQueries.Find(db, p.Id)).ToList());
                }
            }

            ClaimStore.RequireOwnership(db, key, claimToken, actor);
            if (!db.Scope.Allows(source.RepoId)) throw new PlanstashException("forbidden", "This profile may not split this plan.");

            var body = parts.Any(p => p.Markdown is null) ? ReadText(db, source) : null;
            var texts = parts.Select(p => (Title: p.Title.Trim(), Markdown: p.Markdown ?? Section(body!, p.Heading!, key))).ToList();
            foreach (var (title, markdown) in texts)
            {
                if (string.IsNullOrWhiteSpace(markdown)) throw Invalid($"Part '{title}' has no text.");
                if (Encoding.UTF8.GetByteCount(markdown) > ScanLimits.MaxFileBytes) throw Invalid($"Part '{title}' is larger than 2 MiB.");
            }

            // Without a name the parts join the source's own group, or else a group named after the source.
            var groupName = name.Length > 0 ? name : source.Group ?? Truncate(source.Title);
            var target = db.Groups.FirstOrDefault(g => g.Name == groupName);
            if (target is null)
            {
                db.Groups.Add(target = new GroupEntity { Name = groupName });
                db.SaveChanges();
            }

            var children = texts.Select((part, i) =>
            {
                var counted = PlanDocument.Parse(part.Markdown, part.Title);
                return new PlanEntity
                {
                    RepoId = source.RepoId,
                    Source = PlanSource.App,
                    Title = part.Title,
                    Markdown = part.Markdown,
                    LocalStatus = PlanStatus.Open,
                    UpdatedAt = ContextExtensions.Now(),
                    RequestId = requestId is null ? null : RequestKey(requestId, i),
                    RequestHash = fingerprint,
                    TasksDone = counted.TasksDone,
                    TasksTotal = counted.TasksTotal,
                    GroupId = target.Id,
                };
            }).ToList();
            db.Plans.AddRange(children);
            db.SaveChanges();

            for (var i = 0; i < children.Count; i++)
            {
                var child = children[i];
                db.AddEvent(child.Id, null, PlanStatus.Open, actor, null);
                VersionStore.Record(db, child.Id, child.Markdown!);
                ClaimStore.AddNote(db, child.Id, actor, null, NoteKind.Change, $"Split from {PlanId.Format(key)}.", null, null);
                if (chain && i > 0) db.Links.Add(new LinkEntity { PlanId = child.Id, DependsOnId = children[i - 1].Id });
            }

            var sourceEntity = db.Plans.Single(p => p.Id == key);
            sourceEntity.GroupId = target.Id;
            var listed = string.Join(", ", children.Select(c => $"{PlanId.Format(c.Id)} {c.Title}"));
            ClaimStore.AddNote(db, key, actor, null, NoteKind.Change,
                $"Split into {children.Count} plans in {groupName}: {listed}.", null, null);
            db.SaveChanges();
            db.Touch();

            return new SplitResult(PlanQueries.Find(db, key), children.Select(c => PlanQueries.Find(db, c.Id)).ToList());
        });
    }

    private static void Validate(SplitPart part)
    {
        if (string.IsNullOrWhiteSpace(part.Title)) throw Invalid("Every part needs a title.");
        if ((part.Markdown is null) == (part.Heading is null))
            throw Invalid($"Part '{part.Title}' needs markdown or heading, not both.");
        if (part.Heading is not null && part.Heading.Trim().TrimStart('#').Trim().Length == 0)
            throw Invalid($"Part '{part.Title}' has an empty heading.");
    }

    // The section under a heading of the source. A heading that occurs twice must be given as markdown.
    private static string Section(string body, string heading, long key)
    {
        var matches = MarkdownSections.Named(body, heading);
        return matches.Count switch
        {
            0 => throw new PlanstashException("not_found", $"{PlanId.Format(key)} has no heading '{heading}'."),
            1 => matches[0].Markdown,
            _ => throw Invalid($"{PlanId.Format(key)} has {matches.Count} headings '{heading}'. Pass that part's text as markdown."),
        };
    }

    // A file plan's text is read from its file; a plan saved in Planstash keeps its own.
    private static string ReadText(PlanstashDbContext db, PlanSummary plan) =>
        (plan.Source == PlanSource.File
            ? SafePath.TryRead(db.Repos.AsNoTracking().Single(r => r.Id == plan.RepoId).Path, plan.Path!)
            : db.Plans.AsNoTracking().Single(p => p.Id == PlanId.Parse(plan.Id)).Markdown)
        ?? throw Invalid($"The text of {plan.Id} cannot be read.");

    // The children of an earlier split with this request id, in the order of their parts.
    private static List<PlanEntity> Earlier(PlanstashDbContext db, string requestId)
    {
        var found = new List<PlanEntity>();
        for (var i = 0; ; i++)
        {
            var child = db.Plans.AsNoTracking().FirstOrDefault(p => p.RequestId == RequestKey(requestId, i));
            if (child is null) return found;
            found.Add(child);
        }
    }

    private static string RequestKey(string requestId, int index) => $"split:{requestId}:{index}";

    private static string Fingerprint(long key, string group, bool chain, IEnumerable<SplitPart> parts)
    {
        var fields = new List<string> { PlanId.Format(key), group, chain.ToString() };
        fields.AddRange(parts.Select(p => $"{p.Title.Trim()}\u001e{p.Markdown}\u001e{p.Heading}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f', fields))));
    }

    private static string Truncate(string title) => title.Length <= MaxGroupName ? title : title[..MaxGroupName];

    private static PlanstashException Invalid(string message) => new("invalid_input", message);
}
