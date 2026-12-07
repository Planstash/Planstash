namespace Planstash.Core.Models;

public sealed record DailyCount(DateOnly Day, int Opened, int Closed);
