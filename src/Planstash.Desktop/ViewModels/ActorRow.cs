namespace Planstash.Desktop.ViewModels;

public sealed record ActorRow(string Name, int Actions, int Closed, int Top)
{
    public string Initial => Name.Length == 0 ? "?" : Name[..1].ToUpperInvariant();
}
