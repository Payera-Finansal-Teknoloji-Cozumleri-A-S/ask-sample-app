// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Net;
using Payera.Ask.Client;
using Payera.Ask.SampleApp.Services;

namespace Payera.Ask.SampleApp.Tests;

/// <summary>Yeni sürüm denetimi: GitHub'ın sürüm listesi okunur, çalışan sürümden yenileri bulunur.</summary>
public sealed class UpdateCheckerTests
{
    private static readonly UpdateSource Source = new("payera", "ask-sample-app");
    private static readonly Version Current = new(1, 0, 2);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Source_is_read_from_the_repository_address()
    {
        Assert.Equal(Source, UpdateSource.FromRepositoryUrl("https://github.com/payera/ask-sample-app"));
        Assert.Equal(Source, UpdateSource.FromRepositoryUrl("https://github.com/payera/ask-sample-app.git"));
        Assert.Equal(Source, UpdateSource.FromRepositoryUrl("https://github.com/payera/ask-sample-app/"));

        Assert.Null(UpdateSource.FromRepositoryUrl("https://gitlab.example.com/payera/ask-sample-app"));
        Assert.Null(UpdateSource.FromRepositoryUrl("http://github.com/payera/ask-sample-app"));
        Assert.Null(UpdateSource.FromRepositoryUrl("https://github.com/payera"));
        Assert.Null(UpdateSource.FromRepositoryUrl("https://github.com/payera/ask-sample-app/releases"));
        Assert.Null(UpdateSource.FromRepositoryUrl(""));
        Assert.Null(UpdateSource.FromRepositoryUrl(null));
    }

    /// <summary>Directory.Build.props'taki RepositoryUrl derlemeye taşınır ve uygulamanın baktığı depo olur.</summary>
    [Fact]
    public void Product_repository_is_a_github_repository()
    {
        var source = UpdateSource.FromRepositoryUrl(ProductInfo.RepositoryUrl);

        Assert.NotNull(source);
        Assert.Equal($"https://api.github.com/repos/{source.Owner}/{source.Repository}/releases?per_page=30", source.ReleasesApi);
        Assert.Equal($"{ProductInfo.RepositoryUrl}/releases", source.ReleasesPage);
    }

    [Theory]
    [InlineData("v1.0.3", "1.0.3")]
    [InlineData("1.0.3", "1.0.3")]
    [InlineData("V2.1", "2.1.0")]
    [InlineData(" v1.2.3 ", "1.2.3")]
    [InlineData("1.0.3.7", "1.0.3")]
    public void Tag_is_read_as_a_version(string tag, string expected)
    {
        Assert.True(UpdateChecker.TryParseVersion(tag, out var version));
        Assert.Equal(expected, version.ToString(3));
    }

    [Theory]
    [InlineData("v1.0.3-beta")]
    [InlineData("surum-3")]
    [InlineData("v1")]
    [InlineData("")]
    [InlineData(null)]
    public void Tag_that_is_not_a_version_is_refused(string? tag) =>
        Assert.False(UpdateChecker.TryParseVersion(tag, out _));

    [Fact]
    public async Task Newer_releases_are_offered_newest_first()
    {
        var checker = Checker(Releases(Release("v1.0.1"), Release("v1.0.3"), Release("v1.0.2"), Release("v1.0.10"), Release("v1.1.0")));

        var update = await checker.CheckAsync(Current, "win-x64", Token);

        Assert.NotNull(update);
        Assert.Equal(["1.1.0", "1.0.10", "1.0.3"], update.Releases.Select(release => release.VersionText));
        Assert.Equal("1.1.0", update.Latest.VersionText);
        Assert.Equal(Current, update.Current);
    }

    [Fact]
    public async Task Nothing_is_offered_when_the_running_version_is_the_latest()
    {
        var checker = Checker(Releases(Release("v1.0.1"), Release("v1.0.2")));

        Assert.Null(await checker.CheckAsync(Current, "win-x64", Token));
        Assert.Null(await Checker("[]").CheckAsync(Current, "win-x64", Token));
    }

    [Fact]
    public async Task Drafts_prereleases_and_other_tags_are_skipped()
    {
        var checker = Checker(Releases(
            Release("v1.0.5", draft: true),
            Release("v1.0.4", prerelease: true),
            Release("v1.1.0-beta1"),
            Release("deneme"),
            Release("v1.0.3"),
            Release("1.0.3")));

        var update = await checker.CheckAsync(Current, "win-x64", Token);

        Assert.NotNull(update);
        Assert.Equal(["1.0.3"], update.Releases.Select(release => release.VersionText));
    }

