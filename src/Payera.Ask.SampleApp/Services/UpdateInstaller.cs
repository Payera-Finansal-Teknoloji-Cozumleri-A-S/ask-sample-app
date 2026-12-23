// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Payera.Ask.SampleApp.Services;

/// <summary>Güncelleme kurulamadı. <see cref="Exception.Message"/> kullanıcıya gösterilecek açıklamadır.</summary>
public sealed class UpdateException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>İndirme ilerlemesi, bayt olarak. <see cref="Total"/> bilinmiyorsa 0.</summary>
public readonly record struct DownloadProgress(long Received, long Total);

/// <summary>
/// Yeni sürümün hazır paketini indirir, doğrular ve çalışan kopyanın YANINA, kendi klasörüne kurar
/// (<c>AskSampleApp-1.0.3-win-x64</c>). Çalışan kopyanın klasörüne dokunmaz.
/// </summary>
/// <remarks>
/// Neden yerinde değiştirmiyor: paket yalnızca exe değildir; içinde yazılım evinin açıp değiştirmiş olabileceği
/// kaynak kod (<c>Kaynak/</c>) ve örnekler (<c>Entegrasyon/</c>) vardır. Üzerine yazmak o emeği siler. Ayrı klasörde
/// eski ve yeni sürüm karışmaz; klasörün adı içindeki sürümü söyler. Ayarlar ve kayıtlı lisans anahtarı kullanıcı
/// klasöründe durduğu için (<see cref="SettingsStore"/>) yeni sürüme kendiliğinden geçer.
/// </remarks>
public sealed class UpdateInstaller
{
    private const string AppName = "AskSampleApp";

    /// <summary>Bu kadar süre hiç veri gelmezse indirme bırakılır.</summary>
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

    private readonly UpdateSource _source;
    private readonly HttpClient _http;
    private readonly string? _appDirectory;
    private readonly string _runtime;

    /// <summary>Çalışan uygulamaya göre kurar.</summary>
    public UpdateInstaller(UpdateSource source, HttpClient http)
        : this(source, http, PackageDirectory(Environment.ProcessPath), UpdateChecker.CurrentRuntime)
    {
    }

