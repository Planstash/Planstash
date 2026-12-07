using Microsoft.Extensions.DependencyInjection;
using Planstash.Core.Abstractions;
using Planstash.Core.DependencyInjection;

namespace Planstash.Tests;

/// <summary>The core services over a throwaway database, composed the same way the apps compose them.</summary>
internal sealed class TestCatalog : IDisposable
{
    private readonly ServiceProvider _services;

    public TestCatalog(string databasePath) =>
        _services = new ServiceCollection().AddPlanstashCore(databasePath).BuildServiceProvider();

    public IPlanService Plans => _services.GetRequiredService<IPlanService>();

    public IRepositoryService Repositories => _services.GetRequiredService<IRepositoryService>();

    public IAccessLog Accesses => _services.GetRequiredService<IAccessLog>();

    public IScanService Scans => _services.GetRequiredService<IScanService>();

    public IRootWatcher CreateWatcher() => _services.GetRequiredService<IRootWatcher>();

    public void Dispose() => _services.Dispose();
}
