using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>
/// The definition of done: a plan's verify command, run in its repository folder by the user, never by an agent
/// through MCP.
/// </summary>
public interface IVerifyService
{
    /// <summary>
    /// Runs the plan's verify command with a timeout and records the result. With <paramref name="confirmed"/>, nothing
    /// runs unless it is still the plan's command.
    /// </summary>
    VerifyRun Run(string id, string actor = "user", string? confirmed = null);

    /// <summary>
    /// Sets or clears the verify command stored on a plan saved in Planstash. File plans declare theirs in the
    /// front matter of the file.
    /// </summary>
    void SetCommand(string id, string? command);

    /// <summary>
    /// What to tell an agent that closed the plan when its verify run is missing, failed or older than the last
    /// change. Null when the plan declares no command or the last run passed.
    /// </summary>
    string? CloseWarning(string id);
}