    /// <param name="source">Paketlerin indirildiği depo.</param>
    /// <param name="http">İndirmede kullanılan istemci.</param>
    /// <param name="appDirectory">Çalışan hazır paketin klasörü; kaynak koddan çalışılıyorsa <c>null</c>.</param>
    /// <param name="runtime">Platform (ör. <c>win-x64</c>); klasör adına girer.</param>
    public UpdateInstaller(UpdateSource source, HttpClient http, string? appDirectory, string runtime)
    {
        _source = source;
        _http = http;
        _appDirectory = appDirectory is null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDirectory));
        _runtime = runtime;
    }

    /// <summary>Uygulamanın dosya adı: Windows'ta <c>AskSampleApp.exe</c>, diğerlerinde <c>AskSampleApp</c>.</summary>
    public static string ExecutableFile => OperatingSystem.IsWindows() ? $"{AppName}.exe" : AppName;

    /// <summary>GitHub'a giden istekler için istemci: kısa zaman aşımı, sistemin vekil sunucusu, uygulama adı ve sürümü.</summary>
    public static HttpClient CreateHttpClient(string version)
    {
        // Şirket ağlarında vekil sunucu Windows oturumuyla kimlik ister.
        var client = new HttpClient(new HttpClientHandler { DefaultProxyCredentials = CredentialCache.DefaultCredentials })
        {
            Timeout = TimeSpan.FromSeconds(15),
        };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(AppName, version)); // GitHub API zorunlu tutar.
        return client;
    }

    /// <summary>
    /// Uygulama hazır paketten çalışıyorsa klasörü; kaynak koddan (<c>dotnet run</c>, IDE) çalışıyorsa <c>null</c>.
    /// Hazır pakette derleme exe'nin içindedir (tek dosya); yanında <c>AskSampleApp.dll</c> varsa bu bir geliştirme
    /// derlemesidir ve oraya paket kurulmaz.
    /// </summary>
    public static string? PackageDirectory(string? processPath)
    {
        if (processPath is null || !Path.GetFileNameWithoutExtension(processPath).Equals(AppName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        var directory = Path.GetDirectoryName(processPath);
        return directory is null || File.Exists(Path.Combine(directory, $"{AppName}.dll")) ? null : directory;
    }

    /// <summary>Sürüm bu uygulamanın içinden kurulabilir mi: hazır paketten çalışılıyor ve bu platformun paketi yayımlanmış.</summary>
    public bool CanInstall(ReleaseInfo release) => _appDirectory is not null && release.Package is not null;

    /// <summary>
    /// Sürümün kurulacağı klasör; kaynak koddan çalışılıyorsa <c>null</c>. Paket kendi klasörüne açılmışsa
    /// (<c>AskSampleApp-1.0.2-win-x64</c>) yeni sürüm onun yanına, başka dosyaların arasına açılmışsa (ör. İndirilenler)
    /// uygulamanın bulunduğu klasörün içine kurulur.
    /// </summary>
    public string? TargetDirectory(ReleaseInfo release)
    {
        if (_appDirectory is null)
        {
            return null;
        }
        var name = $"{AppName}-{release.VersionText}-{_runtime}";
        var parent = Path.GetFileName(_appDirectory).StartsWith($"{AppName}-", StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(_appDirectory)
            : null;
        var target = Path.Combine(parent ?? _appDirectory, name);
        // Çalışan kopyanın klasörü yeni sürümün adını taşıyorsa (elle adlandırılmış) içine kurulur.
        return target.Equals(_appDirectory, StringComparison.OrdinalIgnoreCase) ? Path.Combine(_appDirectory, name) : target;
    }

    /// <summary>Sürüm daha önce kurulduysa uygulamasının yolu; kurulmadıysa <c>null</c>.</summary>
    public string? InstalledExecutable(ReleaseInfo release)
    {
        if (TargetDirectory(release) is not { } target)
        {
            return null;
        }
        var executable = Path.Combine(target, ExecutableFile);
        return File.Exists(executable) ? executable : null;
    }

    /// <summary>
    /// Sürümü indirir, doğrular ve <see cref="TargetDirectory"/> klasörüne kurar. Daha önce kurulduysa indirmez.
    /// Yarıda kalırsa (vazgeçme, hata) geride yarım klasör bırakmaz.
    /// </summary>
    /// <returns>Kurulan uygulamanın yolu.</returns>
    /// <exception cref="UpdateException">Paket indirilemedi, doğrulanamadı ya da klasöre yazılamadı.</exception>
    /// <exception cref="OperationCanceledException">Vazgeçildi.</exception>
    public async Task<string> InstallAsync(ReleaseInfo release, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken)
    {
        if (InstalledExecutable(release) is { } installed)
        {
            return installed;
        }
        if (TargetDirectory(release) is not { } target || release.Package is not { } package)
        {
            throw new UpdateException("Bu sürüm uygulamanın içinden kurulamıyor. Paketi sürüm sayfasından indirin.");
        }
        // Paket yalnızca bu deponun sürüm dosyalarından indirilir.
        if (!package.Url.StartsWith(_source.DownloadPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new UpdateException("Paketin adresi beklenen depoda değil; indirilmedi.");
        }
        if (Directory.Exists(target) || File.Exists(target))
        {
            throw new UpdateException($"\"{target}\" zaten var ama içinde uygulama yok. Silip ya da adını değiştirip yeniden deneyin.");
        }

        // Her şey hedefin yanındaki geçici klasörde hazırlanır; hedef klasör ancak paket eksiksiz açıldıktan sonra,
        // tek bir yeniden adlandırmayla ortaya çıkar. Böylece yarım kurulum "kurulu" sanılmaz.
        var work = $"{target}.indiriliyor";
        try
        {
            try
            {
                Delete(work);
                Directory.CreateDirectory(work);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new UpdateException(
                    $"\"{Path.GetDirectoryName(target)}\" klasörüne yazılamıyor. Paketi sürüm sayfasından indirip başka bir klasöre açın.", error);
            }

            var archive = Path.Combine(work, package.Name);
            await DownloadAsync(package, archive, progress, cancellationToken);

            var content = Path.Combine(work, "paket");
            await Task.Run(() => ZipFile.ExtractToDirectory(archive, content), cancellationToken);
            if (!File.Exists(Path.Combine(content, ExecutableFile)))
            {
                throw new UpdateException($"İndirilen pakette {ExecutableFile} yok; kurulmadı.");
            }
            if (!OperatingSystem.IsWindows())
            {
                MarkExecutable(content);
            }
            cancellationToken.ThrowIfCancellationRequested(); // Paket açılırken vazgeçildiyse kurulmaz.
            Directory.Move(content, target);
            return Path.Combine(target, ExecutableFile);
        }
        catch (HttpRequestException error)
        {
            throw new UpdateException("Paket indirilemedi. İnternet bağlantısını denetleyip yeniden deneyin.", error);
        }
        catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateException("GitHub yanıt vermedi (zaman aşımı). Yeniden deneyin.", error);
        }
        catch (InvalidDataException error)
        {
            throw new UpdateException("İndirilen paket açılamadı (bozuk zip). Yeniden deneyin.", error);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new UpdateException($"Yeni sürüm kurulamadı: {error.Message}", error);
        }
        finally
        {
            try
            {
                Delete(work);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Geçici klasör silinemediyse bir sonraki denemede silinir.
            }
        }
    }

    /// <summary>Kurulan sürümü başlatır. Çağıran ardından bu uygulamayı kapatır.</summary>
    /// <exception cref="UpdateException">Uygulama başlatılamadı.</exception>
    public static void Launch(string executable)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(executable)
            {
                WorkingDirectory = Path.GetDirectoryName(executable) ?? "",
                UseShellExecute = false,
            });
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        {
            throw new UpdateException($"Yeni sürüm başlatılamadı: {error.Message} Klasörden elle açın: {executable}", error);
        }
    }

    private async Task DownloadAsync(ReleasePackage package, string path, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken)
    {
        const string mismatch = "İndirilen paket yayımlananla aynı değil (boyut ya da özet uyuşmuyor); kurulmadı. Yeniden deneyin.";

        using var response = await _http.GetAsync(package.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new UpdateException($"Paket indirilemedi (HTTP {(int)response.StatusCode}). Yeniden deneyin.");
        }
        var total = package.Size > 0 ? package.Size : response.Content.Headers.ContentLength ?? 0;
        long received = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            var buffer = new byte[81920];
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            while (true)
            {
                int read;
                stall.CancelAfter(StallTimeout);
                try
                {
                    read = await input.ReadAsync(buffer, stall.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new UpdateException($"İndirme durdu: {StallTimeout.TotalSeconds:0} saniyedir veri gelmiyor. Yeniden deneyin.");
                }
                if (read == 0)
                {
                    break;
                }
                received += read;
                if (package.Size > 0 && received > package.Size)
                {
                    throw new UpdateException(mismatch); // Bildirilenden büyük: sonuna kadar indirilmez.
                }
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                hash.AppendData(buffer, 0, read);
                progress?.Report(new DownloadProgress(received, total));
            }
        }

        if ((package.Size > 0 && received != package.Size)
            || (package.Sha256 is { } expected && !Convert.ToHexString(hash.GetHashAndReset()).Equals(expected, StringComparison.OrdinalIgnoreCase)))
        {
            throw new UpdateException(mismatch);
        }
    }

    /// <summary>
    /// Zip, Windows'ta paketlendiğinde çalıştırma iznini taşımaz; macOS ve Linux'ta uygulamalara yeniden verilir.
    /// </summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static void MarkExecutable(string directory)
    {
        foreach (var name in new[] { AppName, "AskSimulator" })
        {
            var path = Path.Combine(directory, name);
            if (File.Exists(path))
            {
                File.SetUnixFileMode(path, File.GetUnixFileMode(path)
                    | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
            }
        }
    }

    private static void Delete(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
