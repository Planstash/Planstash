using Avalonia.Controls;
using Avalonia.Interactivity;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop;

public sealed partial class NewPlanWindow : Window
{
    private readonly MainViewModel _model;

    public NewPlanWindow() : this(new MainViewModel(new Core.Catalog())) { }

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

        TitleBox.TextChanged += (_, _) => SaveButton.IsEnabled = !string.IsNullOrWhiteSpace(TitleBox.Text);
        Opened += (_, _) => TitleBox.Focus();
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close();

    private void Save(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TitleBox.Text)) return;
        _model.CreatePlan(TitleBox.Text, BodyBox.Text ?? "", (RepoBox.SelectedItem as RepoOption)?.Id);
        Close();
    }
}
