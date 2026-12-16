// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Payera.Ask.Client;
using Payera.Ask.SampleApp.Services;

namespace Payera.Ask.SampleApp.ViewModels;

/// <summary>Güncelleme penceresinin adımı.</summary>
public enum UpdateStep
{
    /// <summary>Yeni sürüm ve değişiklikleri gösteriliyor; güncelleme soruluyor.</summary>
    Offer,
    /// <summary>Paket indiriliyor ve kuruluyor.</summary>
    Installing,
    /// <summary>Yeni sürüm kuruldu; başlatılmayı bekliyor.</summary>
    Installed,
}

/// <summary>Güncelleme penceresinde bir sürümün notu: başlığı, tarihi ve satırları.</summary>
public sealed record ReleaseSection(string Title, string Date, IReadOnlyList<NoteLine> Lines);

/// <summary>
/// Yeni sürüm denetimi ve güncelleme. Uygulama açılınca ve açık kaldıkça düzenli aralıkla GitHub'daki yayımlanmış
/// sürümlere bakar; çalışan sürümden yenisi varsa değişikliklerini gösterip güncellemeyi sorar. Her açılışta sorar:
/// "bu sürümü atla" seçeneği yoktur, çünkü yazılım evlerinin eski sürümle çalışmayı sürdürmesi istenmez.
/// </summary>
public sealed partial class UpdateViewModel : ViewModelBase
{
    /// <summary>Uygulama günlerce açık kalabilir; bu aralıkla yeniden bakılır.</summary>
    private static readonly TimeSpan RecheckInterval = TimeSpan.FromHours(6);

    private readonly UpdateChecker? _checker;
    private readonly UpdateInstaller? _installer;
    private readonly IDesktopShell _shell;
    private readonly DeviceSession _session;
    private readonly Version _current;

    private CancellationTokenSource? _installing;
    private Version? _asked;
    private string? _installedExecutable;
    private bool _watching;
    private bool _open;

    /// <param name="checker">Sürüm sorgusu; depo adresi tanımlı değilse <c>null</c> (denetim yapılmaz).</param>
    /// <param name="installer">Paket kurucu; <paramref name="checker"/> ile birlikte verilir.</param>
    /// <param name="shell">Pencere ve tarayıcı.</param>
    /// <param name="session">Cihaz oturumu: işlem sürerken araya girilmez, kapanmadan önce bağlantı bırakılır.</param>
    public UpdateViewModel(UpdateChecker? checker, UpdateInstaller? installer, IDesktopShell shell, DeviceSession session)
    {
        _checker = checker;
        _installer = installer;
        _shell = shell;
        _session = session;
        _current = UpdateChecker.TryParseVersion(ProductInfo.Version, out var version) ? version : new Version(0, 0, 0);
    }

    /// <summary>Çalışan uygulama için kurar: depo <see cref="ProductInfo.RepositoryUrl"/>'dir.</summary>
    public static UpdateViewModel Create(IDesktopShell shell, DeviceSession session)
    {
        if (UpdateSource.FromRepositoryUrl(ProductInfo.RepositoryUrl) is not { } source)
        {
            return new UpdateViewModel(null, null, shell, session);
        }
        var http = UpdateInstaller.CreateHttpClient(ProductInfo.Version);
        return new UpdateViewModel(new UpdateChecker(source, http), new UpdateInstaller(source, http), shell, session);
    }

