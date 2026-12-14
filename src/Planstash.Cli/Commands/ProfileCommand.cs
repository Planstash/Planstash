using Planstash.Core.Abstractions;
using Planstash.Core.Models;

namespace Planstash.Cli.Commands;

internal sealed class ProfileCommand(IProfileService profiles, IRepositoryService repositories) : ICliCommand
{
    public Task<int> RunAsync(string[] args) => Task.FromResult(args switch
    {
        ["list"] => List(),
        ["set", var name, .. var options] => Set(name, options),
        ["delete", var name] => Done(() => profiles.Delete(name)),
        ["default", var name] => Done(() => profiles.SetDefault(name == "none" ? null : name)),
        _ => 2,
    });

    private int List()
    {
        var fallback = profiles.DefaultName();
        foreach (var profile in profiles.List())
        {
            var scope = profile.AllRepositories ? "all repositories"
                : string.Join(", ", profile.Repositories.Concat(profile.IncludeUnassigned ? ["no repository"] : []));
            var mark = string.Equals(profile.Name, fallback, StringComparison.OrdinalIgnoreCase) ? " (default)" : "";
            Console.WriteLine($"{profile.Name}{mark}  {profile.Access}  {(scope.Length == 0 ? "nothing" : scope)}");
        }
        return 0;
    }

    private int Set(string name, string[] options)
    {
        string? access = null;
        var all = false;
        var unassigned = false;
        var paths = new List<string>();
        for (var i = 0; i < options.Length; i++)
        {
            if (options[i] == "--all-repos") all = true;
            else if (options[i] == "--unassigned") unassigned = true;
            else if (options[i] == "--access" && i + 1 < options.Length) access = options[++i];
            else if (options[i] == "--repo" && i + 1 < options.Length)
                paths.Add(repositories.FindRepository(Path.GetFullPath(options[++i])).Path);
            else return 2;
        }
        if (access is null) return 2;
        return Done(() => profiles.Save(new(name, access, all, unassigned, paths)));
    }

    private static int Done(Action change)
    {
        change();
        return 0;
    }
}
