using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.Views;

/// <summary>Asks before something that cannot be taken back or that reaches outside Planstash.</summary>
internal static class ConfirmDialog
{
    public static Task<bool> Show(Window owner, string title, string? detail, string body, string action)
    {
        var cancel = new Button { Content = Strings.Cancel, IsCancel = true };
        var confirm = new Button { Content = action };
        var dialog = new Window
        {
            Title = title,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new(20),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = detail, IsVisible = detail is not null, TextWrapping = TextWrapping.Wrap, Classes = { "mono" } },
                    new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { cancel, confirm },
                    },
                },
            },
        };
        cancel.Click += (_, _) => dialog.Close(false);
        confirm.Click += (_, _) => dialog.Close(true);
        return dialog.ShowDialog<bool>(owner);
    }
}
