using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace Planstash.Desktop.Services;

/// <summary>One app per catalog: starting it again shows the window of the running one.</summary>
public sealed class SingleInstance : IDisposable
{
    private readonly FileStream _lock;
    private readonly string _pipe;
    private readonly CancellationTokenSource _stop = new();

    private SingleInstance(FileStream handle, string pipe)
    {
        _lock = handle;
        _pipe = pipe;
    }

    /// <summary>Null when another instance holds the catalog; it has then been asked to show itself.</summary>
    public static SingleInstance? Acquire(string databasePath)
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
            Signal(pipe);
            return null;
        }
    }

    public void Listen(Action requested) => _ = Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(_pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(_stop.Token);
                requested();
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

    private static void Signal(string pipe)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(2000);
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
