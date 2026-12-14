using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Splits a plan into child plans. The source file is never changed.</summary>
public interface ISplitService
{
    /// <summary>The sections of a plan's text that start at headings of this level, for a preview.</summary>
    IReadOnlyList<MarkdownSection> Sections(string id, int level);

    /// <summary>
    /// Makes one plan per part and puts them and the source in one group. With <paramref name="chain"/> each part
    /// waits for the one before it. A note on the source lists the children. The same
    /// <paramref name="requestId"/> with the same parts returns the earlier result instead of making plans again.
    /// </summary>
    SplitResult Split(
        string id,
        IReadOnlyList<SplitPart> parts,
        string? group = null,
        bool chain = false,
        string? requestId = null,
        string? claimToken = null,
        string actor = "user");
}
