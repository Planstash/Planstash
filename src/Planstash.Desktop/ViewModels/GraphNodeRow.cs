using Planstash.Core.Models;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed record GraphNodeRow(GraphNode Node, double X, double Y, bool IsTopBlocker)
{
    public string Id => Node.Plan.Id;
    public string Title => Node.Plan.Title;
    public string Status => Node.Plan.Status;
    public string StatusText => Localizer.Status(Status);
    public string? Repository => Node.Plan.Repo;
    public bool IsOutside => !Node.InScope;
    public string? BlocksText => Node.Blocks > 0 ? Localizer.Format(Strings.GraphBlocks, Node.Blocks) : null;
    public string Description => string.Join(" · ", new[] { Id, Title, Repository, StatusText, BlocksText }.OfType<string>());
}
