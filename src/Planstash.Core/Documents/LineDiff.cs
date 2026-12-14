using Planstash.Core.Models;

namespace Planstash.Core.Documents;

/// <summary>A line diff (Myers) that shows changed lines with a little context around them.</summary>
public static class LineDiff
{
    private const int Context = 3;

    // Beyond this many differing lines the middle is shown as replaced, which bounds time and memory.
    private const int MaxEdits = 2000;

    /// <summary>Empty when the two texts have the same lines.</summary>
    public static IReadOnlyList<DiffLine> Compare(string before, string after)
    {
        var (a, b) = (Lines(before), Lines(after));
        var start = 0;
        while (start < a.Length && start < b.Length && a[start] == b[start]) start++;
        var end = 0;
        while (end < a.Length - start && end < b.Length - start && a[^(end + 1)] == b[^(end + 1)]) end++;
        if (start == a.Length && start == b.Length) return [];

        List<DiffLine> all =
        [
            .. a[..start].Select(Same),
            .. Middle(a[start..^end], b[start..^end]),
            .. a[^end..].Select(Same),
        ];
        return Condense(all);
    }

    private static DiffLine Same(string line) => new(DiffKind.Same, line);

    private static string[] Lines(string text)
    {
        text = text.TrimStart('\uFEFF').ReplaceLineEndings("\n");
        if (text.EndsWith('\n')) text = text[..^1];
        return text.Length == 0 ? [] : text.Split('\n');
    }

    private static IEnumerable<DiffLine> Middle(string[] a, string[] b)
    {
        var max = Math.Min(a.Length + b.Length, MaxEdits);
        var furthest = new int[2 * max + 3];
        var offset = max + 1;
        var trace = new List<int[]>();
        for (var d = 0; d <= max; d++)
        {
            // Only diagonals -d..d are ever read back.
            trace.Add(furthest[(offset - d)..(offset + d + 1)]);
            for (var k = -d; k <= d; k += 2)
            {
                var x = k == -d || (k != d && furthest[offset + k - 1] < furthest[offset + k + 1])
                    ? furthest[offset + k + 1]
                    : furthest[offset + k - 1] + 1;
                var y = x - k;
                while (x < a.Length && y < b.Length && a[x] == b[y]) (x, y) = (x + 1, y + 1);
                furthest[offset + k] = x;
                if (x >= a.Length && y >= b.Length) return Backtrack(a, b, trace);
            }
        }
        return a.Select(l => new DiffLine(DiffKind.Removed, l)).Concat(b.Select(l => new DiffLine(DiffKind.Added, l)));
    }

    private static List<DiffLine> Backtrack(string[] a, string[] b, List<int[]> trace)
    {
        var result = new List<DiffLine>();
        var (x, y) = (a.Length, b.Length);
        for (var d = trace.Count - 1; d > 0; d--)
        {
            var before = trace[d];
            var k = x - y;
            var down = k == -d || (k != d && before[d + k - 1] < before[d + k + 1]);
            var previous = down ? k + 1 : k - 1;
            var (px, py) = (before[d + previous], before[d + previous] - previous);
            while (x > px && y > py && a[x - 1] == b[y - 1])
            {
                result.Add(Same(a[x - 1]));
                (x, y) = (x - 1, y - 1);
            }
            result.Add(down ? new(DiffKind.Added, b[y - 1]) : new(DiffKind.Removed, a[x - 1]));
            (x, y) = (px, py);
        }
        while (x > 0 && y > 0)
        {
            result.Add(Same(a[x - 1]));
            (x, y) = (x - 1, y - 1);
        }
        result.Reverse();
        return result;
    }

    private static List<DiffLine> Condense(List<DiffLine> all)
    {
        var keep = new bool[all.Count];
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i].Kind == DiffKind.Same) continue;
            for (var j = Math.Max(0, i - Context); j <= Math.Min(all.Count - 1, i + Context); j++) keep[j] = true;
        }

        var result = new List<DiffLine>();
        for (var i = 0; i < all.Count; i++)
        {
            if (keep[i]) result.Add(all[i]);
            else if (result.Count == 0 || result[^1].Kind != DiffKind.Gap) result.Add(new(DiffKind.Gap, "⋯"));
        }
        return result;
    }
}
