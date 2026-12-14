using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Planstash.Core.Abstractions;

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
}
