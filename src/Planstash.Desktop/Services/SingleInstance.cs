using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace Planstash.Desktop.Services;

/// <summary>One app per catalog: starting it again shows the window of the running one.</summary>
/// <remarks>The later start can pass on a plan link, which the running app opens.</remarks>
public sealed class SingleInstance : IDisposable
{
    // Longer than any plan link; more than this is not read.
    private const int LongestMessage = 64;

    private readonly FileStream _lock;
    private readonly string _pipe;
    private readonly CancellationTokenSource _stop = new();

    private SingleInstance(FileStream handle, string pipe)
    {
        _lock = handle;
        _pipe = pipe;
    }

    /// <summary>Null when another instance holds the catalog; it has then been asked to show itself and to open <paramref name="link"/>.</summary>
    public static SingleInstance? Acquire(string databasePath, string? link = null)
    {
        var path = Path.GetFullPath(databasePath);
        // Short, because a pipe is a socket file on macOS and its whole path is limited.
        var pipe = "planstash-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..12];
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            return new(new FileStream(path + ".app-lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None), pipe);
        }
        catch (IOException)
        {
            Signal(pipe, link);
            return null;
        }
    }

    /// <summary>Calls <paramref name="requested"/> with the plan to open, or null to only show the window.</summary>
    public void Listen(Action<string?> requested) => _ = Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(_pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(_stop.Token);
                var link = await ReadAsync(server);
                requested(PlanLink.TryParse(link, out var planId) ? planId : null);
            }
            catch (OperationCanceledException)
            {
            }
            catch (IOException)
            {
                await Task.Delay(1000);
            }
        }
    });

    private async Task<string> ReadAsync(PipeStream server)
    {
        // A sender that never finishes must not stop later ones.
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        patience.CancelAfter(TimeSpan.FromSeconds(2));
        var buffer = new byte[LongestMessage + 1];
        var length = 0;
        try
        {
            int read;
            while (length < buffer.Length && (read = await server.ReadAsync(buffer.AsMemory(length), patience.Token)) > 0)
                length += read;
        }
        catch (Exception e) when (e is IOException || (e is OperationCanceledException && !_stop.IsCancellationRequested))
        {
            return "";
        }
        return length > LongestMessage ? "" : Encoding.UTF8.GetString(buffer, 0, length);
    }

    private static void Signal(string pipe, string? link)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(2000);
            if (link is not null && PlanLink.TryParse(link, out _)) client.Write(Encoding.UTF8.GetBytes(link));
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _lock.Dispose();
    }
}
