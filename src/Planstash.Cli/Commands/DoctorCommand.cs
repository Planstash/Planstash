using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Planstash.Core.Agents;
using Planstash.Core.Configuration;
using Planstash.Core.Diagnostics;
using Planstash.Core.Models;
using Planstash.Core.Updates;

namespace Planstash.Cli.Commands;

/// <summary>Exit code 0: fine (warnings allowed), 1: something failed, 2: arguments not understood.</summary>
internal static class DoctorCommand
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter() },
    };

    public static int Run(string[] args)
    {
        if (args.Except(["--fix", "--json", "--online"]).Any())
        {
            Console.Error.WriteLine("planstash doctor [--fix] [--online] [--json]");
            return 2;
        }

        var processes = new ProcessRunner();
        // The running program is the source for --fix when it is the planstash binary itself.
        var self = Environment.ProcessPath is { } path
            && Path.GetFileNameWithoutExtension(path).Equals("planstash", StringComparison.OrdinalIgnoreCase)
                ? path
                : "";
        var installer = new McpBinaryInstaller(self, PlanstashPaths.InstalledBinary());
        // --fix touches only the installed binary: never agent settings, the catalog or quarantine flags.
        if (args.Contains("--fix") && self.Length > 0) installer.RefreshIfInstalled();

        var checks = new Doctor(PlanstashPaths.DefaultDatabasePath(), installer,
            AgentCatalog.Create(AgentLocations.Current(), processes), processes, VersionOf).Run().ToList();
        // The only check that leaves this computer, so it is asked for explicitly.
        if (args.Contains("--online"))
        {
            var update = GitHubUpdateChecker.Create().CheckAsync(includePrereleases: false).GetAwaiter().GetResult();
            checks.Add(update is null
                ? new("update", CheckLevel.Ok, "No newer release found.")
                : new("update", CheckLevel.Warn, $"Planstash {update.Version} is available.", update.Url));
        }
        if (args.Contains("--json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(checks, Json));
        }
        else
        {
            foreach (var check in checks)
            {
                Console.WriteLine($"{check.Level.ToString().ToUpperInvariant(),-4}  {check.Name}: {check.Detail}");
                if (check.Suggestion is not null) Console.WriteLine($"      {check.Suggestion}");
            }
        }
        return checks.Any(c => c.Level == CheckLevel.Fail) ? 1 : 0;
    }

    private static string VersionOf(string binary)
    {
        try
        {
            var start = new ProcessStartInfo(binary, ["--version"]) { RedirectStandardOutput = true, RedirectStandardError = true };
            using var process = Process.Start(start) ?? throw new IOException("It did not start.");
            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromSeconds(15)))
            {
                process.Kill(entireProcessTree: true);
                throw new IOException("It did not answer in time.");
            }
            return process.ExitCode == 0 ? output.GetAwaiter().GetResult().Trim() : throw new IOException($"Exit code {process.ExitCode}.");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new IOException(e.Message, e);
        }
    }
}
