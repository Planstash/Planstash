using System.Text.RegularExpressions;

namespace Planstash.Core.Documents;

/// <summary>Optional starting sections for a new plan: a checklist and acceptance criteria.</summary>
public static class PlanTemplates
{
    public const string BugFix = "bug_fix";
    public const string Feature = "feature";
    public const string Migration = "migration";
    public const string Research = "research";

    public static IReadOnlyList<string> All { get; } = [BugFix, Feature, Migration, Research];

    /// <summary>The text with the template's sections added at the end, except those whose heading it already has.</summary>
    public static string Apply(string template, string markdown)
    {
        var (checklist, criteria) = Sections(template);
        var missing = new[] { ("Checklist", checklist), ("Acceptance criteria", criteria) }
            .Where(s => !HasHeading(markdown, s.Item1))
            .Select(s => $"## {s.Item1}\n\n{s.Item2.ReplaceLineEndings("\n")}\n")
            .ToList();
        if (missing.Count == 0) return markdown;

        var text = markdown.TrimEnd();
        return (text.Length == 0 ? "" : text + "\n\n") + string.Join("\n", missing);
    }

    private static bool HasHeading(string markdown, string heading) =>
        Regex.IsMatch(markdown, $@"^ {{0,3}}#{{1,6}}[ \t]+{heading}[ \t#]*\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase);

    private static (string Checklist, string Criteria) Sections(string template) => template switch
    {
        BugFix => (
            """
            - [ ] Reproduce the bug
            - [ ] Find the cause
            - [ ] Write a test that fails
            - [ ] Fix it
            - [ ] Check for the same mistake elsewhere
            """,
            """
            - The steps that showed the bug now give the expected result.
            - A test fails without the fix and passes with it.
            - The existing tests pass.
            """),
        Feature => (
            """
            - [ ] Agree on what is in and out of scope
            - [ ] Design the change
            - [ ] Implement it
            - [ ] Add tests
            - [ ] Update the documentation
            """,
            """
            - A user can do what the feature promises, from start to finish.
            - Errors and empty states are handled.
            - The tests pass and the documentation matches the behaviour.
            """),
        Migration => (
            """
            - [ ] List what has to move and who depends on it
            - [ ] Back up the data
            - [ ] Plan the rollback
            - [ ] Rehearse on a copy
            - [ ] Migrate
            - [ ] Verify the result
            - [ ] Remove the old path
            """,
            """
            - All data and callers are on the new path and nothing is lost.
            - The rollback has been tried.
            - Nothing still uses the old path.
            """),
        Research => (
            """
            - [ ] Write down the question
            - [ ] Collect sources and existing work
            - [ ] Try the most promising options
            - [ ] Compare them
            - [ ] Write the recommendation
            """,
            """
            - The question has an answer, or a stated reason why not.
            - The recommendation names its evidence and trade-offs.
            - Open questions and next steps are listed.
            """),
        _ => throw new ArgumentOutOfRangeException(nameof(template), template, null),
    };
}
