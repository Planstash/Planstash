namespace Planstash.Core.Data.Entities;

internal sealed class ProfileEntity
{
    public long Id { get; set; }
    public required string Name { get; set; }
    public required string Access { get; set; }
    public bool AllRepositories { get; set; }
    public bool IncludeUnassigned { get; set; }
    public ICollection<ProfileRepoEntity> Repos { get; } = [];
}
