using Microsoft.Data.Sqlite;
using Planstash.Core.Abstractions;
using Planstash.Core.Documents;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class VerifyTests : IDisposable
{
    /// <summary>Records what would have run and answers with a set result.</summary>
    private sealed class FakeRunner : IProcessRunner
    {
        public List<(IReadOnlyList<string> Arguments, string Folder)> Calls { get; } = [];

        public Func<ProcessResult> Next { get; set; } = () => new(0, false, "", TimeSpan.Zero);

        public string Run(string program, params string[] arguments) => throw new NotSupportedException();

        public ProcessResult Capture(string program, IReadOnlyList<string> arguments, string workingDirectory, TimeSpan timeout)
        {
            Calls.Add((arguments, workingDirectory));
            return Next();
        }
    }

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-verify-").FullName;
    private readonly string _database;
    private readonly FakeRunner _runner = new();
    private readonly TestCatalog _catalog;

    public VerifyTests()
    {
        _database = Path.Combine(_temp, "planstash.db");
        _catalog = new TestCatalog(_database, processes: _runner);
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private (string Root, string Id) FilePlan(string text)
    {
        var root = Path.Combine(_temp, "repo");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "PLAN.md"), text);
        _catalog.Scans.Scan(root);
        return (root, Assert.Single(_catalog.Plans.AllPlans()).Id);
    }

    /// <summary>Moves the end of every run into the year 2000, so that it is older than any change.</summary>
    private void AgeRuns()
    {
        using var connection = new SqliteConnection($"Data Source={_database};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE verify_runs SET at = '2000-01-01T00:00:00.0000000Z'";
        command.ExecuteNonQuery();
    }

    private static ProcessResult Finished(int exit, string output = "") => new(exit, false, output, TimeSpan.FromMilliseconds(1500));

    [Fact]
    public void FrontMatterDeclaresTheCommand()
    {
        var document = PlanDocument.Parse("---\ntitle: Login\nverify: dotnet test\n---\n# Login", "fallback");

        Assert.Equal("dotnet test", document.Verify);
    }

    [Fact]
    public void QuotesAndACommentAroundTheCommandAreNotPartOfIt()
    {
        var document = PlanDocument.Parse("---\nverify: \"dotnet test --no-build\" # fast\n---\n# Login", "fallback");

        Assert.Equal("dotnet test --no-build", document.Verify);
    }

    [Fact]
    public void OnlyTheFrontMatterDeclaresTheCommand()
    {
        Assert.Null(PlanDocument.Parse("# Login\nverify: dotnet test", "fallback").Verify);
        Assert.Null(PlanDocument.Parse("---\nverify:\n---\n# Login", "fallback").Verify);
    }

    [Fact]
    public void ARunInTheRepositoryIsRecordedAsPassed()
    {
        _runner.Next = () => Finished(0, "All 12 passed\n");
        var (root, id) = FilePlan("---\nverify: dotnet test\n---\n# Plan");

        var run = _catalog.Verify.Run(id, "tester");

        Assert.True(run.Passed);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(1500, run.DurationMs);
        Assert.Equal("All 12 passed", run.OutputTail);
        Assert.Equal("dotnet test", run.Command);
        Assert.Equal("tester", run.Actor);
        var (arguments, folder) = Assert.Single(_runner.Calls);
        Assert.Equal("dotnet test", arguments[^1]);
        Assert.EndsWith("repo", folder, StringComparison.Ordinal);
        Assert.Equal(Path.GetFileName(root), Path.GetFileName(folder));

        var verify = _catalog.Plans.GetPlan(id).Verify;
        Assert.Equal("dotnet test", verify.Command);
        Assert.Equal(run, verify.Last);
        Assert.False(verify.Stale);
        Assert.Null(_catalog.Verify.CloseWarning(id));
    }

    [Fact]
    public void AFailedRunWarnsWhenThePlanIsClosed()
    {
        _runner.Next = () => Finished(1, "2 failed");
        var (_, id) = FilePlan("---\nverify: dotnet test\n---\n# Plan");

        var run = _catalog.Verify.Run(id);

        Assert.False(run.Passed);
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("Closed, but the last verify run failed with exit code 1.", _catalog.Verify.CloseWarning(id));
    }

    [Fact]
    public void ATimeoutIsAFailureWithoutAnExitCode()
    {
        _runner.Next = () => new(null, true, "still waiting", TimeSpan.FromMinutes(10));
        var (_, id) = FilePlan("---\nverify: dotnet test\n---\n# Plan");

        var run = _catalog.Verify.Run(id);

        Assert.False(run.Passed);
        Assert.Null(run.ExitCode);
        Assert.Contains("Timed out after 10 minutes.", run.OutputTail, StringComparison.Ordinal);
        Assert.Equal("Closed, but the last verify run did not finish.", _catalog.Verify.CloseWarning(id));
    }

    [Fact]
    public void ACommandThatCannotStartIsAFailureWithItsReason()
    {
        _runner.Next = () => throw new IOException("no such shell");
        var (_, id) = FilePlan("---\nverify: dotnet test\n---\n# Plan");

        var run = _catalog.Verify.Run(id);

        Assert.False(run.Passed);
        Assert.Equal("no such shell", run.OutputTail);
    }

    [Fact]
    public void OnlyTheEndOfTheOutputIsKept()
    {
        _runner.Next = () => Finished(0, new string('a', 5000) + "END");
        var (_, id) = FilePlan("---\nverify: dotnet test\n---\n# Plan");

        var run = _catalog.Verify.Run(id);

        Assert.Equal(2000, run.OutputTail.Length);
        Assert.EndsWith("END", run.OutputTail, StringComparison.Ordinal);
    }

    [Fact]
    public void AClosedPlanWithoutARunWarns()
    {
        var (_, id) = FilePlan("---\nverify: dotnet test\n---\n# Plan");

        Assert.Equal("Closed without a verify run. The user can check it with planstash verify " + id
            + "; the MCP server never runs it.", _catalog.Verify.CloseWarning(id));
    }

    [Fact]
    public void APlanWithoutACommandHasNoCheck()
    {
        var (_, id) = FilePlan("# Plan");

        Assert.Null(_catalog.Verify.CloseWarning(id));
        Assert.Null(_catalog.Plans.GetPlan(id).Verify.Command);
        var error = Assert.Throws<PlanstashException>(() => _catalog.Verify.Run(id));
        Assert.Equal("invalid_input", error.Code);
        Assert.Empty(_runner.Calls);
    }

    [Fact]
    public void ATextChangeMakesTheLastRunStaleUntilItRunsAgain()
    {
        _runner.Next = () => Finished(0);
        FilePlan("# Anchor");
        var repository = Assert.Single(_catalog.Repositories.ListRepositories()).Id;
        var plan = _catalog.Plans.SavePlan("Plan", "# Plan\nold", repository);
        _catalog.Verify.SetCommand(plan.Id, "dotnet test");
        _catalog.Verify.Run(plan.Id);
        AgeRuns();

        Assert.True(_catalog.Plans.GetPlan(plan.Id).Verify.Stale);
        Assert.Equal("Closed, but the plan changed after its last verify run.", _catalog.Verify.CloseWarning(plan.Id));

        _catalog.Plans.UpdatePlan(plan.Id, "# Plan\nnew step", plan.Revision);
        Assert.True(_catalog.Plans.GetPlan(plan.Id).Verify.Stale);

        _catalog.Verify.Run(plan.Id);
        Assert.False(_catalog.Plans.GetPlan(plan.Id).Verify.Stale);
        Assert.Null(_catalog.Verify.CloseWarning(plan.Id));
    }

    [Fact]
    public void ASavedPlanStoresItsCommandAndTheFrontMatterIsTheFallback()
    {
        var declared = _catalog.Plans.SavePlan("Plan", "---\nverify: dotnet build\n---\n# Plan");
        Assert.Equal("dotnet build", _catalog.Plans.GetPlan(declared.Id).Verify.Command);

        _catalog.Verify.SetCommand(declared.Id, "  dotnet test  ");
        Assert.Equal("dotnet test", _catalog.Plans.GetPlan(declared.Id).Verify.Command);

        _catalog.Verify.SetCommand(declared.Id, "   ");
        Assert.Equal("dotnet build", _catalog.Plans.GetPlan(declared.Id).Verify.Command);
    }

    [Fact]
    public void OnlyPlansSavedInPlanstashStoreACommand()
    {
        var (_, id) = FilePlan("# Plan");

        var error = Assert.Throws<PlanstashException>(() => _catalog.Verify.SetCommand(id, "dotnet test"));

        Assert.Equal("invalid_input", error.Code);
        Assert.Null(_catalog.Plans.GetPlan(id).Verify.Command);
    }

    [Fact]
    public void AStoredCommandIsOneLine()
    {
        var plan = _catalog.Plans.SavePlan("Plan", "# Plan");

        var error = Assert.Throws<PlanstashException>(() => _catalog.Verify.SetCommand(plan.Id, "dotnet test\nrm -rf x"));

        Assert.Equal("invalid_input", error.Code);
    }

    [Fact]
    public void AnotherCommandMakesTheLastRunStale()
    {
        FilePlan("# Anchor");
        var repository = Assert.Single(_catalog.Repositories.ListRepositories()).Id;
        var plan = _catalog.Plans.SavePlan("Plan", "# Plan", repository);
        _catalog.Verify.SetCommand(plan.Id, "dotnet build");
        _catalog.Verify.Run(plan.Id);

        _catalog.Verify.SetCommand(plan.Id, "dotnet test");

        Assert.True(_catalog.Plans.GetPlan(plan.Id).Verify.Stale);
        Assert.Equal("Closed, but the plan changed after its last verify run.", _catalog.Verify.CloseWarning(plan.Id));
    }

    [Fact]
    public void OnlyTheConfirmedCommandRuns()
    {
        var (root, id) = FilePlan("---\nverify: dotnet test\n---\n# Plan");
        File.WriteAllText(Path.Combine(root, "PLAN.md"), "---\nverify: rm -rf x\n---\n# Plan");

        var error = Assert.Throws<PlanstashException>(() => _catalog.Verify.Run(id, confirmed: "dotnet test"));

        Assert.Equal("conflict", error.Code);
        Assert.Empty(_runner.Calls);
        Assert.Null(_catalog.Plans.GetPlan(id).Verify.Last);

        _catalog.Verify.Run(id, confirmed: "rm -rf x");
        Assert.Equal("rm -rf x", Assert.Single(_runner.Calls).Arguments[^1]);
    }
}
