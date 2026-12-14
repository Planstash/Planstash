using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

public interface IProfileService
{
    IReadOnlyList<Profile> List();

    /// <summary>Adds the profile, or replaces the one with the same name.</summary>
    void Save(Profile profile);

    void Delete(string name);

    /// <summary>The profile of connections that name none; null leaves them unrestricted.</summary>
    string? DefaultName();

    void SetDefault(string? name);

    /// <summary>The profile that limits this process, or null when nothing does.</summary>
    string? Current();
}
