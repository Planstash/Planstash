using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Planstash.Core.Abstractions;
using Planstash.Core.Models;

namespace Planstash.Core.Agents;

public sealed class ProcessRunner(TimeSpan? timeout = null) : IProcessRunner
{
    private static readonly TimeSpan OutputGrace = TimeSpan.FromSeconds(2);

    public string Run(string program, params string[] arguments)
    {
        var (exitCode, output, error, _) = Execute(new ProcessStartInfo(program, arguments), timeout ?? TimeSpan.FromSeconds(30));
        if (exitCode is null) throw new IOException($"{program} did not finish in time.");
        return exitCode == 0 ? output : throw new IOException($"{error}{output}".Trim());
    }

    public ProcessResult Capture(string program, IReadOnlyList<string> arguments, string workingDirectory, TimeSpan timeout)
    {
        var (exitCode, output, error, duration) =
            Execute(new ProcessStartInfo(program, arguments) { WorkingDirectory = workingDirectory }, timeout);
        return new(exitCode, exitCode is null, $"{output}{error}", duration);
    }

    private static (int? ExitCode, string Output, string Error, TimeSpan Duration) Execute(ProcessStartInfo start, TimeSpan limit)
    {
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.StandardOutputEncoding = Encoding.UTF8;
        start.StandardErrorEncoding = Encoding.UTF8;
        try
        {
            var watch = Stopwatch.StartNew();
            using var process = Process.Start(start) ?? throw new IOException($"{start.FileName} did not start.");
            process.StandardInput.Close();
            var output = new Collected(process.StandardOutput);
            var error = new Collected(process.StandardError);
            var finished = process.WaitForExit(limit);
            if (!finished)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
            Task.WaitAll([output.Completion, error.Completion], OutputGrace);
            return (finished ? process.ExitCode : null, output.Text, error.Text, watch.Elapsed);
        }
        catch (Win32Exception e)
        {
            throw new IOException(e.Message, e);
        }
    }

    private sealed class Collected
    {
        private readonly StringBuilder _text = new();

        public Collected(StreamReader reader) => Completion = ReadAsync(reader);

        public Task Completion { get; }

        public string Text
        {
            get
            {
                lock (_text) return _text.ToString();
            }
        }

        private async Task ReadAsync(StreamReader reader)
        {
            var buffer = new char[4096];
            try
            {
                int read;
                while ((read = await reader.ReadAsync(buffer).ConfigureAwait(false)) > 0)
                    lock (_text) _text.Append(buffer, 0, read);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException)
            {
            }
        }
    }
}