    [Fact]
    public async Task Release_carries_notes_page_date_and_this_platforms_package()
    {
        var digest = new string('a', 64);
        var json = Releases(Release("v1.0.3", body: "- Birinci\n- İkinci", assets:
        [
            Asset("AskSampleApp-1.0.3-osx-arm64.zip", 111, null),
            Asset("AskSampleApp-1.0.3-win-x64.zip", 60_462_753, $"sha256:{digest}"),
        ]));

        var windows = (await Checker(json).CheckAsync(Current, "win-x64", Token))!.Latest;
        var mac = (await Checker(json).CheckAsync(Current, "osx-arm64", Token))!.Latest;
        var linux = (await Checker(json).CheckAsync(Current, "linux-x64", Token))!.Latest;

        Assert.Equal("- Birinci\n- İkinci", windows.Notes);
        Assert.Equal("https://github.com/payera/ask-sample-app/releases/tag/v1.0.3", windows.PageUrl);
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 9, 30, 0, TimeSpan.Zero), windows.PublishedAt);
        Assert.Equal(
            new ReleasePackage("AskSampleApp-1.0.3-win-x64.zip",
                "https://github.com/payera/ask-sample-app/releases/download/v1.0.3/AskSampleApp-1.0.3-win-x64.zip", 60_462_753, digest),
            windows.Package);
        Assert.Equal(111, mac.Package!.Size);
        Assert.Null(mac.Package.Sha256);
        Assert.Null(linux.Package); // Bu platform için paket yüklenmemiş: sürüm yine de duyurulur.
    }

    /// <summary>Sürümde yalnızca uygulamayı içeren paket de durur; güncelleme onu değil tam paketi kurar.</summary>
    [Fact]
    public async Task Application_only_package_is_not_taken_for_the_update_package()
    {
        var json = Releases(Release("v1.0.3", assets:
        [
            Asset("AskSampleApp-1.0.3-win-x64-uygulama.zip", 47_000_000, null),
            Asset("AskSampleApp-1.0.3-win-x64.zip", 60_462_753, null),
        ]));

        var release = (await Checker(json).CheckAsync(Current, "win-x64", Token))!.Latest;

        Assert.Equal("AskSampleApp-1.0.3-win-x64.zip", release.Package!.Name);
    }

    /// <summary>Paket ve sayfa adresi yalnızca kendi depomuzdan kabul edilir.</summary>
    [Fact]
    public async Task Addresses_outside_the_repository_are_not_trusted()
    {
        var json = """
            [{
              "tag_name": "v1.0.3", "html_url": "https://example.com/sahte",
              "assets": [{ "name": "AskSampleApp-1.0.3-win-x64.zip", "size": 10,
                           "browser_download_url": "https://example.com/AskSampleApp-1.0.3-win-x64.zip" }]
            }]
            """;

        var release = (await Checker(json).CheckAsync(Current, "win-x64", Token))!.Latest;

        Assert.Null(release.Package);
        Assert.Equal("https://github.com/payera/ask-sample-app/releases", release.PageUrl);
    }

    [Fact]
    public async Task Request_goes_to_the_releases_api_of_the_repository()
    {
        var http = new FakeHttp(_ => Json("[]"));
        using var client = new HttpClient(http);

        await new UpdateChecker(Source, client).CheckAsync(Current, "win-x64", Token);

        var request = Assert.Single(http.Requests);
        Assert.Equal("https://api.github.com/repos/payera/ask-sample-app/releases?per_page=30", request);
    }

    /// <summary>Kasa bilgisayarı dış ağa kapalı olabilir: sorgu başarısızsa uygulama etkilenmez.</summary>
    [Theory]
    [InlineData("offline")]
    [InlineData("timeout")]
    [InlineData("rate-limit")]
    [InlineData("not-found")]
    [InlineData("not-json")]
    [InlineData("not-a-list")]
    [InlineData("odd-shapes")]
    public async Task Failed_query_means_no_update(string failure)
    {
        var checker = new UpdateChecker(Source, new HttpClient(new FakeHttp(_ => failure switch
        {
            "offline" => throw new HttpRequestException("Ad çözülemedi"),
            "timeout" => throw new TaskCanceledException("Zaman aşımı"),
            "rate-limit" => new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("""{"message":"API rate limit exceeded"}""") },
            "not-found" => new HttpResponseMessage(HttpStatusCode.NotFound),
            "not-json" => Json("<html>vekil sunucu giriş sayfası</html>"),
            "not-a-list" => Json("""{"message":"beklenmeyen"}"""),
            _ => Json("""[null, 7, "v9.9.9", {"tag_name": 5}, {"tag_name": "v9.9.9", "draft": true, "assets": "yok"}]"""),
        })));

        Assert.Null(await checker.CheckAsync(Current, "win-x64", Token));
    }

    [Fact]
    public async Task Cancelling_the_query_is_reported_to_the_caller()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var checker = new UpdateChecker(Source, new HttpClient(new FakeHttp(_ => Json("[]"))));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => checker.CheckAsync(Current, "win-x64", cancelled.Token));
    }

    private static UpdateChecker Checker(string json) => new(Source, new HttpClient(new FakeHttp(_ => Json(json))));

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json) };

    private static string Releases(params string[] releases) => $"[{string.Join(",", releases)}]";

    private static string Release(string tag, string body = "", bool draft = false, bool prerelease = false, string[]? assets = null) => $$"""
        {
          "tag_name": "{{tag}}", "name": "Sürüm", "draft": {{(draft ? "true" : "false")}}, "prerelease": {{(prerelease ? "true" : "false")}},
          "html_url": "https://github.com/payera/ask-sample-app/releases/tag/{{tag}}",
          "published_at": "2026-12-16T09:30:00Z",
          "body": {{System.Text.Json.JsonSerializer.Serialize(body)}},
          "assets": [{{string.Join(",", assets ?? [])}}]
        }
        """;

    private static string Asset(string name, long size, string? digest) => $$"""
        {
          "name": "{{name}}", "size": {{size}}, "digest": {{(digest is null ? "null" : $"\"{digest}\"")}},
          "browser_download_url": "https://github.com/payera/ask-sample-app/releases/download/v1.0.3/{{name}}"
        }
        """;
}

/// <summary>Ağa çıkmadan yanıt veren HTTP işleyicisi; gelen adresleri kaydeder.</summary>
internal sealed class FakeHttp(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<string> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Requests.Add(request.RequestUri!.ToString());
        return Task.FromResult(respond(request));
    }
}
