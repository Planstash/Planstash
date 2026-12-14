using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Planstash.Core.Abstractions;
using Planstash.Core.Agents;
using Planstash.Core.Configuration;
using Planstash.Core.Data;
using Planstash.Core.Models;
using Planstash.Core.Scanning;
using Planstash.Core.Services;

namespace Planstash.Core.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers the catalog services over one SQLite file.</summary>
    public static IServiceCollection AddPlanstashCore(this IServiceCollection services, string? databasePath = null)
    {
        // A clock registered before this call, as tests do, is kept.
        services.TryAddSingleton(TimeProvider.System);
        return services
            .AddSingleton(provider => new CatalogDatabase(
                databasePath ?? PlanstashPaths.DefaultDatabasePath(), provider.GetService<AgentSession>()))
            .AddSingleton<IProfileService>(provider => new ProfileService(
                provider.GetRequiredService<CatalogDatabase>(), provider.GetService<AgentSession>()))
            .AddSingleton<IPlanService, PlanService>()
            .AddSingleton<IRepositoryService, RepositoryService>()
            .AddSingleton<IAccessLog, AccessLog>()
            .AddSingleton<IClaimService, ClaimService>()
            .AddSingleton<IDecisionService, DecisionService>()
            .AddSingleton<IQuestionService, QuestionService>()
            .AddSingleton<IActivityService, ActivityService>()
            .AddSingleton<IAgentScorecard, AgentScorecardService>()
            .AddSingleton<IStandupService, StandupService>()
            .AddSingleton<ICommitService>(provider => new CommitService(
                provider.GetRequiredService<CatalogDatabase>(), new ProcessRunner(TimeSpan.FromSeconds(5))))
            .AddSingleton<IResumeService, ResumeService>()
            .AddSingleton<IStalenessService>(provider => new StalenessService(
                provider.GetRequiredService<CatalogDatabase>(), new ProcessRunner(TimeSpan.FromSeconds(5))))
            .AddSingleton<IChangedFiles>(provider => new ChangedFiles(
                provider.GetRequiredService<CatalogDatabase>(), new ProcessRunner(TimeSpan.FromSeconds(5))))
            .AddSingleton<IConflictService, ConflictService>()
            .AddSingleton<IBackupService, BackupService>()
            .AddSingleton<IScanService, ScanService>()
            .AddSingleton<IScanRuleService, ScanRuleService>()
            .AddSingleton<IRelationService, RelationService>()
            .AddSingleton<ISplitService, SplitService>()
            .AddSingleton<IVerifyService>(provider => new VerifyService(
                provider.GetRequiredService<CatalogDatabase>(), provider.GetService<IProcessRunner>() ?? new ProcessRunner(),
                provider.GetRequiredService<IPlanService>()))
            .AddTransient<IRootWatcher, RootWatcher>();
    }
}
