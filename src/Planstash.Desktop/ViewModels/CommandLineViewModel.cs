using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Planstash.Core.Abstractions;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed partial class CommandLineViewModel(ICommandLineLink link, IMcpBinaryInstaller installer, bool isSupported) : ObservableObject
{
    public bool IsSupported => isSupported;

    [ObservableProperty] public partial bool IsAdded { get; set; }

    [ObservableProperty] public partial bool CanAdd { get; set; }

    [ObservableProperty] public partial string Message { get; set; } = "";

    public void Refresh()
    {
        IsAdded = isSupported && link.IsAdded;
        CanAdd = installer.CanInstall && !IsAdded;
        Message = installer.CanInstall ? "" : Strings.CliNoBinary;
    }

    [RelayCommand]
    private Task Add() => Change(link.Add, Strings.CliAdded);

    [RelayCommand]
    private Task Remove() => Change(link.Remove, "");

    private async Task Change(Action change, string done)
    {
        try
        {
            // Off the window's thread: the password prompt stays open as long as the user needs.
            await Task.Run(change);
            Refresh();
            Message = done;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Refresh();
            Message = $"{Strings.CliFailed} {e.Message}";
        }
    }
}
