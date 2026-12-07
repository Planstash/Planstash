using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Planstash.Core.Models;

namespace Planstash.Desktop.Controls;

/// <summary>A status mark that differs by shape as well as colour. An empty status means "every status".</summary>
public sealed class StatusDot : Control
{
    public static readonly StyledProperty<string?> StatusProperty = AvaloniaProperty.Register<StatusDot, string?>(nameof(Status));

    static StatusDot() => AffectsRender<StatusDot>(StatusProperty);

    public StatusDot()
    {
        Width = Height = 10;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public string? Status
    {
        get => GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var key = Status switch
        {
            PlanStatus.Open => "StatusOpenBrush",
            PlanStatus.InProgress => "StatusProgressBrush",
            PlanStatus.Closed => "StatusClosedBrush",
            PlanStatus.Cancelled => "StatusCancelledBrush",
            PlanStatus.Unknown => "StatusUnknownBrush",
            _ => "InkBrush",
        };
        if (!this.TryFindResource(key, ActualThemeVariant, out var found) || found is not IBrush brush) return;

        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = Math.Min(Bounds.Width, Bounds.Height) / 2 - 1;
        var filled = Status is PlanStatus.Closed or "";
        context.DrawEllipse(filled ? brush : null, new Pen(brush, 2), centre, radius, radius);
        if (Status == PlanStatus.InProgress)
        {
            using (context.PushClip(new Rect(0, 0, centre.X, Bounds.Height)))
                context.DrawEllipse(brush, null, centre, radius, radius);
        }
        else if (Status == PlanStatus.Cancelled)
        {
            context.DrawLine(new Pen(brush, 1.6),
                new Point(centre.X - radius, centre.Y + radius), new Point(centre.X + radius, centre.Y - radius));
        }
    }
}
