using CommunityToolkit.Mvvm.ComponentModel;
using Planstash.Core.Abstractions;
using Planstash.Core.Models;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

/// <summary>The dependencies of a group or repository, laid out left to right. Nothing here changes a plan.</summary>
public sealed partial class GraphViewModel(IRelationService relations, IRepositoryService repositories) : ObservableObject
{
    public const double NodeWidth = 220;
    public const double NodeHeight = 76;
    private const double ColumnGap = 64;
    private const double RowGap = 16;
    private const double Margin = 20;

    private bool _loading;

    /// <summary>Raised when nodes and lines have been replaced.</summary>
    public event Action? Drawn;

    [ObservableProperty] public partial IReadOnlyList<GraphScope> Scopes { get; set; } = [];
    [ObservableProperty] public partial GraphScope? SelectedScope { get; set; }
    [ObservableProperty] public partial IReadOnlyList<GraphNodeRow> Nodes { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<GraphLine> Lines { get; set; } = [];
    [ObservableProperty] public partial double Width { get; set; }
    [ObservableProperty] public partial double Height { get; set; }
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial string? UnlinkedText { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial string Message { get; set; } = "";

    partial void OnSelectedScopeChanged(GraphScope? value)
    {
        if (!_loading && value is not null) Try(Draw);
    }

    /// <summary>Reads the catalog again, keeping the chosen scope.</summary>
    public void Refresh() => Show(SelectedScope?.Group, SelectedScope?.RepoId);

    /// <summary>Draws a group or a repository; with neither, every plan.</summary>
    public void Show(string? group, long? repoId) => Try(() =>
    {
        _loading = true;
        try
        {
            var repos = repositories.ListRepositories();
            var duplicates = repos.GroupBy(r => r.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
            Scopes =
            [
                new(Strings.AllPlans, null, null),
                .. relations.ListGroups().Select(g => new GraphScope($"{Strings.GroupLabel}: {g.Name}", g.Name, null)),
                .. repos.Select(r => new GraphScope(duplicates.Contains(r.Name) ? $"{r.Name} ({r.Path})" : r.Name, null, r.Id)),
            ];
            SelectedScope = Scopes.FirstOrDefault(s => s.RepoId == repoId && string.Equals(s.Group, group, StringComparison.OrdinalIgnoreCase))
                ?? Scopes[0];
        }
        finally
        {
            _loading = false;
        }
        Draw();
    });

    private void Draw()
    {
        var graph = relations.Graph(SelectedScope?.Group, SelectedScope?.RepoId);
        var most = graph.Nodes.Count == 0 ? 0 : graph.Nodes.Max(n => n.Blocks);
        var top = graph.Nodes.Where(n => most > 0 && n.Blocks == most).Select(n => n.Plan.Id).ToHashSet();
        var finished = graph.Nodes.Where(n => n.Plan.Status is PlanStatus.Closed or PlanStatus.Cancelled)
            .Select(n => n.Plan.Id).ToHashSet();

        var (places, routes) = Layout(graph);
        Nodes = graph.Nodes.Select(n => new GraphNodeRow(n, places[n.Plan.Id].X, places[n.Plan.Id].Y, top.Contains(n.Plan.Id))).ToList();
        Lines = graph.Edges.Zip(routes, (e, points) => new GraphLine(points, top.Contains(e.From), finished.Contains(e.From))).ToList();
        Width = Nodes.Count == 0 ? 0 : Nodes.Max(n => n.X) + NodeWidth + Margin;
        Height = Nodes.Count == 0 ? 0 : Nodes.Max(n => n.Y) + NodeHeight + Margin;
        IsEmpty = Nodes.Count == 0;
        Summary = IsEmpty ? ""
            : most == 0 ? Strings.GraphNothingBlocks
            : Localizer.Format(Strings.GraphBlocksMost, most, string.Join(", ", Nodes.Where(n => n.IsTopBlocker).Select(n => n.Id)));
        UnlinkedText = graph.Unlinked > 0 ? Localizer.Format(Strings.GraphUnlinked, graph.Unlinked) : null;
        Message = "";
        Drawn?.Invoke();
    }

    // A plan sits one column right of the last one it waits for. A dependency that skips columns gets
    // an empty slot in each of them, so that its line never runs behind another plan.
    private static (Dictionary<string, (double X, double Y)> Places, List<IReadOnlyList<(double X, double Y)>> Routes) Layout(
        DependencyGraph graph)
    {
        var waiting = graph.Edges.ToLookup(e => e.From, e => e.To);
        var open = graph.Nodes.ToDictionary(n => n.Plan.Id, _ => 0);
        foreach (var edge in graph.Edges) open[edge.To]++;
        var column = graph.Nodes.ToDictionary(n => n.Plan.Id, _ => 0);
        var ready = new Queue<string>(graph.Nodes.Select(n => n.Plan.Id).Where(id => open[id] == 0));
        while (ready.TryDequeue(out var id))
            foreach (var next in waiting[id])
            {
                column[next] = Math.Max(column[next], column[id] + 1);
                if (--open[next] == 0) ready.Enqueue(next);
            }

        var columns = new List<List<string>>();
        var before = new Dictionary<string, List<string>>();
        void Put(string key, int at)
        {
            while (columns.Count <= at) columns.Add([]);
            columns[at].Add(key);
            before[key] = [];
        }
        foreach (var node in graph.Nodes.OrderByDescending(n => n.Blocks)) Put(node.Plan.Id, column[node.Plan.Id]);

        var chains = graph.Edges.Select((edge, index) =>
        {
            var chain = new List<string> { edge.From };
            for (var at = column[edge.From] + 1; at < column[edge.To]; at++)
            {
                var slot = $"{index}/{at}";
                Put(slot, at);
                chain.Add(slot);
            }
            chain.Add(edge.To);
            for (var i = 1; i < chain.Count; i++) before[chain[i]].Add(chain[i - 1]);
            return chain;
        }).ToList();

        var row = new Dictionary<string, int>();
        var places = new Dictionary<string, (double X, double Y)>();
        for (var x = 0; x < columns.Count; x++)
        {
            // Plans follow the order of what they wait for, which keeps most lines from crossing.
            var ordered = x == 0 ? columns[x] : columns[x].OrderBy(k => before[k].Select(b => row[b]).DefaultIfEmpty().Average()).ToList();
            for (var y = 0; y < ordered.Count; y++)
            {
                row[ordered[y]] = y;
                places[ordered[y]] = (Margin + x * (NodeWidth + ColumnGap), Margin + y * (NodeHeight + RowGap));
            }
        }

        var routes = chains.Select(chain =>
        {
            var points = new List<(double X, double Y)>();
            foreach (var key in chain)
            {
                var (x, y) = places[key];
                if (key != chain[0]) points.Add((x, y + NodeHeight / 2));
                if (key != chain[^1]) points.Add((x + NodeWidth, y + NodeHeight / 2));
            }
            return (IReadOnlyList<(double X, double Y)>)points;
        }).ToList();
        return (places, routes);
    }

    private void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (MainViewModel.IsCatalogError(e))
        {
            Message = e.Message;
        }
    }
}
