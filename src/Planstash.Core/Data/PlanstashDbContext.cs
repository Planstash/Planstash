using Microsoft.EntityFrameworkCore;
using Planstash.Core.Data.Entities;

namespace Planstash.Core.Data;

/// <summary>The catalog's model. Tables and columns are snake_case.</summary>
internal sealed class PlanstashDbContext(DbContextOptions<PlanstashDbContext> options) : DbContext(options)
{
    public const string ChangeSequence = "change_seq";

    public const string ArchiveDays = "archive_days";
    public AccessScope Scope { get; set; } = AccessScope.Everything;

    public DbSet<RootEntity> Roots => Set<RootEntity>();
    public DbSet<RepoEntity> Repos => Set<RepoEntity>();
    public DbSet<PlanEntity> Plans => Set<PlanEntity>();
    public DbSet<EventEntity> Events => Set<EventEntity>();
    public DbSet<VersionEntity> Versions => Set<VersionEntity>();
    public DbSet<AccessEntity> Accesses => Set<AccessEntity>();
    public DbSet<ClaimEntity> Claims => Set<ClaimEntity>();
    public DbSet<ClaimLogEntity> ClaimLog => Set<ClaimLogEntity>();
    public DbSet<NoteEntity> Notes => Set<NoteEntity>();
    public DbSet<LinkEntity> Links => Set<LinkEntity>();
    public DbSet<GroupEntity> Groups => Set<GroupEntity>();
    public DbSet<TagEntity> Tags => Set<TagEntity>();
    public DbSet<ScanLeaseEntity> ScanLeases => Set<ScanLeaseEntity>();
    public DbSet<MetaEntity> Meta => Set<MetaEntity>();
    public DbSet<RepoRuleEntity> RepoRules => Set<RepoRuleEntity>();
    public DbSet<ProfileEntity> Profiles => Set<ProfileEntity>();
    public DbSet<QuestionEntity> Questions => Set<QuestionEntity>();
    public DbSet<VerifyRunEntity> VerifyRuns => Set<VerifyRunEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RootEntity>(e =>
        {
            e.ToTable("roots");
            e.HasIndex(x => x.Path).IsUnique();
        });
        modelBuilder.Entity<RepoEntity>(e =>
        {
            e.ToTable("repos");
            e.HasIndex(x => x.Path).IsUnique();
            e.HasOne(x => x.Root).WithMany().HasForeignKey(x => x.RootId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<PlanEntity>(e =>
        {
            e.ToTable("plans");
            e.Property(x => x.Availability).HasDefaultValue("ok").HasSentinel("ok");
            e.Property(x => x.Revision).HasDefaultValue(1L).HasSentinel(1L);
            e.Property(x => x.Priority).HasDefaultValue("normal").HasSentinel("normal");
            e.Property(x => x.TasksDone).HasDefaultValue(0);
            e.Property(x => x.TasksTotal).HasDefaultValue(0);
            e.HasIndex(x => x.RequestId).IsUnique();
            e.HasIndex(x => new { x.RepoId, x.RelPath }, "plans_file").IsUnique().HasFilter("source = 'file'");
            e.HasOne(x => x.Repo).WithMany().HasForeignKey(x => x.RepoId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Group).WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Claim).WithOne().HasForeignKey<ClaimEntity>(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Notes).WithOne(x => x.Plan).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Tags).WithOne().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Dependencies).WithOne().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<EventEntity>(e =>
        {
            e.ToTable("events");
            e.HasOne(x => x.Plan).WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<VersionEntity>(e =>
        {
            e.ToTable("plan_versions");
            e.HasOne(x => x.Plan).WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.PlanId, x.Id }, "plan_versions_plan");
        });
        modelBuilder.Entity<AccessEntity>(e =>
        {
            e.ToTable("accesses");
            e.HasOne(x => x.Plan).WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.PlanId, x.Id }, "accesses_plan");
        });
        modelBuilder.Entity<ClaimEntity>(e =>
        {
            e.ToTable("plan_claims");
            e.HasKey(x => x.PlanId);
            e.Property(x => x.PlanId).ValueGeneratedNever();
        });
        modelBuilder.Entity<ClaimLogEntity>(e =>
        {
            e.ToTable("claim_log");
            e.HasOne(x => x.Plan).WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<NoteEntity>(e =>
        {
            e.ToTable("plan_notes");
            e.HasIndex(x => new { x.PlanId, x.Id }, "plan_notes_plan");
        });
        modelBuilder.Entity<LinkEntity>(e =>
        {
            e.ToTable("plan_links");
            e.HasKey(x => new { x.PlanId, x.DependsOnId });
            e.HasOne(x => x.DependsOn).WithMany().HasForeignKey(x => x.DependsOnId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<GroupEntity>(e =>
        {
            e.ToTable("plan_groups");
            e.Property(x => x.Name).UseCollation("NOCASE");
            e.HasIndex(x => x.Name).IsUnique();
        });
        modelBuilder.Entity<TagEntity>(e =>
        {
            e.ToTable("plan_tags");
            e.HasKey(x => new { x.PlanId, x.Name });
        });
        modelBuilder.Entity<ScanLeaseEntity>(e =>
        {
            e.ToTable("scan_lease");
            e.HasKey(x => x.RootId);
            e.Property(x => x.RootId).ValueGeneratedNever();
        });
        modelBuilder.Entity<MetaEntity>(e =>
        {
            e.ToTable("meta");
            e.HasKey(x => x.Key);
            e.HasData(new MetaEntity { Key = ChangeSequence, Value = 0 });
        });
        modelBuilder.Entity<RepoRuleEntity>(e =>
        {
            e.ToTable("repo_rules");
            e.HasKey(x => new { x.RepoPath, x.Kind, x.Pattern });
        });

        modelBuilder.Entity<ProfileEntity>(e =>
        {
            e.ToTable("profiles");
            e.Property(x => x.Name).UseCollation("NOCASE");
            e.HasIndex(x => x.Name).IsUnique();
            e.HasMany(x => x.Repos).WithOne().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<QuestionEntity>(e =>
        {
            e.ToTable("plan_questions");
            e.HasOne(x => x.Plan).WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.PlanId, x.Id }, "plan_questions_plan");
        });
        modelBuilder.Entity<VerifyRunEntity>(e =>
        {
            e.ToTable("verify_runs");
            e.HasOne(x => x.Plan).WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.PlanId, x.Id }, "verify_runs_plan");
        });
        modelBuilder.Entity<ProfileRepoEntity>(e =>
        {
            e.ToTable("profile_repos");
            e.HasKey(x => new { x.ProfileId, x.RepoPath });
        });

        // Columns are snake_case.
        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
            property.SetColumnName(SnakeCase(property.Name));
    }

    private static string SnakeCase(string name) =>
        string.Concat(name.Select((c, i) => char.IsUpper(c) ? (i > 0 ? "_" : "") + char.ToLowerInvariant(c) : c.ToString()));
}
