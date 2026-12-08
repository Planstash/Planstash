using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services.AutoStart;

internal sealed class NoAutoStart : IAutoStart
{
    public bool IsSupported => false;

    public bool IsEnabled => false;

    public void SetEnabled(bool enabled)
    {
    }
}
