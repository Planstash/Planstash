using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Planstash.Core.Abstractions;
using Planstash.Core.DependencyInjection;

namespace Planstash.Tests;

/// <summary>The core services over a throwaway database, composed the same way the apps compose them.</summary>
internal sealed class TestCatalog : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly string _databasePath;

    public TestCatalog(string databasePath, TimeProvider? clock = null, IProcessRunner? processes = null)
    {
        _databasePath = databasePath;
        var services = new ServiceCollection();
        if (clock is not null) services.AddSingleton(clock);
        if (processes is not null) services.AddSingleton(processes);
        _services = services.AddPlanstashCore(databasePath).BuildServiceProvider();
    }

    public IStandupService Standup => _services.GetRequiredService<IStandupService>();

    public IProfileService Profiles => _services.GetRequiredService<IProfileService>();

    public IClaimService Claims => _services.GetRequiredService<IClaimService>();

    public IDecisionService Decisions => _services.GetRequiredService<IDecisionService>();

    public IActivityService Activity => _services.GetRequiredService<IActivityService>();

    public IAgentScorecard Scorecard => _services.GetRequiredService<IAgentScorecard>();

    public IBackupService Backups => _services.GetRequiredService<IBackupService>();

    /// <summary>Moves every claim's end into the past, instead of waiting for it.</summary>
    public void ExpireClaims()
    {
        using var connection = new SqliteConnection($"Data Source={_databasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE plan_claims SET expires_at = '2000-01-01T00:00:00.0000000Z'";
        command.ExecuteNonQuery();
    }

    public ICommitService Commits => _services.GetRequiredService<ICommitService>();

    public IResumeService Resume => _services.GetRequiredService<IResumeService>();

    /// <summary>Dates every claim's start that many days back, so that claim-to-close times can be measured.</summary>
    public void AgeClaimLog(int days)
    {
        using var connection = new SqliteConnection($"Data Source={_databasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE claim_log SET at = $at";
        command.Parameters.AddWithValue("$at", DateTime.UtcNow.AddDays(-days).ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    public IChangedFiles Changes => _services.GetRequiredService<IChangedFiles>();

    public IConflictService Conflicts => _services.GetRequiredService<IConflictService>();

    public IQuestionService Questions => _services.GetRequiredService<IQuestionService>();

    /// <summary>Dates every status change that many days back, instead of waiting.</summary>
    public void AgeHistory(int days)
    {
        using var connection = new SqliteConnection($"Data Source={_databasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE events SET at = $at";
        command.Parameters.AddWithValue("$at", DateTime.UtcNow.AddDays(-days).ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    public IPlanService Plans => _services.GetRequiredService<IPlanService>();

    public IStalenessService Staleness => _services.GetRequiredService<IStalenessService>();

    public IRepositoryService Repositories => _services.GetRequiredService<IRepositoryService>();

    public IAccessLog Accesses => _services.GetRequiredService<IAccessLog>();

    public IRelationService Relations => _services.GetRequiredService<IRelationService>();

    public ISplitService Splits => _services.GetRequiredService<ISplitService>();

    public IScanRuleService Rules => _services.GetRequiredService<IScanRuleService>();

    public IScanService Scans => _services.GetRequiredService<IScanService>();

    public IVerifyService Verify => _services.GetRequiredService<IVerifyService>();

    public IRootWatcher CreateWatcher() => _services.GetRequiredService<IRootWatcher>();

    public void Dispose() => _services.Dispose();
}
