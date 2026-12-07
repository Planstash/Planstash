namespace Planstash.Cli.Commands;

/// <summary>One verb of the planstash command line.</summary>
internal interface ICliCommand
{
    /// <summary>Returns the process exit code; 2 means the arguments were not understood.</summary>
    Task<int> RunAsync(string[] args);
}
