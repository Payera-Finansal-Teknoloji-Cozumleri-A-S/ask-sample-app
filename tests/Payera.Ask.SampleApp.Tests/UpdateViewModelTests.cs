// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.IO.Compression;
using System.Net;
using Payera.Ask.SampleApp.Services;
using Payera.Ask.SampleApp.ViewModels;

namespace Payera.Ask.SampleApp.Tests;

/// <summary>Güncelleme penceresinin akışı: sorar, indirir, kurulunca yeni sürümü açmayı önerir.</summary>
public sealed class UpdateViewModelTests : IDisposable
{
    private static readonly UpdateSource Source = new("payera", "ask-sample-app");

    private readonly string _root = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), $"ask-update-{Guid.NewGuid():N}")).FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task Offer_shows_the_window_with_every_newer_release()
    {
        var shell = new FakeShell();
        var update = Model(shell, Http(Zip()), packaged: true);

        await update.OfferAsync(Update(Zip(), "1.0.4", "1.0.3"));

        Assert.Equal(1, shell.Shown);
        Assert.True(update.HasUpdate);
        Assert.Equal("Sürüm 1.0.4 yayımlandı", update.BadgeText);
        Assert.Equal(["Sürüm 1.0.4", "Sürüm 1.0.3"], update.Releases.Select(section => section.Title));
        Assert.Equal([new NoteLine(NoteKind.Bullet, "1.0.4 notu")], update.Releases[0].Lines);
        Assert.Equal("Güncelle", update.ActionText);
        Assert.Equal("Daha sonra", update.DismissText);
        Assert.Contains(Path.Combine(_root, "AskSampleApp-1.0.4-win-x64"), update.Hint);
    }

    [Fact]
    public async Task Update_downloads_installs_and_then_offers_to_open_the_new_version()
    {
        var zip = Zip();
        var shell = new FakeShell();
        var update = Model(shell, Http(zip), packaged: true);
        await update.OfferAsync(Update(zip, "1.0.3"));

        await update.UpdateCommand.ExecuteAsync(null);

        var target = Path.Combine(_root, "AskSampleApp-1.0.3-win-x64");
        Assert.Equal(UpdateStep.Installed, update.Step);
        Assert.True(File.Exists(Path.Combine(target, UpdateInstaller.ExecutableFile)));
        Assert.Null(update.Error);
        Assert.Equal("Yeni sürümü aç", update.ActionText);
        Assert.Equal("Kapat", update.DismissText);
        Assert.Contains(target, update.Hint);
        Assert.False(shell.Exited); // Yeni sürüm ancak kullanıcı "Yeni sürümü aç" deyince başlatılır.
    }

    /// <summary>Uygulama açıkken daha yeni bir sürüm çıkarsa kurulmuş eski "yeni sürüm" değil, en yenisi önerilir.</summary>
    [Fact]
    public async Task Newer_release_after_an_install_is_offered_from_the_start()
    {
        var zip = Zip();
        var update = Model(new FakeShell(), Http(zip), packaged: true);
        await update.OfferAsync(Update(zip, "1.0.3"));
        await update.UpdateCommand.ExecuteAsync(null);
        Assert.Equal(UpdateStep.Installed, update.Step);

        await update.OfferAsync(Update(zip, "1.0.4", "1.0.3"));

        Assert.Equal(UpdateStep.Offer, update.Step);
        Assert.Equal("Güncelle", update.ActionText);
        Assert.Contains(Path.Combine(_root, "AskSampleApp-1.0.4-win-x64"), update.Hint);
    }

    [Fact]
    public async Task Failed_download_is_explained_and_can_be_retried()
    {
        var zip = Zip();
        var online = false;
        var http = new FakeHttp(_ => online
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(zip) }
            : throw new HttpRequestException("Bağlantı yok"));
        var update = Model(new FakeShell(), http, packaged: true);
        await update.OfferAsync(Update(zip, "1.0.3"));

        await update.UpdateCommand.ExecuteAsync(null);

        Assert.Equal(UpdateStep.Offer, update.Step);
        Assert.Contains("indirilemedi", update.Error);
        Assert.Equal("Güncelle", update.ActionText);

        online = true;
        await update.UpdateCommand.ExecuteAsync(null);

        Assert.Equal(UpdateStep.Installed, update.Step);
        Assert.Null(update.Error);
    }

    /// <summary>Kaynak koddan çalışan kopya paketi kuramaz: asıl düğme sürüm sayfasını açar.</summary>
    [Fact]
    public async Task Source_build_is_sent_to_the_release_page()
    {
        var shell = new FakeShell();
        var http = Http(Zip());
        var update = Model(shell, http, packaged: false);
        await update.OfferAsync(Update(Zip(), "1.0.3"));

        Assert.Equal("Sürüm sayfasını aç", update.ActionText);
        await update.UpdateCommand.ExecuteAsync(null);

        Assert.Equal(["https://github.com/payera/ask-sample-app/releases/tag/v1.0.3"], shell.Opened);
        Assert.Empty(http.Requests);
        Assert.Equal(UpdateStep.Offer, update.Step);
    }

    [Fact]
    public async Task Dismiss_closes_the_window()
    {
        var update = Model(new FakeShell(), Http(Zip()), packaged: true);
        await update.OfferAsync(Update(Zip(), "1.0.3"));
        var closed = 0;
        update.CloseRequested += () => closed++;

        update.DismissCommand.Execute(null);

        Assert.Equal(1, closed);
        Assert.True(update.HasUpdate); // Marka çubuğundaki düğme kalır; pencere yeniden açılabilir.
    }

    [Fact]
    public void Nothing_is_offered_before_a_release_is_found()
    {
        var update = Model(new FakeShell(), Http(Zip()), packaged: true);

        Assert.False(update.HasUpdate);
        Assert.Empty(update.Releases);
        Assert.False(update.ShowCommand.CanExecute(null));
        Assert.False(update.UpdateCommand.CanExecute(null));
    }

    private UpdateViewModel Model(FakeShell shell, FakeHttp http, bool packaged)
    {
        var app = Directory.CreateDirectory(Path.Combine(_root, "AskSampleApp-1.0.2-win-x64")).FullName;
        var client = new HttpClient(http);
        return new UpdateViewModel(new UpdateChecker(Source, client),
            new UpdateInstaller(Source, client, packaged ? app : null, "win-x64"), shell, new DeviceSession(action => action()));
    }

    private static FakeHttp Http(byte[] zip) => new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(zip) });

    private static AvailableUpdate Update(byte[] zip, params string[] versions) => new(new Version(1, 0, 2),
    [
        .. versions.Select(version => new ReleaseInfo(Version.Parse(version), $"- {version} notu",
            $"https://github.com/payera/ask-sample-app/releases/tag/v{version}", new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero),
            new ReleasePackage($"AskSampleApp-{version}-win-x64.zip",
                $"https://github.com/payera/ask-sample-app/releases/download/v{version}/AskSampleApp-{version}-win-x64.zip", zip.Length, null))),
    ]);

    private static byte[] Zip()
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry(UpdateInstaller.ExecutableFile).Open());
            writer.Write("yeni uygulama");
        }
        return memory.ToArray();
    }

    /// <summary>Pencere açmayan kabuk: çağrıları sayar.</summary>
    private sealed class FakeShell : IDesktopShell
    {
        public int Shown { get; private set; }
        public bool Exited { get; private set; }
        public List<string> Opened { get; } = [];

        public Task CopyTextAsync(string text) => Task.CompletedTask;

        public Task<string?> SaveTextAsync(string title, string suggestedName, IReadOnlyList<FileFormat> formats, Func<FileFormat, string> content) =>
            Task.FromResult<string?>(null);

        public Task OpenUrlAsync(string url)
        {
            Opened.Add(url);
            return Task.CompletedTask;
        }

        public Task ShowUpdateAsync(UpdateViewModel update)
        {
            Shown++;
            return Task.CompletedTask;
        }

        public void Exit() => Exited = true;
    }
}
