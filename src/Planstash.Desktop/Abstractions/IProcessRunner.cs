namespace Planstash.Desktop.Abstractions;

public interface IProcessRunner
{
    /// <summary>Runs a program to completion; throws <see cref="IOException"/> when it fails.</summary>
    void Run(string program, params string[] arguments);
}
