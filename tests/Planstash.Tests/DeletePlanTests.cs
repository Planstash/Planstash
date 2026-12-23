using System.Reflection;
using Microsoft.Data.Sqlite;
using ModelContextProtocol.Server;
using Planstash.Cli.Mcp;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class DeletePlanTests : IDisposable
{
    private const string Agent = "mcp:codex";

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-delete-").FullName;
    private readonly TestCatalog _catalog;

    public DeletePlanTests() => _catalog = new TestCatalog(Database);

    private string Database => Path.Combine(_temp, "planstash.db");

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private string Code(string id) => Assert.Throws<PlanstashException>(() => _catalog.Plans.DeletePlan(id)).Code;

    private MainViewModel Model() => new(
        _catalog.Plans, _catalog.Repositories, _catalog.Accesses, _catalog.Scans, _catalog.Claims, _catalog.Relations, _catalog.Commits, _catalog.Questions);

    [Fact]
    public void NothingOfADeletedPlanIsLeftInAnyTable()
    {
        var root = Path.Combine(_temp, "app");
        Directory.CreateDirectory(Path.Combine(root, ".git"));
        _catalog.Scans.Scan(root);
        var plan = _catalog.Plans.SavePlan("Gone", "one", _catalog.Repositories.ListRepositories().Single().Id);
        var before = _catalog.Plans.SavePlan("Before", "x");
        var after = _catalog.Plans.SavePlan("After", "x");
        _catalog.Plans.UpdatePlan(plan.Id, "two", plan.Revision);
        _catalog.Relations.AddDependency(plan.Id, before.Id);
        _catalog.Relations.AddDependency(after.Id, plan.Id);
        _catalog.Relations.ChangeTags(plan.Id, ["backend"]);
        _catalog.Relations.SetGroup(plan.Id, "Release");
        var claim = _catalog.Claims.Claim(plan.Id, new ClaimRequest("session"), Agent);
        _catalog.Questions.Ask(plan.Id, "Which?", claim.ClaimToken, Agent);
        _catalog.Accesses.RecordAccess(plan.Id, Agent);
        _catalog.Verify.SetCommand(plan.Id, "echo ok");
        _catalog.Verify.Run(plan.Id);
        _catalog.Claims.ForceRelease(plan.Id);

        _catalog.Plans.DeletePlan(plan.Id);

        using var connection = new SqliteConnection($"Data Source={Database};Pooling=False");
        connection.Open();
        var checkedTables = 0;
        foreach (var (table, column) in PlanColumns(connection))
        {
            using var count = connection.CreateCommand();
            count.CommandText = $"SELECT COUNT(*) FROM \"{table}\" WHERE \"{column}\" = {plan.Id[3..]}";
            Assert.True(0L == (long)count.ExecuteScalar()!, $"{table}.{column}");
            checkedTables++;
        }
        Assert.True(checkedTables >= 11, $"{checkedTables} tables");
        Assert.Equal([after.Id, before.Id], _catalog.Plans.AllPlans().Select(p => p.Id));
        Assert.Empty(_catalog.Plans.GetPlan(after.Id).Plan.BlockedBy);
        Assert.Contains(_catalog.Claims.ListNotes(after.Id), n => n.Body.Contains($"{plan.Id} (Gone), which was deleted", StringComparison.Ordinal));
        Assert.Equal("not_found", Code(plan.Id));
        Assert.NotEqual(plan.Id, _catalog.Plans.SavePlan("Next", "x").Id);
    }

    private static List<(string Table, string Column)> PlanColumns(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT m.name, f."from" FROM sqlite_master m, pragma_foreign_key_list(m.name) f
            WHERE m.type = 'table' AND f."table" = 'plans' UNION SELECT 'plans', 'id'
            """;
        using var reader = command.ExecuteReader();
        var found = new List<(string, string)>();
        while (reader.Read()) found.Add((reader.GetString(0), reader.GetString(1)));
        return found;
    }

    [Fact]
    public void TheLastIdIsNotGivenToANewPlan()
    {
        var plan = _catalog.Plans.SavePlan("Gone", "x");
        _catalog.Plans.DeletePlan(plan.Id);
        Assert.Equal("PL-2", _catalog.Plans.SavePlan("Next", "x").Id);
    }

    [Fact]
    public void AFilePlanIsDeletedOnlyWhenItsFileIsGone()
    {
        var root = Path.Combine(_temp, "notes");
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "PLAN.md");
        File.WriteAllText(file, "# File");
        _catalog.Scans.Scan(root);
        var id = _catalog.Plans.AllPlans().Single().Id;
        Assert.Equal("invalid_input", Code(id));
        Assert.True(File.Exists(file));

        File.Delete(file);
        _catalog.Scans.Scan(root);
        _catalog.Plans.DeletePlan(id);
        Assert.Empty(_catalog.Plans.AllPlans());

        File.WriteAllText(file, "# File");
        _catalog.Scans.Scan(root);
        Assert.NotEqual(id, _catalog.Plans.AllPlans().Single().Id);
    }

    [Fact]
    public void AHeldPlanIsDeletedOnlyWhenTheClaimEnded()
    {
        var plan = _catalog.Plans.SavePlan("Held", "x");
        _catalog.Claims.Claim(plan.Id, new ClaimRequest("session"), Agent);
        Assert.Equal("claimed", Code(plan.Id));

        _catalog.ExpireClaims();
        _catalog.Plans.DeletePlan(plan.Id);
        Assert.Empty(_catalog.Plans.AllPlans());
    }

    [Fact]
    public void NoAgentToolDeletesPlans() =>
        Assert.DoesNotContain(typeof(PlanTools).Assembly.GetTypes().SelectMany(t => t.GetMethods())
                .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name),
            name => name?.Contains("delete", StringComparison.OrdinalIgnoreCase) == true);

    [Fact]
    public void TheListGoesOnToTheNextPlan()
    {
        for (var i = 1; i <= 4; i++) _catalog.Plans.SavePlan($"Plan {i}", "x");
        var model = Model();
        model.Selected = model.Rows[1];

        model.Delete([model.Rows[1]]);
        Assert.Equal("Plan 2", model.Selected?.Title);
        Assert.Contains("PL-3", model.Message, StringComparison.Ordinal);

        model.Delete([model.Rows[1], model.Rows[2]]);
        Assert.Equal("Plan 4", model.Selected?.Title);

        model.Delete([model.Rows[0]]);
        Assert.Null(model.Selected);
        Assert.False(model.CanDelete || model.HasSelection);
    }

    [Fact]
    public void OnePlanThatCannotGoDoesNotKeepTheOthers()
    {
        _catalog.Plans.SavePlan("Free", "x");
        var held = _catalog.Plans.SavePlan("Held", "x");
        var model = Model();
        var rows = model.Rows.ToList();
        _catalog.Claims.Claim(held.Id, new ClaimRequest("session"), Agent);

        model.Delete(rows);

        Assert.Equal(held.Id, Assert.Single(_catalog.Plans.AllPlans()).Id);
        Assert.Contains("PL-1", model.Message, StringComparison.Ordinal);
    }
}
