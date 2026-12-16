// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Payera.Ask.Client;
using Payera.Ask.SampleApp.Services;

namespace Payera.Ask.SampleApp.ViewModels;

/// <summary>
/// Sağdaki terminal ekranı: cihazın o an gösterdiği şey. Boştayken "Hazır", komut sürerken aşama ve tutar,
/// bitince fiş (<see cref="Slip"/>) ya da rapor (<see cref="Report"/>). Ödemeler ve terminal komutları paylaşır;
/// cihaz da aynı anda tek komut yürütür.
/// </summary>
public sealed partial class ScreenViewModel : ViewModelBase
{
    private readonly DeviceSession _session;
    private CancellationTokenSource? _waiting;

    private readonly IDesktopShell _shell;

    public ScreenViewModel(DeviceSession session, IDesktopShell shell)
    {
        _session = session;
        _shell = shell;
        _session.PropertyChanged += OnSessionChanged;
        _session.PaymentUpdated += Update;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(StopWaitingCommand))]
    public partial bool IsBusy { get; private set; }

    // Bağlantı paneli işlem sürerken yeni bağlantı açtırmaz (tek istemci kuralı; kurtarma kendi bağlanır).
    partial void OnIsBusyChanged(bool value) => _session.IsBusy = value;

    /// <summary>Komut sürerken başlık. Örnek: "Satış", "Gün sonu".</summary>
    [ObservableProperty]
    public partial string? PendingTitle { get; private set; }

    [ObservableProperty]
    public partial string? PendingAmount { get; private set; }

    [ObservableProperty]
    public partial string? StageText { get; private set; }

    [ObservableProperty]
    public partial string? StageDetail { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(CopyReceiptCommand), nameof(SaveReceiptCommand))]
    public partial Slip? Slip { get; private set; }

    /// <summary>Fiş eylemlerinin kısa geri bildirimi.</summary>
    [ObservableProperty]
    public partial string? ReceiptNotice { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial Report? Report { get; private set; }

    public bool IsIdle => !IsBusy && Slip is null && Report is null;

    public bool IsConnected => _session.IsConnected;

    /// <summary>Cihazın son bildirdiği durum (bağlanınca ve "Yenile" ile güncellenir).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IdleTitle), nameof(IdleDetail), nameof(IdleWarn))]
    public partial DeviceStatus? DeviceStatus { get; set; }

    /// <summary>Boştayken ekranın başlığı: cihaz gerçekten ödeme alabiliyor mu.</summary>
    public string IdleTitle => (IsConnected, DeviceStatus) switch
    {
        (false, _) => "Cihaz bağlı değil",
        _ when _session.LicenseWarning is not null => "Lisans reddediliyor",
        (_, { Mode: DeviceMode.SecurityLock }) => "Güvenlik kilidi",
        (_, { Mode: DeviceMode.OutOfService, OutOfServiceReason: not "POS_DOWN" }) => "Hizmet dışı",
        (_, { PosConnected: false }) => "Ödeme uygulaması kapalı",
        (_, { Busy: true }) => "Cihaz meşgul",
        (_, { CanSell: false }) => "Ödeme alamıyor",
        _ => "Hazır",
    };

    public string IdleDetail => (IdleWarn, DeviceStatus) switch
    {
        (true, _) when _session.LicenseWarning is not null => "Cihaz istekleri lisans nedeniyle reddediyor. Soldaki uyarıya bakın.",
        (true, { Mode: DeviceMode.OutOfService or DeviceMode.SecurityLock, OutOfServiceReason: { } reason }) when reason != "POS_DOWN" =>
            $"Neden: {Display.Reason(reason)}. Cihaz hizmete dönünce soldan Yenile.",
        (true, _) => "Cihazda TechPOS'un açık, terminalin kurulu ve saatinin doğru olduğunu kontrol edin. Sonra soldan Yenile.",
        _ => "İşlemin durumu ve fişi burada görünür.",
    };

    /// <summary>Bağlı ama ödeme alamıyor (meşgul olması dışında bir nedenle).</summary>
    public bool IdleWarn => IsConnected
        && (_session.LicenseWarning is not null || (DeviceStatus is { } status && !status.CanSell && !status.Busy));

    /// <summary>
    /// Komutu terminal ekranında yürütür: ekranı meşgul gösterir, bitince (hata olsa da) bırakır. İşe verilen
    /// belirteç "Beklemeyi bırak" ile iptal edilir. Hataları çağıran ele alır.
    /// </summary>
    /// <exception cref="AskException">Ekranda başka bir komut sürüyor; cihaz aynı anda tek komut yürütür.</exception>
    public async Task RunAsync(string title, Money? amount, string stage, string detail, Func<CancellationToken, Task> work)
    {
        if (IsBusy)
        {
            throw new AskException("Cihazda başka bir işlem sürüyor.");
        }
        var token = Begin(title, amount, stage, detail);
        try
        {
            await work(token);
        }
        finally
        {
            End();
        }
    }

    private CancellationToken Begin(string title, Money? amount, string stage, string detail)
    {
        _waiting = new CancellationTokenSource();
        Slip = null;
        Report = null;
        PendingTitle = title;
        PendingAmount = amount?.ToString();
        StageText = stage;
        StageDetail = detail;
        IsBusy = true;
        return _waiting.Token;
    }

    /// <summary>TechPOS'un bildirdiği aşamayı gösterir.</summary>
    public void Stage(PaymentStage stage)
    {
        StageText = stage.Text();
        StageDetail = stage.Detail();
    }

    /// <summary>
    /// Cihazın ara bildirimindeki metin. Seçilen banka ve terminal adını söyler; bu sürümün tanımadığı yeni bir aşamada
    /// ekranda yalnızca bu metin gösterilebilir.
    /// </summary>
    private void Update(PaymentUpdate update)
    {
        if (!IsBusy || update.Message is not { Length: > 0 } message)
        {
            return;
        }
        if (update.Stage is null)
        {
            StageText = message;
            StageDetail = null;
        }
        else if (update.Stage is PaymentStage.AcquirerSelected or PaymentStage.TerminalSelected)
        {
            StageDetail = message;
        }
    }

    private void End()
    {
        _waiting?.Dispose();
        _waiting = null;
        IsBusy = false;
    }

    public void Show(Slip slip) => (Slip, Report, ReceiptNotice) = (slip, null, null);

    /// <summary>
    /// Fişi düz metin olarak panoya koyar. Fişi harici uygulama basıyorsa (TSM PrintOwner 2) gerçek uygulamada bu metin
    /// yazıcıya ya da ÖKC'nin serbest fiş servisine gönderilir; her satır olduğu gibi basılır.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasReceipt))]
    private async Task CopyReceiptAsync()
    {
        if (Slip is not { HasReceipt: true } slip) return;
        await _shell.CopyTextAsync(slip.ReceiptText);
        ReceiptNotice = "Fiş metni panoya kopyalandı.";
    }

    /// <summary>Fişi metin dosyası olarak kaydeder.</summary>
    [RelayCommand(CanExecute = nameof(HasReceipt))]
    private async Task SaveReceiptAsync()
    {
        if (Slip is not { HasReceipt: true } slip) return;
        var path = await _shell.SaveTextAsync("Fişi kaydet", $"fis-{DateTime.Now:yyyyMMdd-HHmmss}",
            [new FileFormat("Metin", "txt")], _ => slip.ReceiptText + Environment.NewLine);
        if (path is not null)
        {
            ReceiptNotice = $"Fiş kaydedildi: {path}";
        }
    }

    private bool HasReceipt() => Slip is { HasReceipt: true };

    public void Show(Report report) => (Slip, Report) = (null, report);

    /// <summary>Esc. Yalnızca beklemeyi bırakır; cihazdaki işlem sürer, müşteri cihaz ekranından vazgeçebilir.</summary>
    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void StopWaiting() => _waiting?.Cancel();

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DeviceSession.State) or nameof(DeviceSession.LicenseWarning))
        {
            OnPropertyChanged(nameof(IsConnected));
            OnPropertyChanged(nameof(IdleTitle));
            OnPropertyChanged(nameof(IdleDetail));
            OnPropertyChanged(nameof(IdleWarn));
        }
    }
}
