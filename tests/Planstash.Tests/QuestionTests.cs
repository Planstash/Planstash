using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class QuestionTests : IDisposable
{
    private const string Agent = "mcp:codex";

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-questions-").FullName;
    private readonly TestCatalog _catalog;

    public QuestionTests() => _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    [Fact]
    public void AQuestionWaitsForTheUserUntilItIsAnswered()
    {
        var plan = _catalog.Plans.SavePlan("Login", "# Login");

        var question = _catalog.Questions.Ask(plan.Id, "Keep the old endpoint?", actor: Agent);
        var waiting = Assert.Single(_catalog.Plans.ListPlans(waiting: true).Plans);
        Assert.Equal(plan.Id, waiting.Id);
        Assert.True(waiting.Waiting);
        Assert.Equal(["Keep the old endpoint?"], _catalog.Plans.GetPlan(plan.Id).Questions.Select(q => q.Text));

        var answered = _catalog.Questions.Answer(plan.Id, "Yes, keep it.");
        Assert.Equal(question.Id, answered.Id);
        Assert.Equal("user", answered.AnsweredBy);
        Assert.NotNull(answered.AnsweredAt);
        Assert.Empty(_catalog.Plans.ListPlans(waiting: true).Plans);
        Assert.False(_catalog.Plans.GetPlan(plan.Id).Plan.Waiting);
        Assert.Equal(answered.Answer, _catalog.Plans.GetPlan(plan.Id).Questions.Single().Answer);
        Assert.Contains(_catalog.Claims.ListNotes(plan.Id), n => n.Kind == "change" && n.Body == "Answered a question.");
    }

    [Fact]
    public void AnswersGoToTheOldestOpenQuestionUnlessANumberIsGiven()
    {
        var plan = _catalog.Plans.SavePlan("Login", "# Login");
        var first = _catalog.Questions.Ask(plan.Id, "First?", actor: Agent);
        var second = _catalog.Questions.Ask(plan.Id, "Second?", actor: Agent);

        Assert.Equal(first.Id, _catalog.Questions.Answer(plan.Id, "One").Id);
        Assert.True(_catalog.Plans.GetPlan(plan.Id).Plan.Waiting);
        Assert.Equal(second.Id, _catalog.Questions.Answer(plan.Id, "Two", second.Id).Id);

        var error = Assert.Throws<PlanstashException>(() => _catalog.Questions.Answer(plan.Id, "Again"));
        Assert.Equal("not_found", error.Code);
    }

    [Fact]
    public void AnAgentCannotAskAboutAPlanAnotherSessionHolds()
    {
        var plan = _catalog.Plans.SavePlan("Login", "# Login");
        var claim = _catalog.Claims.Claim(plan.Id, new ClaimRequest("codex login"), Agent);

        var refused = Assert.Throws<PlanstashException>(() => _catalog.Questions.Ask(plan.Id, "Why?", actor: "mcp:claude"));
        Assert.Equal("claimed", refused.Code);
        Assert.Equal("Holder asks?", _catalog.Questions.Ask(plan.Id, "Holder asks?", claim.ClaimToken, Agent).Text);
    }

    [Fact]
    public void AnEmptyQuestionIsRefused()
    {
        var plan = _catalog.Plans.SavePlan("Login", "# Login");

        Assert.Equal("invalid_input", Assert.Throws<PlanstashException>(() => _catalog.Questions.Ask(plan.Id, "  ")).Code);
        Assert.Equal("invalid_input", Assert.Throws<PlanstashException>(() => _catalog.Questions.Answer(plan.Id, "")).Code);
    }

    [Fact]
    public void APlanWaitingForTheUserIsNotNext()
    {
        var waiting = _catalog.Plans.SavePlan("Login", "# Login");
        var ready = _catalog.Plans.SavePlan("Cart", "# Cart");
        _catalog.Questions.Ask(waiting.Id, "Which?", actor: Agent);

        Assert.Equal([ready.Id], _catalog.Plans.ReadyPlans(limit: 5).Select(r => r.Plan.Id));

        _catalog.Questions.Answer(waiting.Id, "This one.");
        Assert.Equal(2, _catalog.Plans.ReadyPlans(limit: 5).Count);
    }

    [Theory]
    [InlineData(PlanStatus.Closed)]
    [InlineData(PlanStatus.Cancelled)]
    public void AFinishedPlanDoesNotWaitForTheUser(string status)
    {
        var plan = _catalog.Plans.SavePlan("Login", "# Login");
        _catalog.Questions.Ask(plan.Id, "Which?", actor: Agent);

        var finished = _catalog.Plans.SetStatus(plan.Id, status, plan.Revision);

        Assert.False(finished.Waiting);
        Assert.Empty(_catalog.Plans.ListPlans(waiting: true).Plans);
        var refused = Assert.Throws<PlanstashException>(() => _catalog.Questions.Ask(plan.Id, "And now?", actor: Agent));
        Assert.Equal("invalid_input", refused.Code);

        Assert.True(_catalog.Plans.SetStatus(plan.Id, PlanStatus.Open, finished.Revision).Waiting);
    }

    [Fact]
    public async Task AgentsAskAndReadAnswersThroughMcp()
    {
        string id;
        using (var catalog = new TestCatalog(Path.Combine(_temp, "planstash.db")))
            id = catalog.Plans.SavePlan("Login", "# Login\n\nText.").Id;
        await using var agent = await Connect();

        var asked = await Call(agent, "ask_user", new { id, question = "Keep the old endpoint?" });
        Assert.Equal("Keep the old endpoint?", asked.GetProperty("text").GetString());
        Assert.Equal(1, (await Call(agent, "list_plans", new { waiting = true })).GetProperty("total").GetInt32());

        var detail = await Call(agent, "get_plan", new { id });
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("questions")[0].GetProperty("answered_at").ValueKind);
        Assert.Equal("Keep the old endpoint?", detail.GetProperty("questions")[0].GetProperty("text").GetString());
        // The questions come before the text, so they are seen even when the plan is long.
        var raw = detail.GetRawText();
        Assert.True(raw.IndexOf("\"questions\"", StringComparison.Ordinal) < raw.IndexOf("\"markdown\"", StringComparison.Ordinal));

        using (var catalog = new TestCatalog(Path.Combine(_temp, "planstash.db")))
            catalog.Questions.Answer(id, "Yes, keep it.");

        var answered = await Call(agent, "get_plan", new { id });
        var question = answered.GetProperty("questions")[0];
        Assert.Equal("Yes, keep it.", question.GetProperty("answer").GetString());
        Assert.Equal(0, (await Call(agent, "list_plans", new { waiting = true })).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task AReadOnlyProfileCannotAskTheUser()
    {
        var tracked = Path.Combine(_temp, "tracked");
        Directory.CreateDirectory(Path.Combine(tracked, "api", ".git"));
        Directory.CreateDirectory(Path.Combine(tracked, "api", "plans"));
        File.WriteAllText(Path.Combine(tracked, "api", "plans", "plan.md"), "# Api\n\n- [ ] step\n");
        _catalog.Scans.Scan(tracked);
        var id = _catalog.Plans.AllPlans().Single().Id;
        _catalog.Profiles.Save(new("reader", ProfileAccess.Read, false, false,
            [_catalog.Repositories.ListRepositories().Single().Path]));
        await using var client = await Connect("--profile", "reader");

        var error = await Call(client, "ask_user", new { id, question = "Why?" }, expectError: true);
        Assert.Equal("forbidden", error.GetProperty("error").GetString());
    }

    [Fact]
    public void TheWaitingFilterShowsOnlyPlansWaitingForTheUser()
    {
        var waiting = _catalog.Plans.SavePlan("Waiting", "x");
        _catalog.Plans.SavePlan("Other", "x");
        _catalog.Questions.Ask(waiting.Id, "Which?", actor: Agent);
        var model = new MainViewModel(
            _catalog.Plans, _catalog.Repositories, _catalog.Accesses, _catalog.Scans, _catalog.Claims, _catalog.Relations,
            _catalog.Commits, _catalog.Questions);

        model.Reload();
        Assert.True(model.ShowWaitingFilter);
        Assert.Equal(1, model.WaitingCount);
        Assert.Equal(2, model.Rows.Count);

        model.WaitingOnly = true;
        Assert.Equal(waiting.Id, Assert.Single(model.Rows).Id);
        model.Selected = model.Rows[0];
        Assert.True(model.IsWaiting);
        Assert.Single(model.Questions);

        model.AnswerText = "Use the new one.";
        model.AnswerQuestionCommand.Execute(null);
        Assert.Empty(model.Rows);
        Assert.Equal(0, model.WaitingCount);
    }

    private Task<McpClient> Connect(params string[] options) => McpClient.CreateAsync(
        new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = "dotnet",
            Arguments = [Path.Combine(AppContext.BaseDirectory, "planstash.dll"), "mcp", .. options],
            EnvironmentVariables = new Dictionary<string, string?> { ["PLANSTASH_DB"] = Path.Combine(_temp, "planstash.db") },
        }),
        new McpClientOptions { ClientInfo = new Implementation { Name = "codex", Version = "1.0" } });

    private static async Task<JsonElement> Call(McpClient client, string tool, object arguments, bool expectError = false)
    {
        var values = JsonSerializer.SerializeToElement(arguments).EnumerateObject()
            .ToDictionary(p => p.Name, p => (object?)p.Value);
        var result = await client.CallToolAsync(tool, values);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.True((result.IsError ?? false) == expectError, text);
        return JsonElement.Parse(text);
    }
}
