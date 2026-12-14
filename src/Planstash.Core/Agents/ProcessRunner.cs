using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Planstash.Core.Abstractions;
using Planstash.Core.Models;

namespace Planstash.Core.Agents;

public sealed class ProcessRunner(TimeSpan? timeout = null) : IProcessRunner
{
    public string Run(string program, params string[] arguments)
    {
        try
        {
            var start = new ProcessStartInfo(program, arguments)
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using var process = Process.Start(start) ?? throw new IOException($"{program} did not start.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(timeout ?? TimeSpan.FromSeconds(30)))
            {
                process.Kill(entireProcessTree: true);
                throw new IOException($"{program} did not finish in time.");
            }
            if (process.ExitCode != 0)
                throw new IOException($"{error.GetAwaiter().GetResult()}{output.GetAwaiter().GetResult()}".Trim());
            return output.GetAwaiter().GetResult();
        }
        catch (Win32Exception e)
        {
            throw new IOException(e.Message, e);
        }
    }

    public ProcessResult Capture(string program, IReadOnlyList<string> arguments, string workingDirectory, TimeSpan timeout)
    {
        try
        {
            var start = new ProcessStartInfo(program)
            {
                WorkingDirectory = workingDirectory,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            var watch = Stopwatch.StartNew();
            using var process = Process.Start(start) ?? throw new IOException($"{program} did not start.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(timeout))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
                return new(null, true, $"{output.GetAwaiter().GetResult()}{error.GetAwaiter().GetResult()}", watch.Elapsed);
            }
            // Waits for the readers too, so that the output of a finished process is complete.
            var text = $"{output.GetAwaiter().GetResult()}{error.GetAwaiter().GetResult()}";
            return new(process.ExitCode, false, text, watch.Elapsed);
        }
        catch (Win32Exception e)
        {
            throw new IOException(e.Message, e);
        }
    }
}
