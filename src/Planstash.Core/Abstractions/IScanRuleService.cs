using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Per repository tracking choices. They apply from the next scan.</summary>
public interface IScanRuleService
{
    RepoRules RulesFor(string repositoryPath);

    void Save(string repositoryPath, RepoRules rules);
}
