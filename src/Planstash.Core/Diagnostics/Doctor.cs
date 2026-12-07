using Microsoft.Data.Sqlite;
using Planstash.Core.Abstractions;
using Planstash.Core.Configuration;
using Planstash.Core.Data.Sqlite;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Diagnostics;

/// <summary>
/// Looks over an installation without changing it: nothing is migrated, and settings are only read.
/// </summary>
public sealed class Doctor(
    string databasePath, IMcpBinaryInstaller installer, IReadOnlyList<IAgentIntegration> agents, IProcessRunner processes,
    Func<string, string> versionOf)
{
    public IReadOnlyList<DoctorCheck> Run()
    {
        var checks = new List<DoctorCheck>
        {
            new("version", CheckLevel.Ok, $"{PlanstashVersion.Line} at {Environment.ProcessPath}"),
        };
        var roots = Catalog(checks);
        Binary(checks);
        Agents(checks);
        Roots(checks, roots);
        return checks;
    }

    private List<string> Catalog(List<DoctorCheck> checks)
    {
        var roots = new List<string>();
        if (!File.Exists(databasePath))
        {
            checks.Add(new("catalog", CheckLevel.Warn, $"No catalog yet at {databasePath}.", "Add a folder in the app, or run planstash scan."));
            return roots;
        }
        try
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false,
                DefaultTimeout = 5,
            }.ToString());
            connection.Open();
            var version = connection.Scalar<long>("PRAGMA user_version");
            var health = connection.Scalar<string>("PRAGMA quick_check");
            // Takes and gives back the write lock: proves the file can be written without writing to it.
            connection.Execute("BEGIN IMMEDIATE");
            connection.Execute("ROLLBACK");

            if (health != "ok")
                checks.Add(new("catalog", CheckLevel.Fail, $"Damaged: {health}", "Restore a backup: planstash backup list."));
            else if (version > PlanstashVersion.Schema)
                checks.Add(new("catalog", CheckLevel.Fail, $"Schema {version} is newer than this build.", "Update Planstash."));
            else if (version < PlanstashVersion.Schema)
                checks.Add(new("catalog", CheckLevel.Warn, $"Schema {version}; it is upgraded when next opened."));
            else
                checks.Add(new("catalog", CheckLevel.Ok, $"{databasePath}, schema {version}, readable and writable."));

            if (version > 0 && version <= PlanstashVersion.Schema)
                roots = connection.Query("SELECT path FROM roots WHERE removed_at IS NULL", r => r.GetString(0));
        }
        catch (SqliteException e)
        {
            checks.Add(new("catalog", CheckLevel.Fail, e.Message, "Check the file's permissions, or restore a backup."));
        }
        return roots;
    }

    private void Binary(List<DoctorCheck> checks)
    {
        var path = installer.InstalledPath;
        if (!File.Exists(path))
        {
            checks.Add(new("mcp binary", CheckLevel.Warn, $"Not installed at {path}.", "Add Planstash to an agent from the app."));
            return;
        }
        try
        {
            var line = versionOf(path);
            checks.Add(line == PlanstashVersion.Line
                ? new("mcp binary", CheckLevel.Ok, $"{path}: {line}")
                : new("mcp binary", CheckLevel.Warn, $"{path} is {line}; this is {PlanstashVersion.Line}.",
                    "Run doctor --fix from the newer build, or start the app."));
        }
        catch (IOException e)
        {
            checks.Add(new("mcp binary", CheckLevel.Fail, $"{path} does not run: {e.Message}", "Run doctor --fix from the app's binary."));
        }
        if (OperatingSystem.IsMacOS() && IsQuarantined(path))
            checks.Add(new("quarantine", CheckLevel.Warn, "macOS has the binary in quarantine; agents may fail to start it.",
                $"Remove it yourself if you trust the file: xattr -d com.apple.quarantine \"{path}\""));
    }

    private bool IsQuarantined(string path)
    {
        try
        {
            processes.Run("/usr/bin/xattr", "-p", "com.apple.quarantine", path);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private void Agents(List<DoctorCheck> checks)
    {
        var connected = 0;
        foreach (var agent in agents)
        {
            var state = agent.State(installer.InstalledPath);
            if (state == AgentConnectionState.NotConnected && !agent.IsDetected()) continue;
            connected += state == AgentConnectionState.Connected ? 1 : 0;
            checks.Add(state switch
            {
                AgentConnectionState.Connected => new(agent.Name, CheckLevel.Ok, "Planstash is added."),
                AgentConnectionState.NotConnected => new(agent.Name, CheckLevel.Ok, "Installed, Planstash not added."),
                AgentConnectionState.OtherCommand =>
                    new(agent.Name, CheckLevel.Warn, "Added with a different command.", "Settings > Agents > Update."),
                _ => new(agent.Name, CheckLevel.Warn, $"{agent.ConfigPath} could not be read safely.", "Check the file by hand."),
            });
        }
        if (connected == 0)
            checks.Add(new("agents", CheckLevel.Warn, "No agent uses Planstash.", "Settings > Agents in the app."));
    }

    private static void Roots(List<DoctorCheck> checks, List<string> roots)
    {
        foreach (var root in roots)
        {
            try
            {
                using var entries = Directory.EnumerateFileSystemEntries(root).GetEnumerator();
                entries.MoveNext();
                checks.Add(new("folder", CheckLevel.Ok, root));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlanstashException)
            {
                checks.Add(new("folder", CheckLevel.Fail, $"{root}: {e.Message}",
                    "Check the folder and, on macOS, Files and Folders permission for the app that starts Planstash."));
            }
        }
    }
}
