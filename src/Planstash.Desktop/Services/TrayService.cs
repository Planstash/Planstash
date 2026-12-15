using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;
using Planstash.Desktop.ViewModels;

namespace Planstash.Desktop.Services;

/// <summary>Minimizing or closing hides the window behind a menu bar (macOS) or notification area (Windows) icon.</summary>
public sealed class TrayService(HotkeyViewModel hotkey) : ITrayService
{
    private Window? _window;
    private TrayIcon? _icon;
    private readonly NativeMenuItem _show = new();
    private readonly NativeMenuItem _note = new();
    private readonly NativeMenuItem _quit = new();

    public void Attach(Window window, Action quit, Action quickNote)
    {
        _window = window;
        _note.Click += (_, _) => quickNote();
        _show.Click += (_, _) => Restore();
        _quit.Click += (_, _) => quit();
        _icon = new TrayIcon
        {
            Icon = Draw(),
            ToolTipText = "Planstash",
            Menu = new NativeMenu { Items = { _show, _note, _quit } },
        };
        // A template icon follows the light or dark menu bar.
        MacOSProperties.SetIsTemplateIcon(_icon, true);
        _icon.Clicked += (_, _) => Restore();
        TrayIcon.SetIcons(Application.Current!, [_icon]);
        Translate();
        Localizer.Instance.PropertyChanged += OnLanguageChanged;
        hotkey.PropertyChanged += OnShortcutChanged;

        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty && window.WindowState == WindowState.Minimized)
                Dispatcher.UIThread.Post(HideWindow);
        };
        // Only the window's own close is turned into hiding; quitting the app and OS shutdown go through.
        window.Closing += (_, e) =>
        {
            if (e.CloseReason != WindowCloseReason.WindowClosing) return;
            e.Cancel = true;
            HideWindow();
        };
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Localizer.Culture)) Translate();
    }

    private void OnShortcutChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HotkeyViewModel.Shortcut)) Translate();
    }

    private void Translate()
    {
        _show.Header = Strings.ShowWindow;
        _note.Header = $"{Strings.QuickNote}  {hotkey.Shortcut}".TrimEnd();
        _quit.Header = Strings.Quit;
    }

    private void HideWindow()
    {
        _window?.Hide();
        if (OperatingSystem.IsMacOS()) MacDock.SetVisible(false);
    }

    public void Restore()
    {
        if (_window is null) return;
        if (OperatingSystem.IsMacOS()) MacDock.SetVisible(true);
        _window.Show();
        _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    public void Notify(string title, string body)
    {
        if (OperatingSystem.IsMacOS() && MacNotifications.TryShow(title, body, () => Dispatcher.UIThread.Post(Restore))) return;
        var start = OperatingSystem.IsMacOS() ? DesktopNotification.Mac(title, body)
            : OperatingSystem.IsWindows() ? DesktopNotification.Windows(title, body)
            : null;
        if (start is null) return;
        try
        {
            using var process = Process.Start(start);
        }
        catch (Win32Exception e)
        {
            Console.Error.WriteLine(e.Message);
        }
    }

    /// <summary>The app's mark, drawn at run time so it can be a single colour for the menu bar.</summary>
    private static WindowIcon Draw()
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(36, 36));
        using (var context = bitmap.CreateDrawingContext())
        {
            // Black is recoloured by macOS; elsewhere a mid blue stays visible on light and dark taskbars.
            IBrush brush = OperatingSystem.IsMacOS() ? Brushes.Black : Brushes.DodgerBlue;
            var mark = (Geometry)Application.Current!.FindResource("LogoGeometry")!;
            // The mark spans 3.5..14.3 by 2..18 on its 20x20 grid.
            using (context.PushTransform(Matrix.CreateTranslation(1.1, 0) * Matrix.CreateScale(1.8, 1.8)))
            {
                context.DrawGeometry(brush, null, mark);
                context.DrawGeometry(brush, null, (Geometry)Application.Current!.FindResource("LogoDotGeometry")!);
            }
        }
        var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        stream.Position = 0;
        return new WindowIcon(stream);
    }

    public void Dispose()
    {
        Localizer.Instance.PropertyChanged -= OnLanguageChanged;
        hotkey.PropertyChanged -= OnShortcutChanged;
        _icon?.Dispose();
    }
}
