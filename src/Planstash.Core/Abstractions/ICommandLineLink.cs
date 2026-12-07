namespace Planstash.Core.Abstractions;

/// <summary>Makes `planstash` runnable from any terminal on macOS.</summary>
public interface ICommandLineLink
{
    bool IsAdded { get; }

    /// <summary>The system asks for an administrator password; throws <see cref="IOException"/> when refused.</summary>
    void Add();

    void Remove();
}
