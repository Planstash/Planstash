namespace Planstash.Core.Models;

public static class UpdateInterval
{
    public const string Off = "off";
    public const string Startup = "startup";
    public const string Daily = "daily";
    public const string Weekly = "weekly";

    public static readonly IReadOnlyList<string> All = [Off, Startup, Daily, Weekly];
}
