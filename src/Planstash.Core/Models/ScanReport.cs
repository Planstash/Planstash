namespace Planstash.Core.Models;

public sealed record ScanReport(
    string Root,
    bool Completed,
    int Repositories,
    int Files,
    int Added,
    int Updated,
    int Moved,
    int Missing,
    IReadOnlyList<string> Issues);
