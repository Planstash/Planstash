using System.Text.RegularExpressions;

namespace Planstash.Core.Services;

/// <summary>The shape a handoff note needs to say what was done, where it stopped and what is next.</summary>
internal static partial class HandoffNotes
{
    private const int MinLength = 80;
    // Done, stopped, next.
    private const int MinParts = 3;

    /// <summary>Notes come in any language, so only the shape is checked: long enough, and several sentences or lines.</summary>
    public static bool IsComplete(string note) =>
        note.Trim().Length >= MinLength && PartBreaks().Split(note).Count(part => part.Any(char.IsLetter)) >= MinParts;

    // A full stop inside a file name or version number does not end a sentence.
    [GeneratedRegex(@"[\r\n]+|[.!?;؟]+(?=\s|$)|[。！？；]+")]
    private static partial Regex PartBreaks();
}
