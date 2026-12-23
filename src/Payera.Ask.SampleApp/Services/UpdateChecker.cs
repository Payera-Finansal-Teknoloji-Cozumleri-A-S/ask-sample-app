// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Payera.Ask.SampleApp.Services;

/// <summary>Sürümlerin yayımlandığı GitHub deposu ve oradaki adresler.</summary>
public sealed record UpdateSource(string Owner, string Repository)
{
    /// <summary>
    /// Depo adresinden (<c>https://github.com/sahip/depo</c>) kaynak kurar; adres bir GitHub deposu değilse <c>null</c>.
    /// Adres <c>Directory.Build.props</c>'taki <c>RepositoryUrl</c>'den gelir (<c>ProductInfo.RepositoryUrl</c>).
    /// </summary>
    public static UpdateSource? FromRepositoryUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        var parts = uri.AbsolutePath.Trim('/').Split('/');
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
        {
            return null;
        }
        var repository = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1][..^4] : parts[1];
        return repository.Length == 0 ? null : new UpdateSource(parts[0], repository);
    }

    /// <summary>Yayımlanmış sürümlerin listesi (GitHub REST API; kimlik gerektirmez).</summary>
    public string ReleasesApi => $"https://api.github.com/repos/{Owner}/{Repository}/releases?per_page=30";

    /// <summary>Sürüm paketlerinin indirme adresi bununla başlar; başka adresten paket indirilmez.</summary>
    public string DownloadPrefix => $"{RepositoryPage}/releases/download/";

    /// <summary>Sürümlerin tarayıcıda açılan sayfası.</summary>
    public string ReleasesPage => $"{RepositoryPage}/releases";

    private string RepositoryPage => $"https://github.com/{Owner}/{Repository}";

    /// <summary>Adres bu deponun sayfalarından biri mi (tarayıcıda yalnızca bunlar açılır).</summary>
    public bool Owns(string? url) =>
        url is not null && url.StartsWith(RepositoryPage + "/", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Bir sürümün bu bilgisayara uygun hazır paketi (<c>AskSampleApp-1.0.3-win-x64.zip</c>).</summary>
/// <param name="Name">Dosya adı.</param>
/// <param name="Url">İndirme adresi.</param>
/// <param name="Size">Bayt cinsinden boyut.</param>
/// <param name="Sha256">GitHub'ın bildirdiği SHA-256 özeti (onaltılık); bildirmediyse <c>null</c>.</param>
public sealed record ReleasePackage(string Name, string Url, long Size, string? Sha256);

/// <summary>Yayımlanmış bir sürüm.</summary>
/// <param name="Version">Sürüm numarası (etiketten: <c>v1.0.3</c>).</param>
/// <param name="Notes">Sürüm notu (Markdown). CHANGELOG.md'deki o sürümün bölümüdür.</param>
/// <param name="PageUrl">Sürümün GitHub'daki sayfası.</param>
/// <param name="PublishedAt">Yayım tarihi.</param>
/// <param name="Package">Bu bilgisayara uygun hazır paket; bu platform için paket yüklenmediyse <c>null</c>.</param>
public sealed record ReleaseInfo(Version Version, string Notes, string PageUrl, DateTimeOffset? PublishedAt, ReleasePackage? Package)
{
    /// <summary>Örnek: <c>1.0.3</c>.</summary>
    public string VersionText => Version.ToString(3);
}

/// <summary>Çalışan sürümden yeni olan sürümler; en yenisi başta.</summary>
public sealed record AvailableUpdate(Version Current, IReadOnlyList<ReleaseInfo> Releases)
{
    /// <summary>Kurulacak sürüm: en yenisi.</summary>
    public ReleaseInfo Latest => Releases[0];
}

/// <summary>
/// Yeni sürüm var mı diye GitHub'daki yayımlanmış sürümlere bakar. Yalnızca sürüm listesini okur; cihaz, lisans ya da
/// bilgisayarla ilgili hiçbir bilgi göndermez. İnternet yoksa ya da GitHub yanıt vermezse sessizce "güncelleme yok" der:
/// kasa bilgisayarı dış ağa kapalı olabilir ve bu, uygulamayı hiçbir biçimde engellememelidir.
/// </summary>
public sealed class UpdateChecker(UpdateSource source, HttpClient http)
{
    /// <summary>Bu uygulamanın çalıştığı platform. Örnek: <c>win-x64</c>, <c>osx-arm64</c>.</summary>
    public static string CurrentRuntime => RuntimeInformation.RuntimeIdentifier;

    /// <summary>Hazır paketin adı; <c>scripts/Publish.ps1</c> ile aynı kural.</summary>
    public static string PackageName(Version version, string runtime) => $"AskSampleApp-{version.ToString(3)}-{runtime}.zip";

    /// <summary>
    /// <paramref name="current"/> sürümünden yeni yayımlanmış sürümleri getirir.
    /// </summary>
    /// <returns>Yeni sürümler; yoksa ya da sorgulanamadıysa <c>null</c>.</returns>
    public async Task<AvailableUpdate?> CheckAsync(Version current, string runtime, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, source.ReleasesApi);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null; // 403/429: saatlik sorgu sınırı; 404: depo henüz yayımlanmadı.
            }
            var newer = Parse(await response.Content.ReadAsStringAsync(cancellationToken), runtime)
                .Where(release => release.Version > current)
                .OrderByDescending(release => release.Version)
                .ToList();
            return newer.Count == 0 ? null : new AvailableUpdate(current, newer);
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or IOException
            || (error is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null; // Ağ yok, zaman aşımı ya da beklenmeyen yanıt.
        }
    }

    /// <summary>
    /// GitHub'ın sürüm listesini okur. Taslaklar, ön sürümler ve etiketi sürüm numarası olmayanlar atlanır.
    /// </summary>
    /// <exception cref="JsonException">Yanıt JSON değil.</exception>
    public IReadOnlyList<ReleaseInfo> Parse(string json, string runtime)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }
        var releases = new List<ReleaseInfo>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || Flag(item, "draft") || Flag(item, "prerelease")
                || !TryParseVersion(Text(item, "tag_name"), out var version)
                || releases.Any(release => release.Version == version))
            {
                continue;
            }
            var page = Text(item, "html_url");
            var published = DateTimeOffset.TryParse(Text(item, "published_at"), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var date) ? date : (DateTimeOffset?)null;
            releases.Add(new ReleaseInfo(version, Text(item, "body") ?? "", source.Owns(page) ? page! : source.ReleasesPage,
                published, FindPackage(item, PackageName(version, runtime))));
        }
        return releases;
    }

    /// <summary>Etiketi ya da sürüm metnini (<c>v1.0.3</c>, <c>1.0.3</c>) üç haneli sürüme çevirir.</summary>
    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0);
        var number = text?.Trim().TrimStart('v', 'V');
        if (!Version.TryParse(number, out var parsed))
        {
            return false;
        }
        // "1.0" ile "1.0.0" aynı sürümdür; System.Version eksik haneyi -1 sayar.
        version = new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0));
        return true;
    }

    private ReleasePackage? FindPackage(JsonElement release, string name)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.ValueKind != JsonValueKind.Object
                || !string.Equals(Text(asset, "name"), name, StringComparison.OrdinalIgnoreCase)
                || Text(asset, "browser_download_url") is not { } url
                || !url.StartsWith(source.DownloadPrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var size = asset.TryGetProperty("size", out var value) && value.TryGetInt64(out var bytes) ? bytes : 0;
            // GitHub özeti "sha256:<64 onaltılık hane>" biçiminde verir.
            var digest = Text(asset, "digest");
            var sha256 = digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                && digest.Length == 7 + 64 ? digest[7..] : null;
            return new ReleasePackage(name, url, size, sha256);
        }
        return null;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
