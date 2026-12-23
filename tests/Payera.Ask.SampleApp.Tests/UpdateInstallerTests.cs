// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using Payera.Ask.SampleApp.Services;

namespace Payera.Ask.SampleApp.Tests;

/// <summary>
/// Güncelleme kurulumu: paket indirilir, doğrulanır ve çalışan kopyanın yanına kendi klasörüne açılır.
/// Testler gerçek dosya sistemi üzerinde, geçici bir klasörde çalışır; ağa çıkmaz.
/// </summary>
public sealed class UpdateInstallerTests : IDisposable
{
    private const string PackageUrl = "https://github.com/payera/ask-sample-app/releases/download/v1.0.3/AskSampleApp-1.0.3-win-x64.zip";

    private static readonly UpdateSource Source = new("payera", "ask-sample-app");

    private readonly string _root = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), $"ask-update-{Guid.NewGuid():N}")).FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task Installs_next_to_the_running_package_and_leaves_it_untouched()
    {
        var app = PackageFolder("AskSampleApp-1.0.2-win-x64");
        File.WriteAllText(Path.Combine(app, "Kaynak.txt"), "yazılım evinin değiştirdiği dosya");
        var zip = Zip((UpdateInstaller.ExecutableFile, "yeni uygulama"), ("Entegrasyon/Payera.Ask.Client.1.0.3.nupkg", "paket"));
        var http = new FakeHttp(_ => Serve(zip));
        var installer = Installer(http, app);
        var release = Release(zip);
        var reported = new List<DownloadProgress>();

        Assert.True(installer.CanInstall(release));
        Assert.Null(installer.InstalledExecutable(release));
        var executable = await installer.InstallAsync(release, new Collect(reported), Token);

        var target = Path.Combine(_root, "AskSampleApp-1.0.3-win-x64");
        Assert.Equal(target, installer.TargetDirectory(release));
        Assert.Equal(Path.Combine(target, UpdateInstaller.ExecutableFile), executable);
        Assert.Equal(executable, installer.InstalledExecutable(release));
        Assert.Equal("yeni uygulama", File.ReadAllText(executable));
        Assert.Equal("paket", File.ReadAllText(Path.Combine(target, "Entegrasyon", "Payera.Ask.Client.1.0.3.nupkg")));
        Assert.Equal(new DownloadProgress(zip.Length, zip.Length), reported[^1]);
        Assert.Equal([PackageUrl], http.Requests);

        // Eski sürümün klasörü olduğu gibi durur; geçici klasör kalmaz.
        Assert.Equal("yazılım evinin değiştirdiği dosya", File.ReadAllText(Path.Combine(app, "Kaynak.txt")));
        Assert.Equal(
            ["AskSampleApp-1.0.2-win-x64", "AskSampleApp-1.0.3-win-x64"],
            Directory.GetFileSystemEntries(_root).Select(Path.GetFileName).Order());
    }

    /// <summary>Paket başka dosyaların arasına açılmışsa (İndirilenler, Masaüstü) yeni sürüm üst klasöre saçılmaz.</summary>
    [Fact]
    public async Task Installs_inside_a_folder_that_is_not_a_package_folder()
    {
        var app = PackageFolder("Indirilenler");
        var zip = Zip((UpdateInstaller.ExecutableFile, "yeni"));

        var executable = await Installer(new FakeHttp(_ => Serve(zip)), app).InstallAsync(Release(zip), null, Token);

        Assert.Equal(Path.Combine(app, "AskSampleApp-1.0.3-win-x64", UpdateInstaller.ExecutableFile), executable);
    }

    [Fact]
    public async Task Installed_release_is_not_downloaded_again()
    {
        var app = PackageFolder("AskSampleApp-1.0.2-win-x64");
        var zip = Zip((UpdateInstaller.ExecutableFile, "yeni"));
        var http = new FakeHttp(_ => Serve(zip));
        var installer = Installer(http, app);

        var first = await installer.InstallAsync(Release(zip), null, Token);
        var second = await installer.InstallAsync(Release(zip), null, Token);

        Assert.Equal(first, second);
        Assert.Single(http.Requests);
    }

    [Theory]
    [InlineData("digest")]
    [InlineData("shorter")]
    [InlineData("longer")]
    [InlineData("no-application")]
    [InlineData("not-a-zip")]
    [InlineData("http-404")]
    [InlineData("offline")]
    [InlineData("timeout")]
    public async Task Package_that_cannot_be_verified_is_not_installed(string problem)
    {
        var app = PackageFolder("AskSampleApp-1.0.2-win-x64");
        var zip = Zip((UpdateInstaller.ExecutableFile, "yeni"));
        var release = problem switch
        {
            "digest" => Release(zip, sha256: new string('0', 64)),
            "shorter" => Release(zip, size: zip.Length + 1, sha256: null),
            "longer" => Release(zip, size: zip.Length - 1, sha256: null),
            _ => Release(zip),
        };
        var served = problem switch
        {
            "no-application" => Zip(("BENIOKU.txt", "uygulama yok")),
            "not-a-zip" => "zip değil"u8.ToArray(),
            _ => zip,
        };
        if (problem is "no-application" or "not-a-zip")
        {
            release = Release(served);
        }
        var installer = Installer(new FakeHttp(_ => problem switch
        {
            "http-404" => new HttpResponseMessage(HttpStatusCode.NotFound),
            "offline" => throw new HttpRequestException("Bağlantı yok"),
            "timeout" => throw new TaskCanceledException("Zaman aşımı"),
            _ => Serve(served),
        }), app);

        var error = await Assert.ThrowsAsync<UpdateException>(() => installer.InstallAsync(release, null, Token));

        Assert.NotEmpty(error.Message);
        Assert.Null(installer.InstalledExecutable(release));
        Assert.Equal(["AskSampleApp-1.0.2-win-x64"], Directory.GetFileSystemEntries(_root).Select(Path.GetFileName));
    }

    /// <summary>Paket yalnızca kendi depomuzun sürüm dosyalarından indirilir.</summary>
    [Fact]
    public async Task Package_from_another_address_is_refused_without_a_request()
    {
        var app = PackageFolder("AskSampleApp-1.0.2-win-x64");
        var zip = Zip((UpdateInstaller.ExecutableFile, "yeni"));
        var http = new FakeHttp(_ => Serve(zip));
        var release = Release(zip) with
        {
            Package = new ReleasePackage("AskSampleApp-1.0.3-win-x64.zip", "https://example.com/AskSampleApp-1.0.3-win-x64.zip", zip.Length, null),
        };

        await Assert.ThrowsAsync<UpdateException>(() => Installer(http, app).InstallAsync(release, null, Token));

        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task Cancelling_leaves_nothing_behind()
    {
        var app = PackageFolder("AskSampleApp-1.0.2-win-x64");
        var zip = Zip((UpdateInstaller.ExecutableFile, new string('x', 500_000)));
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var installer = Installer(new FakeHttp(_ => Serve(zip)), app);

        // İlk ilerleme bildiriminde (indirme sürerken) vazgeçilir.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => installer.InstallAsync(Release(zip), new Collect(onReport: cancel.Cancel), cancel.Token));

        Assert.Equal(["AskSampleApp-1.0.2-win-x64"], Directory.GetFileSystemEntries(_root).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Existing_folder_without_the_application_is_not_overwritten()
    {
        var app = PackageFolder("AskSampleApp-1.0.2-win-x64");
        var existing = Directory.CreateDirectory(Path.Combine(_root, "AskSampleApp-1.0.3-win-x64")).FullName;
        File.WriteAllText(Path.Combine(existing, "notlar.txt"), "kullanıcının dosyası");
        var zip = Zip((UpdateInstaller.ExecutableFile, "yeni"));
        var http = new FakeHttp(_ => Serve(zip));

        await Assert.ThrowsAsync<UpdateException>(() => Installer(http, app).InstallAsync(Release(zip), null, Token));

        Assert.Empty(http.Requests);
        Assert.Equal("kullanıcının dosyası", File.ReadAllText(Path.Combine(existing, "notlar.txt")));
    }

    /// <summary>Kaynak koddan çalışan kopya (dotnet run, IDE) kendini güncellemez; sürüm sayfasına yönlendirilir.</summary>
    [Fact]
    public async Task Source_build_cannot_install()
    {
        var zip = Zip((UpdateInstaller.ExecutableFile, "yeni"));
        var http = new FakeHttp(_ => Serve(zip));
        var installer = new UpdateInstaller(Source, new HttpClient(http), appDirectory: null, "win-x64");

        Assert.False(installer.CanInstall(Release(zip)));
        Assert.Null(installer.TargetDirectory(Release(zip)));
        await Assert.ThrowsAsync<UpdateException>(() => installer.InstallAsync(Release(zip), null, Token));
        Assert.Empty(http.Requests);
    }

    [Fact]
    public void Release_without_a_package_for_this_platform_cannot_install()
    {
        var installer = Installer(new FakeHttp(_ => new HttpResponseMessage(HttpStatusCode.OK)), PackageFolder("AskSampleApp-1.0.2-win-x64"));

        Assert.False(installer.CanInstall(new ReleaseInfo(new Version(1, 0, 3), "", Source.ReleasesPage, null, Package: null)));
    }

    [Fact]
    public void Package_folder_is_recognised_by_the_single_file_application()
    {
        var package = PackageFolder("AskSampleApp-1.0.2-win-x64");
        var development = PackageFolder("net10.0");
        File.WriteAllText(Path.Combine(development, "AskSampleApp.dll"), "");

        Assert.Equal(package, UpdateInstaller.PackageDirectory(Path.Combine(package, UpdateInstaller.ExecutableFile)));
        Assert.Null(UpdateInstaller.PackageDirectory(Path.Combine(development, UpdateInstaller.ExecutableFile)));
        Assert.Null(UpdateInstaller.PackageDirectory(Path.Combine(package, "dotnet.exe")));
        Assert.Null(UpdateInstaller.PackageDirectory(null));
    }

    private UpdateInstaller Installer(FakeHttp http, string appDirectory) => new(Source, new HttpClient(http), appDirectory, "win-x64");

    /// <summary>Çalışan hazır paketin klasörü: içinde yalnızca uygulama var (tek dosya exe).</summary>
    private string PackageFolder(string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
        File.WriteAllText(Path.Combine(folder, UpdateInstaller.ExecutableFile), "çalışan uygulama");
        return folder;
    }

    private static ReleaseInfo Release(byte[] zip, long? size = null, string? sha256 = "") => new(
        new Version(1, 0, 3), "- Not", "https://github.com/payera/ask-sample-app/releases/tag/v1.0.3", null,
        new ReleasePackage("AskSampleApp-1.0.3-win-x64.zip", PackageUrl, size ?? zip.Length,
            sha256 == "" ? Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant() : sha256));

    private static HttpResponseMessage Serve(byte[] content) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

    private static byte[] Zip(params (string Name, string Content)[] files)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(content);
            }
        }
        return memory.ToArray();
    }

    /// <summary>İlerleme bildirimlerini çağıran iş parçacığında, sırasıyla toplar.</summary>
    private sealed class Collect(List<DownloadProgress>? reported = null, Action? onReport = null) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value)
        {
            reported?.Add(value);
            onReport?.Invoke();
        }
    }
}
