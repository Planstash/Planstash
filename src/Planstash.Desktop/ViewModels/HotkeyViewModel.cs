using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

/// <summary>The quick note shortcut: what it is, whether the system accepted it and how it is changed.</summary>
public sealed partial class HotkeyViewModel(IGlobalHotkey hotkey, ISettingsStore settings) : ObservableObject
{
    private const string Default = "Ctrl+Alt+N";

    // Shortcuts of the operating system itself, which registering would not report as taken.
    private static readonly string[] Reserved =
        ["Shift+Meta+D3", "Shift+Meta+D4", "Shift+Meta+D5", "Shift+Meta+Q", "Ctrl+Meta+Q", "Ctrl+Meta+Space", "Alt+Meta+Space"];

    private Action? _pressed;

    public bool IsSupported => hotkey.IsSupported;

    [ObservableProperty] public partial string Text { get; set; } = "";

    /// <summary>The shortcut in use, empty when turned off or unsupported.</summary>
    [ObservableProperty] public partial string Shortcut { get; set; } = "";

    [ObservableProperty] public partial bool IsCapturing { get; set; }

    [ObservableProperty] public partial string Message { get; set; } = "";

    /// <summary>Registers the saved shortcut; <paramref name="pressed"/> runs whenever it is used.</summary>
    public void Start(Action pressed)
    {
        _pressed = pressed;
        Apply();
    }

    public void Refresh()
    {
        Shortcut = IsSupported && Saved() is { } saved ? Display(saved) : "";
        Text = IsCapturing ? Strings.HotkeyPress : Saved() is { } gesture ? Display(gesture) : Strings.HotkeyOff;
    }

    [RelayCommand]
    private void Change()
    {
        // Released while capturing, so that pressing the current shortcut is seen here.
        hotkey.Dispose();
        IsCapturing = true;
        Message = "";
        Refresh();
    }

    public void Cancel()
    {
        if (!IsCapturing) return;
        IsCapturing = false;
        Message = "";
        Apply();
    }

    public void Press(Key key, KeyModifiers modifiers)
    {
        if (!IsCapturing || key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
                or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.None) return;
        if (key == Key.Escape && modifiers == KeyModifiers.None)
        {
            Cancel();
            return;
        }
        if (!IsSafe(key, modifiers))
        {
            Message = Strings.HotkeyInvalid;
            return;
        }

        var gesture = new KeyGesture(key, modifiers);
        IsCapturing = false;
        if (Reserved.Contains(Serialize(gesture)) || _pressed is not null && !hotkey.Register(gesture, _pressed))
        {
            Apply();
            Message = Strings.HotkeyTaken;
            return;
        }
        settings.Hotkey = Serialize(gesture);
        Message = "";
        Refresh();
    }

    [RelayCommand]
    private void Reset() => Save(null);

    [RelayCommand]
    private void TurnOff() => Save("");

    private void Save(string? value)
    {
        IsCapturing = false;
        settings.Hotkey = value;
        Apply();
    }

    private void Apply()
    {
        Message = "";
        if (Saved() is not { } gesture) hotkey.Dispose();
        else if (_pressed is not null && IsSupported && !hotkey.Register(gesture, _pressed)) Message = Strings.HotkeyTaken;
        Refresh();
    }

    // Two modifiers keep clear of the shortcuts apps use, such as Ctrl+C or Ctrl+N.
    private static bool IsSafe(Key key, KeyModifiers modifiers) =>
        (key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or >= Key.F1 and <= Key.F12 or Key.Space)
        && System.Numerics.BitOperations.PopCount((uint)modifiers) >= 2;

    private KeyGesture? Saved()
    {
        var text = settings.Hotkey ?? Default;
        if (text.Length == 0) return null;
        var parts = text.Split('+');
        var modifiers = KeyModifiers.None;
        foreach (var part in parts[..^1])
            modifiers |= part switch
            {
                "Ctrl" => KeyModifiers.Control,
                "Alt" => KeyModifiers.Alt,
                "Shift" => KeyModifiers.Shift,
                "Meta" => KeyModifiers.Meta,
                _ => KeyModifiers.None,
            };
        // A hand-edited value that makes no sense falls back to the default.
        return Enum.TryParse<Key>(parts[^1], out var key) && IsSafe(key, modifiers)
            ? new KeyGesture(key, modifiers)
            : new KeyGesture(Key.N, KeyModifiers.Control | KeyModifiers.Alt);
    }

    private static IEnumerable<string> Names(KeyModifiers modifiers, string control, string alt, string shift, string meta)
    {
        if (modifiers.HasFlag(KeyModifiers.Control)) yield return control;
        if (modifiers.HasFlag(KeyModifiers.Alt)) yield return alt;
        if (modifiers.HasFlag(KeyModifiers.Shift)) yield return shift;
        if (modifiers.HasFlag(KeyModifiers.Meta)) yield return meta;
    }

    private static string Serialize(KeyGesture gesture) =>
        string.Join('+', Names(gesture.KeyModifiers, "Ctrl", "Alt", "Shift", "Meta").Append(gesture.Key.ToString()));

    private static string Display(KeyGesture gesture)
    {
        var key = gesture.Key is >= Key.D0 and <= Key.D9 ? ((char)('0' + (gesture.Key - Key.D0))).ToString() : gesture.Key.ToString();
        return OperatingSystem.IsMacOS()
            ? string.Concat(Names(gesture.KeyModifiers, "⌃", "⌥", "⇧", "⌘").Append(key))
            : string.Join('+', Names(gesture.KeyModifiers, "Ctrl", "Alt", "Shift", "Win").Append(key));
    }
}
