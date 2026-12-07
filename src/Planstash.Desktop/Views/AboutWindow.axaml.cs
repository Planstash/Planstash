using Avalonia.Controls;
using Avalonia.Input;
using Planstash.Core.Configuration;

namespace Planstash.Desktop.Views;

public sealed partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        VersionText.Text = PlanstashVersion.Current;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }
}
