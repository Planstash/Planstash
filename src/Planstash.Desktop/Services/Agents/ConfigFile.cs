using System.Globalization;
using System.Text;

namespace Planstash.Desktop.Services.Agents;

/// <summary>Careful writes to another tool's settings: backed up, atomic, same permissions, links followed.</summary>
internal static class ConfigFile
{
    public static string Read(string path) => File.Exists(path) ? File.ReadAllText(path) : "";

    public static void Write(string path, string content)
    {
        var target = File.Exists(path) ? File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path : path;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var exists = File.Exists(target);
        if (exists)
        {
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture);
            File.Copy(target, $"{target}.planstash-backup-{stamp}");
        }

        var staged = target + ".planstash-tmp";
        File.Delete(staged);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
            // Settings files often hold tokens: never widen access, and keep a new file private.
            options.UnixCreateMode = exists ? File.GetUnixFileMode(target) : UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (var writer = new StreamWriter(staged, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), options))
            writer.Write(content);
        File.Move(staged, target, overwrite: true);
    }
}
