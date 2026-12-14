using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Cli.Commands;

/// <summary>Splits a plan into one plan per section under the headings of a level.</summary>
internal sealed class SplitCommand(ISplitService splits) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (args is not [var id, "--by-heading", var level, .. var options]) return Task.FromResult(2);
        if (!int.TryParse(level, NumberStyles.None, CultureInfo.InvariantCulture, out var depth) || depth is < 1 or > 6)
            return Task.FromResult(2);

        string? group = null;
        var chain = false;
        for (var i = 0; i < options.Length; i++)
        {
            if (options[i] == "--chain") chain = true;
            else if (options[i] == "--group" && i + 1 < options.Length) group = options[++i];
            else return Task.FromResult(2);
        }

        var sections = splits.Sections(id, depth);
        if (sections.Count == 0) throw new PlanstashException("not_found", $"{id} has no level {depth} headings.");
        var parts = sections.Select(s => new SplitPart(s.Title, s.Markdown)).ToList();
        var result = splits.Split(id, parts, group, chain);

        Console.WriteLine($"{result.Plan.Id} split into {result.Children.Count} plans in {result.Children[0].Group}:");
        foreach (var child in result.Children) Console.WriteLine($"{child.Id} {child.Title}");
        return Task.FromResult(0);
    }
}
