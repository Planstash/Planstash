using Avalonia.Controls;
using Avalonia.Interactivity;
using Planstash.Core.Documents;
using Planstash.Desktop.Resources;
using Planstash.Desktop.ViewModels;

namespace Planstash.Desktop.Views;

public sealed partial class NewPlanWindow : Window
{
    private readonly MainViewModel _model;
    private string _typed = "";
    private string? _filled;
    private bool _warned;

    public NewPlanWindow(MainViewModel model)
    {
        _model = model;
        DataContext = model;
        InitializeComponent();
        Title = Strings.NewPlan.TrimEnd('…');

        // "No repository" takes the place of the sidebar's "All repositories".
        var repos = model.Repos.Where(r => r.Id is not null).Prepend(new RepoOption(null, Strings.NoRepository, 0)).ToList();
        RepoBox.ItemsSource = repos;
        RepoBox.SelectedItem = repos.FirstOrDefault(r => r.Id == model.SelectedRepo?.Id) ?? repos[0];

        // In the order of PlanTemplates.All, after "None".
        TemplateBox.ItemsSource = new[]
        {
            Strings.TemplateNone, Strings.TemplateBugFix, Strings.TemplateFeature, Strings.TemplateMigration, Strings.TemplateResearch,
        };
        TemplateBox.SelectedIndex = 0;
        TemplateBox.SelectionChanged += (_, _) => FillFromTemplate();

        TitleBox.TextChanged += (_, _) =>
        {
            SaveButton.IsEnabled = !string.IsNullOrWhiteSpace(TitleBox.Text);
            ClearWarning();
        };
        BodyBox.TextChanged += (_, _) => ClearWarning();
        Opened += (_, _) => TitleBox.Focus();
    }

    private void FillFromTemplate()
    {
        // An untouched template is swapped for the next one; an edited text is kept and added to.
        var current = BodyBox.Text ?? "";
        if (current != _filled) _typed = current;
        _filled = TemplateBox.SelectedIndex > 0
            ? PlanTemplates.Apply(PlanTemplates.All[TemplateBox.SelectedIndex - 1], _typed)
            : _typed;
        BodyBox.Text = _filled;
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close();

    private void Save(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TitleBox.Text)) return;
        var repoId = (RepoBox.SelectedItem as RepoOption)?.Id;
        // The first save shows open plans that look alike; a second one, with the same text, saves.
        if (!_warned)
        {
            var similar = _model.FindSimilar(TitleBox.Text, BodyBox.Text ?? "", repoId);
            if (similar.Count > 0)
            {
                _warned = true;
                SimilarText.Text = SimilarPlanText.Describe(similar);
                SimilarText.IsVisible = true;
                SaveButton.Content = Strings.SaveAnyway;
                return;
            }
        }
        if (_model.CreatePlan(TitleBox.Text, BodyBox.Text ?? "", repoId))
        {
            Close();
            return;
        }
        SimilarText.Text = _model.Message;
        SimilarText.IsVisible = true;
    }

    private void ClearWarning()
    {
        SimilarText.IsVisible = false;
        if (!_warned) return;
        _warned = false;
        SaveButton.Content = Strings.Save;
    }
}
