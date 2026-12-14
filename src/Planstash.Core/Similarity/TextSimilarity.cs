using System.Text;

namespace Planstash.Core.Similarity;

/// <summary>
/// Local similarity of two texts: each text becomes the set of its three-word sequences, and two sets are
/// compared by Jaccard index (shared sequences over all distinct ones). No network, no model.
/// </summary>
public static class TextSimilarity
{
    /// <summary>A score at or above this means the texts are probably the same work.</summary>
    public const double Threshold = 0.5;

    private const int ShingleSize = 3;

    public static HashSet<string> Shingles(string text)
    {
        var words = Words(text);
        var shingles = new HashSet<string>(StringComparer.Ordinal);
        if (words.Count == 0) return shingles;
        // A text shorter than one sequence is compared as a whole.
        if (words.Count < ShingleSize)
        {
            shingles.Add(string.Join(' ', words));
            return shingles;
        }
        for (var i = 0; i + ShingleSize <= words.Count; i++)
            shingles.Add(string.Join(' ', words.GetRange(i, ShingleSize)));
        return shingles;
    }

    public static double Jaccard(IReadOnlySet<string> left, IReadOnlySet<string> right)
    {
        if (left.Count == 0 || right.Count == 0) return 0;
        var (small, large) = left.Count <= right.Count ? (left, right) : (right, left);
        var shared = small.Count(item => large.Contains(item));
        return (double)shared / (left.Count + right.Count - shared);
    }

    public static double Score(string left, string right) => Jaccard(Shingles(left), Shingles(right));

    // Words are letters and digits, lower case; punctuation and Markdown markers separate them.
    private static List<string> Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var character in text)
        {
            if (char.IsLetterOrDigit(character)) word.Append(char.ToLowerInvariant(character));
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }
        if (word.Length > 0) words.Add(word.ToString());
        return words;
    }
}
