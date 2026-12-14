namespace Planstash.Core.Models;

/// <summary>Which decisions a list shows. Superseded ones are hidden unless asked for.</summary>
public enum DecisionFilter
{
    Active,
    Superseded,
    All,
}
