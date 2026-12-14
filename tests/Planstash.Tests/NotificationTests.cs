using Planstash.Core.Models;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;
using Planstash.Desktop.Services;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class NotificationTests : IDisposable
{
    private const string Agent = "mcp:codex";

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-notify-").FullName;
    private readonly TestCatalog _catalog;
    private readonly List<PlanNotice> _noticed = [];

    public NotificationTests() => _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private MainViewModel Model(ISettingsStore? settings = null)
    {
        var model = new MainViewModel(
            _catalog.Plans, _catalog.Repositories, _catalog.Accesses, _catalog.Scans, _catalog.Claims, _catalog.Relations, _catalog.Commits, _catalog.Questions, settings);
        model.Noticed += _noticed.Add;
        return model;
    }

    private ClaimResult Claim(string id) => _catalog.Claims.Claim(id, new ClaimRequest("session"), Agent);

    [Fact]
    public void AReleaseByAnAgentIsReportedOnce()
    {
        var plan = _catalog.Plans.SavePlan("Parser", "x");
        var claim = Claim(plan.Id);
        var model = Model();

        _catalog.Claims.Release(plan.Id, claim.ClaimToken, "Done, tests are next.", actor: Agent);
        model.ReloadIfChanged();
        model.Reload();

        var notice = Assert.Single(_noticed);
        Assert.Contains("Codex", notice.Title);
        Assert.Equal($"{plan.Id} · Parser", notice.Body);
    }

    [Fact]
    public void AClaimEndedByTheUserIsNotAnAgentsRelease()
    {
        var plan = _catalog.Plans.SavePlan("Parser", "x");
        var claim = Claim(plan.Id);
        var model = Model();

        _catalog.Claims.AddNote(plan.Id, "Halfway.", claimToken: claim.ClaimToken, actor: Agent);
        model.ReloadIfChanged();
        _catalog.Claims.ForceRelease(plan.Id);
        model.ReloadIfChanged();

        Assert.Empty(_noticed);
    }

    [Fact]
    public void FinishingTheLastBlockerIsReportedOnce()
    {
        var first = _catalog.Plans.SavePlan("First", "x");
        var second = _catalog.Plans.SavePlan("Second", "x");
        var waiting = _catalog.Plans.SavePlan("Waiting", "x");
        _catalog.Relations.AddDependency(waiting.Id, first.Id);
        _catalog.Relations.AddDependency(waiting.Id, second.Id);
        var model = Model();

        _catalog.Plans.SetStatus(first.Id, PlanStatus.Closed, first.Revision);
        model.ReloadIfChanged();
        Assert.Empty(_noticed);
        _catalog.Plans.SetStatus(second.Id, PlanStatus.Closed, second.Revision);
        model.ReloadIfChanged();
        model.Reload();

        var notice = Assert.Single(_noticed);
        Assert.Equal(Localizer.Format(Strings.NotifyUnblocked), notice.Title);
        Assert.Equal($"{waiting.Id} · Waiting", notice.Body);
    }

    [Fact]
    public void AClaimRunningOutIsReportedOnce()
    {
        var plan = _catalog.Plans.SavePlan("Parser", "x");
        Claim(plan.Id);
        var model = Model();

        _catalog.ExpireClaims();
        model.Reload();
        model.Reload();

        Assert.Equal(Strings.NotifyStale, Assert.Single(_noticed).Title);
    }

    [Fact]
    public void WhatHappenedBeforeTheStartIsNotReported()
    {
        var blocker = _catalog.Plans.SavePlan("First", "x");
        var waiting = _catalog.Plans.SavePlan("Waiting", "x");
        _catalog.Relations.AddDependency(waiting.Id, blocker.Id);
        _catalog.Plans.SetStatus(blocker.Id, PlanStatus.Closed, blocker.Revision);
        var released = _catalog.Plans.SavePlan("Released", "x");
        _catalog.Claims.Release(released.Id, Claim(released.Id).ClaimToken, "Done.", actor: Agent);
        Claim(waiting.Id);
        _catalog.ExpireClaims();

        var model = Model();
        model.Reload();

        Assert.Empty(_noticed);
    }

    [Fact]
    public async Task WhatTheFirstScanFindsIsNotReportedButLaterChangesAre()
    {
        var root = Path.Combine(_temp, "notes");
        Directory.CreateDirectory(root);
        var first = Path.Combine(root, "first-plan.md");
        var second = Path.Combine(root, "second-plan.md");
        File.WriteAllText(first, "---\nstatus: open\n---\n# First");
        File.WriteAllText(second, "---\nstatus: open\n---\n# Second");
        _catalog.Scans.Scan(root);
        var plans = _catalog.Plans.AllPlans().ToDictionary(p => p.Title, p => p.Id);
        var waiting = _catalog.Plans.SavePlan("Waiting", "x");
        var later = _catalog.Plans.SavePlan("Later", "x");
        _catalog.Relations.AddDependency(waiting.Id, plans["First"]);
        _catalog.Relations.AddDependency(later.Id, plans["Second"]);
        var model = Model();

        File.WriteAllText(first, "---\nstatus: closed\n---\n# First");
        await model.ScanAsync();
        Assert.Empty(_noticed);

        File.WriteAllText(second, "---\nstatus: closed\n---\n# Second");
        await model.ScanAsync();
        Assert.Equal($"{later.Id} · Later", Assert.Single(_noticed).Body);
    }

    [Fact]
    public void WhatPassedWhileTurnedOffIsNotReplayed()
    {
        var settings = new JsonSettingsStore(Path.Combine(_temp, "settings.json"));
        Assert.True(settings.Notifications);
        var plan = _catalog.Plans.SavePlan("Parser", "x");
        Claim(plan.Id);
        var model = Model(settings);

        model.Notifications = false;
        _catalog.ExpireClaims();
        model.Reload();
        Assert.False(new JsonSettingsStore(Path.Combine(_temp, "settings.json")).Notifications);
        model.Notifications = true;
        model.Reload();

        Assert.Empty(_noticed);
    }

    [Fact]
    public void TheTextIsHandedOverAsDataNotAsScript()
    {
        const string hostile = "\"; do shell script \"x\" $(calc) '";

        var mac = DesktopNotification.Mac("Title", hostile);
        var windows = DesktopNotification.Windows("Title", hostile);

        Assert.Equal(hostile, mac.ArgumentList[^1]);
        Assert.DoesNotContain(mac.ArgumentList.SkipLast(1), a => a.Contains(hostile));
        Assert.Equal(hostile, windows.Environment["PLANSTASH_BODY"]);
        Assert.DoesNotContain(windows.ArgumentList, a => a.Contains(hostile));
    }

    [Fact]
    public void AQuestionForTheUserIsReportedOnce()
    {
        var plan = _catalog.Plans.SavePlan("Parser", "x");
        var model = Model();
        model.Reload();

        _catalog.Questions.Ask(plan.Id, "Which parser?", actor: Agent);
        model.ReloadIfChanged();
        model.Reload();

        var notice = Assert.Single(_noticed);
        Assert.Equal(Strings.NotifyQuestion, notice.Title);
        Assert.Equal($"{plan.Id} · Parser", notice.Body);
    }
}
