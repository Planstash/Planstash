namespace Planstash.Desktop.ViewModels;

public sealed record AgentScoreRow(
    string Name, int Closed, int Reopened, string ReopenRate, int Handoffs, int ShortHandoffs, int StaleClaims, string Median);
