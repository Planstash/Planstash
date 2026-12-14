using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Planstash.Core.Abstractions;
using Planstash.Desktop.Localization;
using Planstash.Desktop.ViewModels;
using Shapes = Avalonia.Controls.Shapes;

namespace Planstash.Desktop.Views;

public sealed partial class GraphWindow : Window
{
    private readonly GraphViewModel _model;
    private readonly Action<string> _openPlan;
    private long _sequence;

    public GraphViewModel Model => _model;

    public GraphWindow(GraphViewModel model, IRepositoryService repositories, Action<string> openPlan)
    {
        _model = model;
        _openPlan = openPlan;
        DataContext = model;
        InitializeComponent();
        _sequence = repositories.ChangeSequence();
        model.Drawn += DrawLines;
        DrawLines();

        var poll = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Background, (_, _) =>
        {
            var sequence = repositories.ChangeSequence();
            if (sequence == _sequence) return;
            _sequence = sequence;
            model.Refresh();
        });
        poll.Start();
        Localizer.Instance.PropertyChanged += OnLanguageChanged;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Closed += (_, _) =>
        {
            poll.Stop();
            model.Drawn -= DrawLines;
            Localizer.Instance.PropertyChanged -= OnLanguageChanged;
        };
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Localizer.Culture)) _model.Refresh();
    }

    private void DrawLines()
    {
        Edges.Children.Clear();
        // The highlighted lines are drawn last, so they stay on top where lines cross.
        foreach (var line in _model.Lines.OrderBy(l => l.IsFromTopBlocker))
        {
            var route = new StreamGeometry();
            using (var draw = route.Open())
            {
                draw.BeginFigure(At(line.Points[0]), isFilled: false);
                for (var i = 1; i < line.Points.Count; i++)
                {
                    var (from, to) = (At(line.Points[i - 1]), At(line.Points[i]));
                    var bend = (to.X - from.X) / 2;
                    draw.CubicBezierTo(from.WithX(from.X + bend), to.WithX(to.X - bend), to);
                }
                var tip = At(line.Points[^1]);
                draw.EndFigure(isClosed: false);
                draw.BeginFigure(tip + new Vector(-7, -4), isFilled: false);
                draw.LineTo(tip);
                draw.LineTo(tip + new Vector(-7, 4));
                draw.EndFigure(isClosed: false);
            }
            var path = new Shapes.Path { Data = route };
            path.Classes.Add("edge");
            path.Classes.Set("resolved", line.IsResolved);
            path.Classes.Set("top", line.IsFromTopBlocker);
            Edges.Children.Add(path);
        }
    }

    private static Point At((double X, double Y) point) => new(point.X, point.Y);

    private void OpenNode(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: GraphNodeRow row }) _openPlan(row.Id);
    }
}
