namespace Planstash.Core.Models;

public static class ProfileAccess
{
    public const string Read = "read";
    public const string Work = "work";
    public const string Manage = "manage";

    public static readonly IReadOnlyList<string> All = [Read, Work, Manage];
}
