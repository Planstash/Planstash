using System.Net;
using Planstash.Core.Abstractions;
using Planstash.Core.Models;
using Planstash.Core.Updates;
using Planstash.Desktop.Services;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class UpdateTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-update-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.RequestUri} {request.Headers.UserAgent}");
            return Task.FromResult(answer(request));
        }
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static string Release(string tag, bool draft = false) =>
        $$"""{"tag_name":"{{tag}}","html_url":"https://github.com/Planstash/Planstash/releases/tag/{{tag}}","draft":{{(draft ? "true" : "false")}}}""";

    private static Task<UpdateInfo?> Check(Fake fake, bool prereleases = false) =>
        new GitHubUpdateChecker(new HttpClient(fake), "1.2.0").CheckAsync(prereleases);

    [Theory]
    [InlineData("1.2.1", "1.2.0", true)]
    [InlineData("v2.0", "1.9.9", true)]
    [InlineData("1.2.0", "1.2.0", false)]
    [InlineData("1.2.0", "1.2.0-beta.1", true)]
    [InlineData("1.2.0-beta.10", "1.2.0-beta.2", true)]
    [InlineData("nightly", "1.0.0", false)]
    public void VersionsAreOrderedSemantically(string candidate, string current, bool newer) =>
        Assert.Equal(newer, ReleaseVersion.IsNewer(candidate, current));

    [Fact]
    public async Task ReportsANewerReleaseAndNamesOnlyTheProgram()
    {
        var fake = new Fake(_ => Json(Release("v1.3.0")));

        Assert.Equal("1.3.0", (await Check(fake))!.Version);
        Assert.Equal("https://api.github.com/repos/Planstash/Planstash/releases/latest planstash/1.2.0", Assert.Single(fake.Requests));
    }

    [Fact]
    public async Task FailuresAreSilent()
    {
        Assert.Null(await Check(new Fake(_ => new(HttpStatusCode.NotFound))));
        Assert.Null(await Check(new Fake(_ => new(HttpStatusCode.Forbidden))));
        Assert.Null(await Check(new Fake(_ => throw new TaskCanceledException())));
        Assert.Null(await Check(new Fake(_ => throw new HttpRequestException())));
        Assert.Null(await Check(new Fake(_ => Json("not json"))));
        Assert.Null(await Check(new Fake(_ => Json(Release("v1.1.0")))));
    }

    [Fact]
    public async Task PreReleasesAreOfferedOnlyWhenAskedAndDraftsNever()
    {
        var list = $"[{Release("v9.0.0", draft: true)},{Release("v1.4.0-beta.1")},{Release("v1.3.0")}]";

        Assert.Equal("1.4.0-beta.1", (await Check(new Fake(_ => Json(list)), prereleases: true))!.Version);
    }

    private sealed class Counting : IUpdateChecker
    {
        public int Calls { get; private set; }

        public Task<UpdateInfo?> CheckAsync(bool includePrereleases, CancellationToken cancellation = default)
        {
            Calls++;
            return Task.FromResult<UpdateInfo?>(new("9.0.0", "https://github.com/x"));
        }
    }

    [Fact]
    public async Task OffAsksNothingDailyAsksOnceADayAndASkippedVersionStaysQuiet()
    {
        var checker = new Counting();
        var settings = new JsonSettingsStore(Path.Combine(_temp, "settings.json")) { UpdateInterval = UpdateInterval.Off };
        var updates = new UpdatesViewModel(checker, settings);
        await updates.CheckIfDueAsync(atStartup: true);
        Assert.Equal(0, checker.Calls);

        settings.UpdateInterval = UpdateInterval.Daily;
        await updates.CheckIfDueAsync(atStartup: true);
        await updates.CheckIfDueAsync(atStartup: false);
        Assert.Equal(1, checker.Calls);
        Assert.NotNull(updates.Banner);

        updates.SkipCommand.Execute(null);
        settings.LastUpdateCheckUtc = DateTime.UtcNow.AddDays(-2);
        await updates.CheckIfDueAsync(atStartup: false);
        Assert.Null(updates.Banner);
    }
}
