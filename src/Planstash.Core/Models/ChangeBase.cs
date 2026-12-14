namespace Planstash.Core.Models;

/// <summary>Which earlier text a diff starts from.</summary>
public enum ChangeBase
{
    AgentRead,
    PreviousVersion,
    OldestKept,
}
