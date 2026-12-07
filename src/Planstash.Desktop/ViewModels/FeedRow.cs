using Planstash.Core.Models;

namespace Planstash.Desktop.ViewModels;

public sealed record FeedRow(string PlanId, string Time, string What, string Plan, bool CanOpen, string Kind, string? Day)
{
    public bool IsStatus => Kind == ActivityKind.Status;

    public bool IsNote => Kind == ActivityKind.Note;

    public bool IsClaim => Kind == ActivityKind.Claim;
}
