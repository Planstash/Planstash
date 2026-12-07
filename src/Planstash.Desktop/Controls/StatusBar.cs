using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Planstash.Desktop.Controls;

public sealed class StatusBar : Control
{
    public static readonly StyledProperty<int> OpenProperty = AvaloniaProperty.Register<StatusBar, int>(nameof(Open));
    public static readonly StyledProperty<int> InProgressProperty = AvaloniaProperty.Register<StatusBar, int>(nameof(InProgress));
    public static readonly StyledProperty<int> UnknownProperty = AvaloniaProperty.Register<StatusBar, int>(nameof(Unknown));

    static StatusBar() => AffectsRender<StatusBar>(OpenProperty, InProgressProperty, UnknownProperty);

    public StatusBar()
    {
        Height = 6;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public int Open
    {
        get => GetValue(OpenProperty);
        set => SetValue(OpenProperty, value);
    }

    public int InProgress
    {
        get => GetValue(InProgressProperty);
        set => SetValue(InProgressProperty, value);
    }

    public int Unknown
    {
        get => GetValue(UnknownProperty);
        set => SetValue(UnknownProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        using var clip = context.PushClip(new RoundedRect(bounds, bounds.Height / 2));
        Fill(context, "TrackBrush", bounds);
        double total = InProgress + Open + Unknown;
        if (total == 0) return;
        var x = 0.0;
        foreach (var (count, key) in new[] { (InProgress, "StatusProgressBrush"), (Open, "StatusOpenBrush"), (Unknown, "StatusUnknownBrush") })
        {
            var width = bounds.Width * count / total;
            if (width > 0) Fill(context, key, new Rect(x, 0, width, bounds.Height));
            x += width;
        }
    }

    private void Fill(DrawingContext context, string key, Rect area)
    {
        if (this.TryFindResource(key, ActualThemeVariant, out var found) && found is IBrush brush)
            context.FillRectangle(brush, area);
    }
}
