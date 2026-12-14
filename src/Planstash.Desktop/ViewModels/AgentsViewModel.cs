using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Planstash.Core.Abstractions;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed partial class AgentsViewModel(IReadOnlyList<IAgentIntegration> integrations, IMcpBinaryInstaller installer, IProfileService profiles) : ObservableObject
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
        var names = profiles.List().Select(p => p.Name).ToList();
        var fallback = profiles.DefaultName();
        var none = fallback is null ? Strings.NoProfile : $"{Strings.DefaultProfile}: {fallback}";
        foreach (var integration in integrations)
        {
            var profile = integration.Profile() ?? "";
            // A profile that no longer exists is still shown, so that the entry is not mistaken for unrestricted.
            List<ProfileOption> options =
            [
                new("", none),
                .. names.Append(profile).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).Select(n => new ProfileOption(n, n)),
            ];
            Rows.Add(new(integration, integration.IsDetected(), integration.State(Command), CanInstall, profile, options));
        }
    }

    public void Connect(AgentRow row) => Change(row, () => row.Integration.Connect(installer.Install(), row.Selected.Value));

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
