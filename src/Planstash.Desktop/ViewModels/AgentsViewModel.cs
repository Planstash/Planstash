using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Planstash.Core.Abstractions;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed partial class AgentsViewModel(IReadOnlyList<IAgentIntegration> integrations, IMcpBinaryInstaller installer) : ObservableObject
{
    public ObservableCollection<AgentRow> Rows { get; } = [];

    [ObservableProperty] public partial string Message { get; set; } = "";

    [ObservableProperty] public partial bool CanInstall { get; set; }

    /// <summary>The command agents are given.</summary>
    public string Command => installer.InstalledPath;

    public void Refresh()
    {
        CanInstall = installer.CanInstall;
        Rows.Clear();
        foreach (var integration in integrations)
            Rows.Add(new(integration, integration.IsDetected(), integration.State(Command), CanInstall));
    }

    public void Connect(AgentRow row) => Change(row, () => row.Integration.Connect(installer.Install()));

    public void Disconnect(AgentRow row) => Change(row, row.Integration.Disconnect);

    private void Change(AgentRow row, Action action)
    {
        try
        {
            action();
            Message = Localizer.Format(Strings.AgentRestart, row.Name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message = $"{row.Name}: {e.Message}";
        }
        Refresh();
    }
}
