using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Rescans tracked folders shortly after files in them change.</summary>
public interface IRootWatcher : IDisposable
{
    /// <summary>Raised on a worker thread after a scan triggered by a change.</summary>
    event Action<ScanReport>? Scanned;

    /// <summary>Watches the catalog's roots. Safe to call again after a root is added or reappears.</summary>
    void Sync();
}