    /// <summary>Yayımlanmış yeni sürümler; yoksa <c>null</c>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdate), nameof(BadgeText), nameof(Title), nameof(Subtitle), nameof(Releases),
        nameof(Hint), nameof(ActionText))]
    [NotifyCanExecuteChangedFor(nameof(ShowCommand), nameof(UpdateCommand), nameof(OpenPageCommand))]
    public partial AvailableUpdate? Available { get; private set; }

    // Uygulama açıkken daha yeni bir sürüm yayımlandıysa pencere o sürüm için baştan başlar.
    partial void OnAvailableChanged(AvailableUpdate? oldValue, AvailableUpdate? newValue)
    {
        if (oldValue?.Latest.Version != newValue?.Latest.Version && Step == UpdateStep.Installed)
        {
            _installedExecutable = null;
            Step = UpdateStep.Offer;
        }
    }

    public bool HasUpdate => Available is not null;

    /// <summary>Marka çubuğundaki düğme. Örnek: "Sürüm 1.0.3 yayımlandı".</summary>
    public string BadgeText => Available is { } update ? $"Sürüm {update.Latest.VersionText} yayımlandı" : "";

    public string Title => BadgeText;

    public string Subtitle => $"Bu bilgisayarda sürüm {_current.ToString(3)} çalışıyor. Güncellemek ister misiniz?";

    /// <summary>Çalışan sürümden sonraki bütün sürümlerin notları; en yenisi üstte.</summary>
    public IReadOnlyList<ReleaseSection> Releases => Available is not { } update
        ? []
        : [.. update.Releases.Select(release => new ReleaseSection(
            $"Sürüm {release.VersionText}",
            release.PublishedAt is { } date ? date.ToLocalTime().ToString("d MMMM yyyy") : "",
            ReleaseNotes.Parse(release.Notes) is { Count: > 0 } lines
                ? lines
                : [new NoteLine(NoteKind.Paragraph, "Bu sürüm için not yazılmamış. Ayrıntılar sürüm sayfasında.")]))];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInstalling), nameof(IsInstalled), nameof(Hint), nameof(ActionText), nameof(DismissText))]
    [NotifyCanExecuteChangedFor(nameof(UpdateCommand))]
    public partial UpdateStep Step { get; private set; }

    public bool IsInstalling => Step == UpdateStep.Installing;
    public bool IsInstalled => Step == UpdateStep.Installed;

    /// <summary>İndirilen oran, 0-1. <see cref="IsProgressUnknown"/> ise anlamsızdır.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    /// <summary>Paketin boyutu bilinmiyor ya da paket açılıyor: çubuk oran göstermez.</summary>
    [ObservableProperty]
    public partial bool IsProgressUnknown { get; private set; }

    [ObservableProperty]
    public partial string? ProgressText { get; private set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    /// <summary>Asıl düğmenin altındaki açıklama: güncelleme ne yapacak, yeni sürüm nereye kurulacak.</summary>
    public string Hint
    {
        get
        {
            if (Available?.Latest is not { } latest)
            {
                return "";
            }
            if (Step == UpdateStep.Installed)
            {
                return $"Sürüm {latest.VersionText} şu klasöre kuruldu: {Path.GetDirectoryName(_installedExecutable)}. " +
                    "Kısayol kullanıyorsanız yeni klasördeki uygulamaya yönlendirin. Bu klasör (eski sürüm) olduğu gibi duruyor; " +
                    "işiniz kalmadıysa silebilirsiniz.";
            }
            if (_installer?.InstalledExecutable(latest) is { } installed)
            {
                return $"Sürüm {latest.VersionText} bu bilgisayara daha önce kurulmuş: {Path.GetDirectoryName(installed)}. " +
                    "Kısayolunuz hâlâ bu eski sürümü açıyor.";
            }
            if (_installer?.CanInstall(latest) == true)
            {
                return $"Yeni sürüm ayrı bir klasöre kurulur: {_installer.TargetDirectory(latest)}. Bu klasördeki dosyalarınıza " +
                    "dokunulmaz; bağlantı ayarlarınız ve kayıtlı lisans anahtarınız yeni sürüme taşınır.";
            }
            return latest.Package is null
                ? "Bu platform için hazır paket yayımlanmamış. Kaynak kodu ve diğer paketler sürüm sayfasında."
                : "Bu kopya kaynak koddan çalışıyor. Hazır paketi ve kaynak kodu sürüm sayfasından alın.";
        }
    }

    /// <summary>Asıl düğme: güncelle, kurulmuş sürümü aç ya da (uygulamanın içinden kurulamıyorsa) sürüm sayfasını aç.</summary>
    public string ActionText => Available?.Latest is not { } latest ? ""
        : Step == UpdateStep.Installing ? "Güncelleniyor…"
        : Step == UpdateStep.Installed || _installer?.InstalledExecutable(latest) is not null ? "Yeni sürümü aç"
        : _installer?.CanInstall(latest) == true ? "Güncelle"
        : "Sürüm sayfasını aç";

    public string DismissText => Step switch
    {
        UpdateStep.Installing => "Vazgeç",
        UpdateStep.Installed => "Kapat",
        _ => "Daha sonra",
    };

    /// <summary>Pencere kapanmalı ("Daha sonra", "Kapat").</summary>
    public event Action? CloseRequested;

    /// <summary>
    /// Açılışta ve sonra <see cref="RecheckInterval"/> aralığıyla yeni sürüme bakar. Bir kez çağrılır; uygulama
    /// kapanana kadar sürer. Sorgu başarısız olursa (ağ yok) sessizce bir sonraki tura kalır.
    /// </summary>
    public async Task WatchAsync()
    {
        if (_checker is null || _watching)
        {
            return;
        }
        _watching = true;
        while (true)
        {
            if (await _checker.CheckAsync(_current, UpdateChecker.CurrentRuntime) is { } update)
            {
                Available = update;
                // Aynı sürüm bir oturumda bir kez sorulur; marka çubuğundaki düğme durur.
                if (_asked != update.Latest.Version)
                {
                    _asked = update.Latest.Version;
                    while (_session.IsBusy)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1)); // Ödeme sürerken araya girilmez.
                    }
                    await ShowAsync();
                }
            }
            await Task.Delay(RecheckInterval);
        }
    }

    /// <summary>Verilen güncellemeyi sorar (önizleme ve testler için; normalde <see cref="WatchAsync"/> bulur).</summary>
    public Task OfferAsync(AvailableUpdate update)
    {
        Available = update;
        return ShowAsync();
    }

    private bool CanShow() => HasUpdate;

    /// <summary>Güncelleme penceresini açar; pencere kapanınca döner. Zaten açıksa bir şey yapmaz.</summary>
    [RelayCommand(CanExecute = nameof(CanShow))]
    private async Task ShowAsync()
    {
        if (_open || Available is null)
        {
            return;
        }
        _open = true;
        Error = null;
        try
        {
            await _shell.ShowUpdateAsync(this);
        }
        finally
        {
            _open = false;
            _installing?.Cancel(); // Pencere indirme sürerken kapatıldıysa indirme bırakılır.
        }
    }

    private bool CanUpdate() => HasUpdate && Step != UpdateStep.Installing;

    /// <summary>Asıl düğme. Duruma göre: paketi indirip kurar, kurulmuş sürümü başlatır ya da sürüm sayfasını açar.</summary>
    [RelayCommand(CanExecute = nameof(CanUpdate))]
    private async Task UpdateAsync()
    {
        if (Available?.Latest is not { } latest)
        {
            return;
        }
        Error = null;
        if (_installer is null || !_installer.CanInstall(latest))
        {
            await _shell.OpenUrlAsync(latest.PageUrl);
            return;
        }
        if (Step == UpdateStep.Installed || _installer.InstalledExecutable(latest) is not null)
        {
            await LaunchAsync(_installedExecutable ?? _installer.InstalledExecutable(latest)!);
            return;
        }

        using var installing = _installing = new CancellationTokenSource();
        Step = UpdateStep.Installing;
        Progress = 0;
        IsProgressUnknown = true;
        ProgressText = "İndirme başlıyor…";
        try
        {
            var progress = new Progress<DownloadProgress>(Report);
            _installedExecutable = await _installer.InstallAsync(latest, progress, installing.Token);
            Step = UpdateStep.Installed;
        }
        catch (OperationCanceledException)
        {
            Step = UpdateStep.Offer; // Vazgeçildi; yarım indirilen paket silindi.
        }
        catch (UpdateException error)
        {
            Step = UpdateStep.Offer;
            Error = error.Message;
        }
        finally
        {
            _installing = null;
        }
    }

    /// <summary>İkinci düğme: indirme sürüyorsa vazgeçer, değilse pencereyi kapatır.</summary>
    [RelayCommand]
    private void Dismiss()
    {
        if (Step == UpdateStep.Installing)
        {
            _installing?.Cancel();
        }
        else
        {
            CloseRequested?.Invoke();
        }
    }

    /// <summary>Sürümün GitHub'daki sayfasını tarayıcıda açar: bütün paketler ve sürüm notları oradadır.</summary>
    [RelayCommand(CanExecute = nameof(CanShow))]
    private async Task OpenPageAsync()
    {
        if (Available?.Latest is { } latest)
        {
            await _shell.OpenUrlAsync(latest.PageUrl);
        }
    }

    private void Report(DownloadProgress progress)
    {
        if (Step != UpdateStep.Installing)
        {
            return; // Vazgeçildikten sonra gelen gecikmiş bildirim.
        }
        var received = progress.Received / 1048576.0;
        if (progress.Total <= 0)
        {
            IsProgressUnknown = true;
            ProgressText = $"İndiriliyor: {received:N1} MB";
            return;
        }
        var done = progress.Received >= progress.Total;
        IsProgressUnknown = done;
        Progress = Math.Clamp((double)progress.Received / progress.Total, 0, 1);
        ProgressText = done
            ? "Paket doğrulanıyor ve açılıyor…"
            : $"İndiriliyor: {received:N1} / {progress.Total / 1048576.0:N1} MB";
    }

    /// <summary>Yeni sürümü başlatır ve bu uygulamayı kapatır.</summary>
    private async Task LaunchAsync(string executable)
    {
        // Pencere marka çubuğundan da açılabilir: cihazda ödeme sürerken uygulama kapatılmaz.
        if (_session.IsBusy)
        {
            Error = "Cihazda bir işlem sürüyor. Bitince yeniden deneyin.";
            return;
        }
        try
        {
            UpdateInstaller.Launch(executable);
        }
        catch (UpdateException error)
        {
            Error = error.Message;
            return;
        }
        // Cihaz aynı anda tek istemciye hizmet verir; bağlantı yeni sürüme bırakılır.
        await _session.DisconnectAsync();
        _shell.Exit();
    }
}
