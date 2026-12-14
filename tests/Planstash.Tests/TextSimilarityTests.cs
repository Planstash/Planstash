using Planstash.Core.Similarity;

namespace Planstash.Tests;

public sealed class TextSimilarityTests
{
    private const string Login =
        "Users bounce between /login and /dashboard after the session cookie expires. Clear the stale cookie and redirect once to the requested page.";

    private const string LoginReworded =
        "Users bounce between /login and /dashboard once the session cookie expires. Clear the stale cookie, then redirect once to the requested page.";

    [Fact]
    public void TextsAreComparedByTheirThreeWordSequences() =>
        Assert.Equal(["a b c", "b c d"], TextSimilarity.Shingles("a b c d").Order());

    [Fact]
    public void CasePunctuationAndMarkdownMarkersDoNotCount()
    {
        Assert.Equal(1, TextSimilarity.Score("Fix the login redirect loop.", "FIX the login-redirect, loop"));
        Assert.Equal(TextSimilarity.Shingles("plan one two three"), TextSimilarity.Shingles("## Plan\n- [ ] one two three"));
    }

    [Fact]
    public void AnIdenticalTextScoresOne() => Assert.Equal(1, TextSimilarity.Score(Login, Login));

    [Fact]
    public void ARewordedPlanStillScoresAboveTheThreshold()
    {
        var score = TextSimilarity.Score(Login, LoginReworded);

        Assert.InRange(score, TextSimilarity.Threshold, 0.99);
    }

    [Fact]
    public void AnUnrelatedPlanScoresBelowTheThreshold()
    {
        var score = TextSimilarity.Score(Login, "Add dark mode to the settings window and remember the choice per user.");

        Assert.Equal(0, score);
    }

    [Fact]
    public void ATextShorterThanOneSequenceIsComparedAsAWhole()
    {
        Assert.Equal(1, TextSimilarity.Score("Login", "login"));
        Assert.Equal(0, TextSimilarity.Score("Login", "Logout"));
    }

    [Fact]
    public void AnEmptyTextScoresZero()
    {
        Assert.Equal(0, TextSimilarity.Score("", "anything at all"));
        Assert.Equal(0, TextSimilarity.Score("  \n", "  "));
    }
}
