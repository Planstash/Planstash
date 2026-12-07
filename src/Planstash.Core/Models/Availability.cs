namespace Planstash.Core.Models;

public static class Availability
{
    public const string Ok = "ok";
    public const string Missing = "missing";
    public const string Unavailable = "unavailable";

    /// <summary>The file exists but the tracking rules leave it out. Hidden, with its history kept.</summary>
    public const string Excluded = "excluded";
}
