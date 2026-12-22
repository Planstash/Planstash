using Microsoft.EntityFrameworkCore;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Data.Entities;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class VerifyService(CatalogDatabase database, IProcessRunner processes, IPlanService plans) : IVerifyService
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    public VerifyRun Run(string id, string actor = "user", string? confirmed = null)
    {
        var detail = plans.GetPlan(id);
        var plan = detail.Plan;
        var command = detail.Verify.Command
            ?? throw new PlanstashException("invalid_input",
                $"{plan.Id} has no verify command. Add verify: to its front matter, or store one with planstash verify {plan.Id} --set.");
        if (confirmed is not null && confirmed != command)
            throw new PlanstashException("conflict", $"The verify command of {plan.Id} changed since it was confirmed.", retryable: true);
        var folder = RepositoryFolder(plan.Id, plan.RepoId);

        // The process runs without the catalog open for writing, so other work is not held up for minutes.
        var (program, arguments) = Shell(command);
        ProcessResult result;
        try
        {
            result = processes.Capture(program, arguments, folder, Timeout);
        }
        catch (IOException e)
        {
            // A command that cannot start is a failed check, and the reason is kept.
            result = new(null, false, e.Message, TimeSpan.Zero);
        }

        var passed = !result.TimedOut && result.ExitCode == 0;
        var output = result.TimedOut ? $"{result.Output.TrimEnd()}\nTimed out after {Timeout.TotalMinutes:0} minutes." : result.Output;
        var tail = output.Length <= VerifyStore.TailChars ? output.TrimEnd() : output[^VerifyStore.TailChars..].TrimEnd();
        var at = ContextExtensions.Now();
        var key = PlanId.Parse(plan.Id);

        database.Write(db =>
        {
            db.Scope.Require(ProfileAccess.Work);
            db.VerifyRuns.Add(new VerifyRunEntity
            {
                PlanId = key,
                At = at,
                Command = command,
                Passed = passed,
                ExitCode = result.ExitCode,
                DurationMs = (long)result.Duration.TotalMilliseconds,
                OutputTail = tail,
                Actor = actor,
            });
            db.SaveChanges();
            db.Touch();
            return true;
        });
        return new(at, command, passed, result.ExitCode, (long)result.Duration.TotalMilliseconds, tail, actor);
    }

    public void SetCommand(string id, string? command)
    {
        var key = PlanId.Parse(id);
        var normalized = command?.Trim();
        if (normalized is { Length: 0 }) normalized = null;
        if (normalized is not null && normalized.Contains('\n')) throw Invalid("verify command must be one line.");

        database.Write(db =>
        {
            var plan = PlanQueries.Find(db, key);
            db.Scope.Require(ProfileAccess.Work);
            if (plan.Source != PlanSource.App)
                throw Invalid($"{id} is a file plan. Declare verify: in the front matter of {plan.Path} instead.");
            db.Plans.Single(p => p.Id == key).VerifyCommand = normalized;
            db.SaveChanges();
            db.Touch();
            return true;
        });
    }

    public string? CloseWarning(string id)
    {
        var verify = plans.GetPlan(id).Verify;
        if (verify.Command is null) return null;
        if (verify.Last is null)
            return $"Closed without a verify run. The user can check it with planstash verify {id}; the MCP server never runs it.";
        if (!verify.Last.Passed)
            return verify.Last.ExitCode is { } code
                ? $"Closed, but the last verify run failed with exit code {code}."
                : "Closed, but the last verify run did not finish.";
        if (verify.Stale) return "Closed, but the plan changed after its last verify run.";
        return null;
    }

    private string RepositoryFolder(string id, long? repoId)
    {
        if (repoId is not { } repo)
            throw Invalid($"{id} has no repository folder to run its verify command in.");
        using var db = database.Open();
        return db.Repos.AsNoTracking().Where(r => r.Id == repo).Select(r => r.Path).SingleOrDefault()
            ?? throw Invalid($"{id} has no repository folder to run its verify command in.");
    }

    private static (string Program, string[] Arguments) Shell(string command) =>
        OperatingSystem.IsWindows() ? ("cmd.exe", ["/d", "/s", "/c", command]) : ("/bin/sh", ["-c", command]);

    private static PlanstashException Invalid(string message) => new("invalid_input", message);
}
