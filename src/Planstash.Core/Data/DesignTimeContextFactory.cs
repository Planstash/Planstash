using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Planstash.Core.Data;

/// <summary>Used by `dotnet ef` when a migration is added; never at run time.</summary>
internal sealed class DesignTimeContextFactory : IDesignTimeDbContextFactory<PlanstashDbContext>
{
    public PlanstashDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PlanstashDbContext>().UseSqlite("Data Source=design-time.db").Options);
}
