using System.Net.Http.Headers;
using System.Text.Json;
using Planstash.Core.Abstractions;
using Planstash.Core.Configuration;
using Planstash.Core.Models;

namespace Planstash.Core.Updates;

/// <summary>
/// One anonymous request to GitHub's release API. It sends no identifier beyond what any HTTP request carries
/// (the IP address) and a User-Agent naming this program and its version.
/// </summary>
public sealed class GitHubUpdateChecker(HttpClient http, string currentVersion) : IUpdateChecker
{
    private const string Releases = "https://api.github.com/repos/Planstash/Planstash/releases";

    public static GitHubUpdateChecker Create() =>
        new(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }, PlanstashVersion.Current);

    public async Task<UpdateInfo?> CheckAsync(bool includePrereleases, CancellationToken cancellation = default)
    {
        try
        {
            // "latest" never returns a pre-release, so those need the list.
            using var request = new HttpRequestMessage(HttpMethod.Get, includePrereleases ? Releases + "?per_page=10" : Releases + "/latest");
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("planstash", currentVersion));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await http.SendAsync(request, cancellation);
            if (!response.IsSuccessStatusCode) return null;

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
            var releases = document.RootElement.ValueKind == JsonValueKind.Array
                ? document.RootElement.EnumerateArray().ToList()
                : [document.RootElement];
            UpdateInfo? best = null;
            foreach (var release in releases)
            {
                if (release.TryGetProperty("draft", out var draft) && draft.GetBoolean()) continue;
                var tag = release.GetProperty("tag_name").GetString()!;
                var url = release.GetProperty("html_url").GetString()!;
                // Only a GitHub page is ever offered for opening.
                if (!url.StartsWith("https://github.com/", StringComparison.Ordinal)) continue;
                if (ReleaseVersion.IsNewer(tag, best?.Version ?? currentVersion)) best = new(tag.TrimStart('v', 'V'), url);
            }
            return best;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException
                                      or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }
}
