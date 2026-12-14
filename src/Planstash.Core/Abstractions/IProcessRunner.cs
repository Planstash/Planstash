namespace Planstash.Core.Abstractions;

public interface IProcessRunner
{
    /// <summary>Runs a program to completion and returns what it printed; throws <see cref="IOException"/> when it fails.</summary>
    string Run(string program, params string[] arguments);
}
