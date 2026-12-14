using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

public interface IProcessRunner
{
    /// <summary>Runs a program to completion and returns what it printed; throws <see cref="IOException"/> when it fails.</summary>
    string Run(string program, params string[] arguments);

    /// <summary>
    /// Runs a program in <paramref name="workingDirectory"/> and reports how it ended, whatever its exit code. It is
    /// killed after <paramref name="timeout"/>. Throws <see cref="IOException"/> only when it cannot start.
    /// </summary>
    ProcessResult Capture(string program, IReadOnlyList<string> arguments, string workingDirectory, TimeSpan timeout);
}
