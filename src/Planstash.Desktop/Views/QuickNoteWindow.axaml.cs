using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;
using Planstash.Desktop.Resources;
using Planstash.Desktop.ViewModels;

namespace Planstash.Desktop.Views;

/// <summary>Jot something down; the first line becomes the title of a new plan.</summary>
public sealed partial class QuickNoteWindow : Window
{
    private const int MaxTitle = 120;
    private readonly IPlanService _plans;
    private bool _warned;

    public QuickNoteWindow(IPlanService plans)
    {
        _plans = plans;
        InitializeComponent();
        Body.TextChanged += (_, _) =>
        {
            SaveButton.IsEnabled = !string.IsNullOrWhiteSpace(Body.Text);
            ClearWarning();
        };
        Opened += (_, _) => Body.Focus();
        // Enter makes a new line; with Cmd or Ctrl it saves.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Enter && (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0)
            {
                e.Handled = true;
                Save(this, new RoutedEventArgs());
            }
        }, RoutingStrategies.Tunnel);
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close();

    private void Save(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Body.Text)) return;
        var text = Body.Text.Trim();
        var title = text.Split('\n')[0].TrimStart('#', ' ').Trim();
        if (title.Length > MaxTitle) title = title[..MaxTitle];
        if (title.Length == 0) title = text[..Math.Min(text.Length, MaxTitle)];
        try
        {
            // The first save shows open plans that look alike; a second one, with the same text, saves.
            if (!_warned)
            {
                var similar = _plans.FindSimilar(title, text);
                if (similar.Count > 0)
                {
                    _warned = true;
                    Hint.Text = SimilarPlanText.Describe(similar);
                    SaveButton.Content = Strings.SaveAnyway;
                    return;
                }
            }
            _plans.SavePlan(title, text);
            Close();
        }
        catch (PlanstashException error)
        {
            Hint.Text = error.Message;
        }
    }

    private void ClearWarning()
    {
        if (!_warned) return;
        _warned = false;
        Hint.Text = Strings.QuickNoteHint;
        SaveButton.Content = Strings.Save;
    }
}
