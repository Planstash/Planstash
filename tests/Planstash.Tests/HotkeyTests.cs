using Avalonia.Controls;
using Avalonia.Input;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Services;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class HotkeyTests : IDisposable
{
    private sealed class FakeHotkey : IGlobalHotkey
    {
        public KeyGesture? Registered { get; private set; }

        public Key Taken { get; set; } = Key.None;

        public bool IsSupported => true;

        public void Attach(Window window)
        {
        }

        public bool Register(KeyGesture gesture, Action pressed)
        {
            Registered = gesture.Key == Taken ? null : gesture;
            return Registered is not null;
        }

        public void Dispose() => Registered = null;
    }

    private const KeyModifiers TwoModifiers = KeyModifiers.Control | KeyModifiers.Alt;

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-hotkey-").FullName;
    private readonly FakeHotkey _system = new();
    private readonly JsonSettingsStore _settings;
    private readonly HotkeyViewModel _model;

    public HotkeyTests()
    {
        _settings = new JsonSettingsStore(Path.Combine(_temp, "settings.json"));
        _model = new HotkeyViewModel(_system, _settings);
        _model.Start(() => { });
    }

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private void Choose(Key key, KeyModifiers modifiers)
    {
        _model.ChangeCommand.Execute(null);
        _model.Press(key, modifiers);
    }

    [Fact]
    public void ANewShortcutIsRegisteredAndSavedAndCanBeResetOrTurnedOff()
    {
        Assert.Equal(Key.N, _system.Registered!.Key);

        Choose(Key.P, TwoModifiers);
        Assert.Equal((Key.P, "Ctrl+Alt+P"), (_system.Registered!.Key, _settings.Hotkey));

        _model.TurnOffCommand.Execute(null);
        Assert.Null(_system.Registered);
        Assert.Equal("", _settings.Hotkey);

        _model.ResetCommand.Execute(null);
        Assert.Equal(Key.N, _system.Registered!.Key);
    }

    [Fact]
    public void ATakenShortcutKeepsTheOldOne()
    {
        _system.Taken = Key.P;

        Choose(Key.P, TwoModifiers);

        Assert.Equal(Key.N, _system.Registered!.Key);
        Assert.Null(_settings.Hotkey);
        Assert.NotEmpty(_model.Message);
    }

    [Theory]
    [InlineData(Key.C, KeyModifiers.Control)]
    [InlineData(Key.N, KeyModifiers.None)]
    [InlineData(Key.Tab, TwoModifiers)]
    public void ShortcutsAppsRelyOnAreRefused(Key key, KeyModifiers modifiers)
    {
        Choose(key, modifiers);

        Assert.True(_model.IsCapturing);
        Assert.Null(_settings.Hotkey);
        _model.Cancel();
        Assert.Equal(Key.N, _system.Registered!.Key);
    }
}
