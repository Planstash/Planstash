using Planstash.Core.Abstractions;
using Planstash.Core.Models;

namespace Planstash.Core.Scanning;

/// <summary>
/// Rescans a tracked folder shortly after files in it change. Events are only a hint: the scan
/// compares the disk, so a missed or duplicated event cannot corrupt the catalog.
/// </summary>
internal sealed class RootWatcher : IRootWatcher
{
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(700);
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(4);

    private readonly IScanService _scans;
    private readonly IRepositoryService _repositories;
    private readonly Dictionary<string, Watched> _watched = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private bool _disposed;

    public RootWatcher(IScanService scans, IRepositoryService repositories)
    {
        _scans = scans;
        _repositories = repositories;
    }

    public event Action<ScanReport>? Scanned;

    private sealed class Watched(FileSystemWatcher watcher, Timer timer) : IDisposable
    {
        public FileSystemWatcher Watcher { get; } = watcher;
        public Timer Timer { get; } = timer;
        public int Retries { get; set; }
        public DateTime? ScanBy { get; set; }

        public void Dispose()
        {
            Watcher.Dispose();
            Timer.Dispose();
        }
    }

    public void Sync()
    {
        var roots = _repositories.Roots();
        lock (_gate)
        {
            if (_disposed) return;
            foreach (var path in _watched.Keys.Where(p => !roots.Contains(p) || !Directory.Exists(p)).ToList())
            {
                _watched[path].Dispose();
                _watched.Remove(path);
            }
            foreach (var path in roots.Where(p => !_watched.ContainsKey(p) && Directory.Exists(p)))
                Start(path);
        }
    }

    private void Start(string root)
    {
        FileSystemWatcher? watcher = null;
        var timer = new Timer(_ => Scan(root));
        try
        {
            watcher = new FileSystemWatcher(root)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 64 * 1024,
            };
            void Changed(object _, FileSystemEventArgs e)
            {
                if (IsRelevant(e.Name) || e is RenamedEventArgs renamed && IsRelevant(renamed.OldName)) Schedule(root, Quiet);
            }
            watcher.Created += Changed;
            watcher.Changed += Changed;
            watcher.Deleted += Changed;
            watcher.Renamed += Changed;
            // Lost events (buffer overflow, unmounted disk) are covered by a full rescan.
            watcher.Error += (_, _) => Schedule(root, Quiet);
            _watched[root] = new(watcher, timer);
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Manual and on-focus scans still work and report why the folder cannot be read.
            _watched.Remove(root);
            watcher?.Dispose();
            timer.Dispose();
        }
    }

    /// <summary>Markdown files and folders matter; build output and Git internals do not.</summary>
    internal static bool IsRelevant(string? name)
    {
        if (string.IsNullOrEmpty(name)) return true;
        var parts = name.Split('/', '\\');
        if (parts.Any(PlanCandidateRules.IsSkippedDirectory)) return false;
        var extension = Path.GetExtension(parts[^1]);
        return extension.Length == 0 || extension.Equals(".md", StringComparison.OrdinalIgnoreCase);
    }

    private void Schedule(string root, TimeSpan delay)
    {
        lock (_gate)
        {
            if (!_watched.TryGetValue(root, out var watched)) return;
            var now = DateTime.UtcNow;
            var left = (watched.ScanBy ??= now + LongestWait) - now;
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            watched.Timer.Change(left < delay ? left : delay, Timeout.InfiniteTimeSpan);
        }
    }

    private void Scan(string root)
    {
        lock (_gate)
            if (_watched.TryGetValue(root, out var due)) due.ScanBy = null;
        ScanReport report;
        try
        {
            report = _scans.Rescan(root);
        }
        catch (Exception e)
        {
            report = new(root, false, 0, 0, 0, 0, 0, 0, [e.Message]);
        }

        // Another process may hold the scan lease; try again so this change is not left behind.
        var again = false;
        lock (_gate)
        {
            if (_disposed || !_watched.TryGetValue(root, out var watched)) return;
            watched.Retries = report.Completed ? 0 : watched.Retries + 1;
            again = !report.Completed && watched.Retries <= 3;
        }
        if (again) Schedule(root, Retry);
        Scanned?.Invoke(report);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (var watched in _watched.Values) watched.Dispose();
            _watched.Clear();
        }
    }
}
