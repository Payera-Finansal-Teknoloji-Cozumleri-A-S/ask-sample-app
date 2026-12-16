// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Payera.Ask.Client;
using Payera.Ask.SampleApp.Services;

namespace Payera.Ask.SampleApp.ViewModels;

/// <summary>İşlem türü (formun üstündeki seçici).</summary>
public enum PaymentMode
{
    Sale,
    PreAuth,
    Void,
    Refund,
    Query,
}

/// <summary>Ön provizyonun adımı.</summary>
public enum PreAuthStep
{
    Open,
    Close,
    Cancel,
}

/// <summary>Sorgunun türü.</summary>
public enum QueryKind
{
    /// <summary>ASK'daki sonuç, referans no ile (<c>RESULT</c>, beklemeli).</summary>
    Result,
    /// <summary>TechPOS'taki işlem, referans no ile (<c>CHECK_TRANSACTION { Reference }</c>).</summary>
    PosByReference,
    /// <summary>TechPOS'taki işlem, fişten okunan RRN ya da işlem no ile (<c>CHECK_TRANSACTION { ProcessOrReferenceNumber }</c>).</summary>
    PosByNumber,
}

/// <summary>
/// İşlem formu. Entegrasyonun asıl öğretici kısmı burası: her ödeme <see cref="RunAsync"/> içinden geçer ve üç olası
/// sonucu ayrı ele alır. TechPOS'un satış türleri (<see cref="SaleType"/>) birebir kullanılır.
/// </summary>
public sealed partial class PaymentViewModel : ViewModelBase
{
    private readonly DeviceSession _session;

    public PaymentViewModel(DeviceSession session, ScreenViewModel screen)
    {
        _session = session;
        Screen = screen;
        _session.PropertyChanged += OnSessionChanged;
        Screen.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScreenViewModel.IsBusy))
            {
                OnPropertyChanged(nameof(IsBusy));
                StartCommand.NotifyCanExecuteChanged();
                RecoverCommand.NotifyCanExecuteChanged();
            }
        };
        Reference = NewReference();
        SelectedSaleType = SaleTypes[0];
        SelectedInstallment = Installments[0];
        Banks.Add(AutomaticBank);
        SelectedBank = AutomaticBank;
    }

    public ScreenViewModel Screen { get; }

    /// <summary>Kesin sonuç alınan her işlem. Son işlemler listesi bunu dinler.</summary>
    public event Action<PaymentResult>? Completed;

    public bool IsBusy => Screen.IsBusy;

    // --- İşlem türü ---

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSale), nameof(IsPreAuth), nameof(IsVoid), nameof(IsRefund), nameof(IsQuery))]
    [NotifyPropertyChangedFor(nameof(StartLabel), nameof(HasAmount), nameof(IsPayment), nameof(NeedsOriginal), nameof(OriginalLabel))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial PaymentMode Mode { get; set; }

    // Radyo düğmeleri için: her biri bir türü seçer.
    public bool IsSale { get => Mode == PaymentMode.Sale; set { if (value) Mode = PaymentMode.Sale; } }
    public bool IsPreAuth { get => Mode == PaymentMode.PreAuth; set { if (value) Mode = PaymentMode.PreAuth; } }
    public bool IsVoid { get => Mode == PaymentMode.Void; set { if (value) Mode = PaymentMode.Void; } }
    public bool IsRefund { get => Mode == PaymentMode.Refund; set { if (value) Mode = PaymentMode.Refund; } }
    public bool IsQuery { get => Mode == PaymentMode.Query; set { if (value) Mode = PaymentMode.Query; } }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreAuthOpen), nameof(IsPreAuthClose), nameof(IsPreAuthCancel))]
    [NotifyPropertyChangedFor(nameof(StartLabel), nameof(NeedsOriginal), nameof(OriginalLabel))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial PreAuthStep PreAuthStep { get; set; }

    public bool IsPreAuthOpen { get => PreAuthStep == PreAuthStep.Open; set { if (value) PreAuthStep = PreAuthStep.Open; } }
    public bool IsPreAuthClose { get => PreAuthStep == PreAuthStep.Close; set { if (value) PreAuthStep = PreAuthStep.Close; } }
    public bool IsPreAuthCancel { get => PreAuthStep == PreAuthStep.Cancel; set { if (value) PreAuthStep = PreAuthStep.Cancel; } }

    /// <summary>Sorgunun türü: ASK'daki sonuç ya da TechPOS'taki işlem.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsQueryResult), nameof(IsQueryPosReference), nameof(IsQueryPosNumber))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial QueryKind QueryKind { get; set; }

    public bool IsQueryResult { get => QueryKind == QueryKind.Result; set { if (value) QueryKind = QueryKind.Result; } }
    public bool IsQueryPosReference { get => QueryKind == QueryKind.PosByReference; set { if (value) QueryKind = QueryKind.PosByReference; } }
    public bool IsQueryPosNumber { get => QueryKind == QueryKind.PosByNumber; set { if (value) QueryKind = QueryKind.PosByNumber; } }

    public bool HasAmount => Mode is PaymentMode.Sale or PaymentMode.PreAuth or PaymentMode.Refund;
    public bool IsPayment => Mode != PaymentMode.Query;

    /// <summary>Asıl işlem alanları: iptal, iade, ön provizyon kapama ve iptali.</summary>
    public bool NeedsOriginal => Mode is PaymentMode.Void or PaymentMode.Refund
        || (Mode == PaymentMode.PreAuth && PreAuthStep != PreAuthStep.Open);

    public string OriginalLabel => Mode switch
    {
        PaymentMode.Void => "İptal edilecek işlemin referans no'su",
        PaymentMode.Refund => "Satışın referans no'su",
        _ => "Ön provizyonun referans no'su",
    };

    public string StartLabel => Mode switch
    {
        PaymentMode.PreAuth => PreAuthStep switch
        {
            PreAuthStep.Close => "Ön provizyonu kapat",
            PreAuthStep.Cancel => "Ön provizyonu iptal et",
            _ => "Ön provizyon aç",
        },
        PaymentMode.Void => "İptali gönder",
        PaymentMode.Refund => "İadeyi başlat",
        PaymentMode.Query => "Sorgula",
        _ => "Satışı başlat",
    };

    // --- Form ---

    [ObservableProperty]
    public partial decimal? Amount { get; set; } = 100m;

    /// <summary>TechPOS'un satış türleri (ön provizyon kendi sekmesinde).</summary>
    public IReadOnlyList<SaleTypeOption> SaleTypes { get; } =
    [
        new(SaleType.Sale, "Satış (peşin / taksitli)"),
        new(SaleType.VariableInstallment, "Vade farklı taksitli satış"),
        new(SaleType.PointsSale, "Puan kullanımı"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInstallment))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial SaleTypeOption? SelectedSaleType { get; set; }

    public bool HasInstallment => SelectedSaleType?.Type is SaleType.Sale or SaleType.VariableInstallment;

    public IReadOnlyList<InstallmentOption> Installments { get; } =
        [new(0), new(2), new(3), new(4), new(6), new(9), new(12)];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial InstallmentOption? SelectedInstallment { get; set; }

    /// <summary>Yeni işlemin referans no'su. Kesin sonuç gelince yenilenir; bağlantı koparsa aynı kalır.</summary>
    [ObservableProperty]
    public partial string Reference { get; set; } = "";

    /// <summary>İadede doluysa iade RRN ile iadedir (<see cref="AskOperations.RefundWithRrn"/> izni).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial string? OriginalReference { get; set; }

    /// <summary>Asıl işlem ASK'tan geçmediyse TechPOS'taki RRN ya da işlem no.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial string? PosNumber { get; set; }

    /// <summary>İşlem kaydına yazılan açıklama (en fazla 120 karakter).</summary>
    [ObservableProperty]
    public partial string? Description { get; set; }

    /// <summary>Kart bekleme süresi, saniye. Boşsa TSM'deki süre; cihaz 10 sn ile TSM'deki üst sınır arasına çeker.</summary>
    [ObservableProperty]
    public partial string? CardTimeout { get; set; }

    /// <summary>İşlem kaydına yazılan kendi verileriniz: JSON nesnesi, en fazla 2048 bayt.</summary>
    [ObservableProperty]
    public partial string? MetadataText { get; set; }

    public int DescriptionLimit => PaymentRequestBase.MaxDescriptionLength;

    [ObservableProperty]
    public partial string? QueryReference { get; set; }

    // Fiş ve banka bilgileri (isteğe bağlı)

    private static readonly BankOption AutomaticBank = new(null, "Otomatik (TSM kuralı, yoksa TechPOS seçer)");

    public ObservableCollection<BankOption> Banks { get; } = [];

    [ObservableProperty]
    public partial BankOption? SelectedBank { get; set; }

    [ObservableProperty]
    public partial string? ZNo { get; set; }

    [ObservableProperty]
    public partial string? RNo { get; set; }

    [ObservableProperty]
    public partial string? InvoiceNo { get; set; }

    [ObservableProperty]
    public partial Notice? Notice { get; set; }

    /// <summary>Simülatöre bağlıyken kuruş hanesine göre sonuç tablosu gösterilir.</summary>
    public bool IsSimulator => _session.Device?.DeviceSerial?.StartsWith("SIM", StringComparison.Ordinal) == true;

    // --- Ödeme ---

    /// <summary>Ana düğme (Enter): seçili türün işini yapar.</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync() => Mode switch
    {
        PaymentMode.PreAuth => PreAuthAsync(),
        PaymentMode.Void => VoidAsync(),
        PaymentMode.Refund => RefundAsync(),
        PaymentMode.Query => QueryKind == QueryKind.Result ? QueryAsync() : CheckTransactionAsync(),
        _ => SaleAsync(),
    };

    private Task SaleAsync()
    {
        if (ReadAmount() is not { } amount) return Task.CompletedTask;
        var installment = HasInstallment ? SelectedInstallment?.Count ?? 0 : 0;
        var type = SelectedSaleType?.Type ?? SaleType.Sale;
        if (type == SaleType.VariableInstallment && installment < 2)
        {
            Notice = new Notice(Tone.Bad, "Değişken taksitte taksit sayısı seçin.");
            return Task.CompletedTask;
        }
        if (Extras(new SaleRequest(Reference, amount)
            {
                // Peşin/taksit ayrımını taksit sayısı yapar; diğer türler TechPOS'a adıyla gider.
                SaleType = type == SaleType.Sale ? (installment > 1 ? SaleType.Installment : SaleType.Sale) : type,
                Installment = installment,
            }) is not { } request) return Task.CompletedTask;
        return RunAsync("Satış", amount, (client, progress, token) => client.SaleAsync(request, progress, token));
    }

    private Task PreAuthAsync()
    {
        if (ReadAmount() is not { } amount) return Task.CompletedTask;
        if (PreAuthStep == PreAuthStep.Open)
        {
            if (Extras(new SaleRequest(Reference, amount) { SaleType = SaleType.OpenPreAuth }) is not { } open) return Task.CompletedTask;
            return RunAsync("Ön provizyon", amount, (client, progress, token) => client.SaleAsync(open, progress, token));
        }
        if (!ReadOriginal(out var original, out var number)) return Task.CompletedTask;
        if (PreAuthStep == PreAuthStep.Close)
        {
            if (Extras(new SaleRequest(Reference, amount)
                {
                    SaleType = SaleType.ClosePreAuth,
                    OriginalReference = original,
                    ReferenceNumber = number,
                }) is not { } close) return Task.CompletedTask;
            return RunAsync("Ön prov. kapama", amount, (client, progress, token) => client.SaleAsync(close, progress, token));
        }
        if (Extras(new PreAuthCancelRequest(Reference, amount) { OriginalReference = original, ReferenceNumber = number }) is not { } cancel)
            return Task.CompletedTask;
        return RunAsync("Ön prov. iptali", amount, (client, progress, token) => client.PreAuthCancelAsync(cancel, progress, token));
    }

    private Task VoidAsync()
    {
        if (!ReadOriginal(out var original, out var number)) return Task.CompletedTask;
        if (Extras(new VoidRequest(Reference, original) { ReferenceNumber = number }) is not { } request) return Task.CompletedTask;
        return RunAsync("İptal", null, (client, progress, token) => client.VoidAsync(request, progress, token));
    }

    private Task RefundAsync()
    {
        if (ReadAmount() is not { } amount) return Task.CompletedTask;
        if (Extras(new RefundRequest(Reference, amount)
            {
                OriginalReference = Blank(OriginalReference),
                ReferenceNumber = Blank(PosNumber),
            }) is not { } request) return Task.CompletedTask;
        return RunAsync("İade", amount, (client, progress, token) => client.RefundAsync(request, progress, token));
    }

    /// <summary>
    /// Bütün ödemelerin ortak akışı. Üç sonuç vardır ve her biri kasada farklı davranış ister:
    /// <list type="number">
    /// <item><b>PaymentResult</b>: kesin sonuç. Onaylı olmayabilir; Status'a bakılır.</item>
    /// <item><b>AskErrorException</b>: cihaz isteği almadı, çekim yok. Düzeltip tekrar denenir. Lisans kodları
    /// (LICENSE_INVALID, LICENSE_EXPIRED, CHANNEL_DISABLED) her istekte gelebilir.</item>
    /// <item><b>PaymentInterruptedException</b>: sonuç bilinmiyor. Tekrar çekilmez, sonuç sorgulanır.</item>
    /// </list>
    /// </summary>
    private async Task RunAsync(
        string title,
        Money? amount,
        Func<AskClient, IProgress<PaymentStage>, CancellationToken, Task<PaymentResult>> pay)
    {
        Notice = null;
        // Progress<T> arayüz iş parçacığında kurulduğu için raporlar da arayüz iş parçacığına gelir.
        var progress = new Progress<PaymentStage>(Screen.Stage);
        var reference = Reference;
        try
        {
            await Screen.RunAsync(title, amount, "Cihaza gönderiliyor", "",
                async token => ShowResult(await pay(_session.Client, progress, token)));
        }
        catch (AskErrorException error)
        {
            // Cihaz isteği almadı: kasiyere nedeni, geliştiriciye kodu göster.
            _session.Note(error);
            if (error.Code is AskErrorCodes.InProgress or AskErrorCodes.DuplicateReference)
            {
                // Aynı referanslı önceki işlem sürüyor ya da bitmiş: yeni ödeme değil, onun sonucu sorulur.
                RememberInterrupted(reference);
            }
            Notice = Display.Explain(error, payment: true);
        }
        catch (ArgumentException error)
        {
            // Kütüphane sınırı aşan isteği göndermedi (açıklama, Metadata, TechPOS numarası).
            Notice = new Notice(Tone.Bad, "İstek gönderilmedi.", error.Message);
        }
        catch (PaymentInterruptedException error)
        {
            RememberInterrupted(error.Reference);
            Notice = new Notice(Tone.Warn, "Sonuç gelmedi.",
                $"{error.Message} Çekim olmuş olabilir. Tekrar çekmeyin, önce sonucu getirin.", ShowRecover: true);
        }
        catch (OperationCanceledException)
        {
            RememberInterrupted(reference);
            Notice = new Notice(Tone.Warn, "Bekleme bırakıldı.",
                "İşlem cihazda sürüyor olabilir. Sonucu sonra getirebilirsiniz.", ShowRecover: true);
        }
        catch (AskException error)
        {
            Notice = new Notice(Tone.Bad, error.Message);
        }
    }

    /// <summary>
    /// Kesilen işlemin türünü saklar. Kurtarma "cihaza ulaşmamış" dönerse form aynı işleme geri döner;
    /// iade kesildiyse kasiyerin önüne satış formu gelmez.
    /// </summary>
    private void RememberInterrupted(string reference)
    {
        QueryReference = reference;
        _interrupted = new Interrupted(reference, Mode, PreAuthStep);
    }

    /// <summary>Kesilen işlem: referansı, türü ve ön provizyon adımı.</summary>
    private sealed record Interrupted(string Reference, PaymentMode Mode, PreAuthStep Step);

    private Interrupted? _interrupted;

    // --- Sorgu ---

    /// <summary>Sorguda cihazın işlemin bitmesini beklediği süre. İşlem bu sürede bitmezse "sürüyor" (PENDING) döner.</summary>
    private static readonly TimeSpan QueryWait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// ASK'taki işlemi referans no ile sorgular. İşlem sürüyorsa cihaz bitmesini en çok <see cref="QueryWait"/> bekler
    /// (beklemeli sonuç sorgusu); süre dolarsa sonuç yerine "sürüyor" gelir.
    /// </summary>
    private async Task QueryAsync()
    {
        if (Blank(QueryReference) is not { } reference)
        {
            Notice = new Notice(Tone.Bad, "Sorgulanacak referans no'yu girin.");
            return;
        }
        Notice = null;
        try
        {
            await Screen.RunAsync("Sorgu", null, "Sonuç sorgulanıyor", "İşlem sürüyorsa bitmesi birkaç saniye beklenir.", async token =>
            {
                var result = await _session.Client.GetResultAsync(reference, QueryWait, token);
                if (result.IsPending)
                {
                    // PENDING sonuç değildir: son işlemlere yazılmaz, referans değişmez.
                    Notice = new Notice(Tone.Warn, "İşlem hâlâ sürüyor.",
                        "Müşteri kartı okutuyor ya da banka yanıtı bekleniyor. Sonucu getir ile bitmesini bekleyin.", ShowRecover: true);
                    return;
                }
                ShowResult(result);
            });
        }
        catch (AskErrorException error) when (error.Code == AskErrorCodes.NotFound)
        {
            Notice = new Notice(Tone.Neutral, "Bu referansla işlem yok.",
                "İşlem cihaza ulaşmamış, çekim yok. Aynı referansla tekrar deneyebilirsiniz.");
        }
        catch (AskErrorException error) when (error.Code == AskErrorCodes.InProgress)
        {
            Notice = new Notice(Tone.Warn, "İşlem hâlâ sürüyor.", "Bitince sonucu getirmek için bekleyin.", ShowRecover: true);
        }
        catch (AskErrorException error)
        {
            _session.Note(error);
            Notice = Display.Explain(error);
        }
        catch (Exception error) when (error is AskException or OperationCanceledException)
        {
            Notice = new Notice(Tone.Bad, "Sorgu yapılamadı.", error.Message);
        }
    }

    /// <summary>
    /// TechPOS'taki işlemi sorgular: ASK'tan geçen işlemi referans no ile (TechPOS numarasını cihaz bulur), geçmeyeni
    /// fişten okunan RRN ya da işlem no ile. Yanıt sonuçla aynı biçimdedir; son işlemlere yazılmaz.
    /// </summary>
    private async Task CheckTransactionAsync()
    {
        var byReference = QueryKind == QueryKind.PosByReference;
        if (Blank(QueryReference) is not { } key)
        {
            Notice = new Notice(Tone.Bad, byReference ? "Sorgulanacak referans no'yu girin." : "RRN ya da işlem no girin.");
            return;
        }
        Notice = null;
        try
        {
            await Screen.RunAsync("İşlem sorgusu", null, "TechPOS'ta aranıyor", "", async token =>
            {
                var result = byReference
                    ? await _session.Client.CheckTransactionByReferenceAsync(key, cancellationToken: token)
                    : await _session.Client.CheckTransactionAsync(key, token);
                Screen.Show(Slip.From(result, _session.Device?.DeviceSerial, "TechPOS sorgusu"));
            });
        }
        catch (AskErrorException error) when (error.Code == AskErrorCodes.NotFound)
        {
            Notice = new Notice(Tone.Neutral, "TechPOS'ta sorgulanacak işlem yok.",
                "Bu referansla kayıt yok ya da işlem ödeme uygulamasına ulaşmamış.");
        }
        catch (AskErrorException error)
        {
            _session.Note(error);
            Notice = Display.Explain(error);
        }
        catch (ArgumentException error)
        {
            Notice = new Notice(Tone.Bad, "Sorgu gönderilmedi.", error.Message);
        }
        catch (Exception error) when (error is AskException or OperationCanceledException)
        {
            Notice = new Notice(Tone.Bad, "Sorgu yapılamadı.", error.Message);
        }
    }

    /// <summary>Kesilen işlemin kesin sonucunu getirir: gerekirse yeniden bağlanır, işlem sürüyorsa bitmesini bekler.</summary>
    [RelayCommand(CanExecute = nameof(CanRecover))]
    private async Task RecoverAsync()
    {
        if (Blank(QueryReference) is not { } reference) return;
        var interrupted = _interrupted?.Reference == reference ? _interrupted : null;
        Mode = PaymentMode.Query;
        QueryKind = QueryKind.Result;
        Notice = null;
        try
        {
            // RecoverPaymentAsync gerekirse yeniden bağlanır, işlem sürüyorsa beklemeli sonuç sorgusuyla bitmesini bekler.
            await Screen.RunAsync("Sorgu", null, "Sonuç bekleniyor", "Gerekirse cihaza yeniden bağlanılıyor; işlem sürüyorsa bitmesi bekleniyor.",
                async token => ShowResult(await _session.Client.RecoverPaymentAsync(reference, token)));
            _interrupted = null;
        }
        catch (AskErrorException error) when (error.Code == AskErrorCodes.NotFound)
        {
            // Komut cihaza hiç ulaşmamış: aynı işlemi aynı referansla yeniden başlatmaya hazırla.
            Reference = reference;
            if (interrupted is { } back)
            {
                (Mode, PreAuthStep) = (back.Mode, back.Step);
                Notice = new Notice(Tone.Neutral, "İşlem cihaza ulaşmamış, çekim yok.",
                    $"{StartLabel} düğmesiyle aynı referansla tekrar başlatabilirsiniz.");
            }
            else
            {
                // Hangi işlem olduğu bilinmiyor: formu tahminle doldurmak yerine kasiyere bırak.
                Notice = new Notice(Tone.Neutral, "İşlem cihaza ulaşmamış, çekim yok.",
                    "İşlem türünü seçip aynı referansla tekrar başlatabilirsiniz.");
            }
            _interrupted = null;
        }
        catch (AskErrorException error) when (AskErrorCodes.IsLicenseProblem(error.Code))
        {
            _session.Note(error);
            Notice = Display.Explain(error) with { ShowRecover = true };
        }
        catch (Exception error) when (error is AskException or OperationCanceledException)
        {
            Notice = new Notice(Tone.Bad, "Sonuç alınamadı.", error.Message, ShowRecover: true);
        }
    }

    [RelayCommand]
    private void RenewReference() => Reference = NewReference();

    // --- Son işlemlerden gelen kısayollar ---

    public void PrepareVoid(PaymentResult original)
    {
        Prepare(PaymentMode.Void, original);
    }

    public void PrepareRefund(PaymentResult sale)
    {
        Prepare(PaymentMode.Refund, sale);
        Amount = sale.Amount.Major;
    }

    public void PrepareClose(PaymentResult preAuth)
    {
        Prepare(PaymentMode.PreAuth, preAuth);
        PreAuthStep = PreAuthStep.Close;
        Amount = preAuth.Amount.Major;
    }

    public void PrepareQuery(string reference)
    {
        QueryReference = reference;
        QueryKind = QueryKind.Result;
        Mode = PaymentMode.Query;
        Notice = null;
    }

    private void Prepare(PaymentMode mode, PaymentResult original)
    {
        OriginalReference = original.Reference;
        PosNumber = null;
        Reference = NewReference();
        Mode = mode;
        Notice = null;
    }

    /// <summary>Bankalar bağlanınca cihazdan okunur; banka seçimi isteğe bağlıdır.</summary>
    private async Task LoadBanksAsync()
    {
        Banks.Clear();
        Banks.Add(AutomaticBank);
        SelectedBank = AutomaticBank;
        if (!Allows(AskOperations.AcquirerList))
        {
            return; // Cihaz banka listesini vermiyor: TechPOS bankayı kendisi seçer.
        }
        try
        {
            var acquirers = await _session.Client.GetAcquirersAsync();
            Banks.Clear();
            Banks.Add(AutomaticBank);
            // Cihaz kapalı bankaları da listeler (IsActive = false); onlarla işlem yapılamaz, seçtirilmez.
            foreach (var bank in acquirers.Where(b => b.IsActive))
            {
                Banks.Add(new BankOption(bank.AcquirerId, bank.IsDefault ? $"{bank.Name} (varsayılan)" : bank.Name));
            }
            SelectedBank = AutomaticBank;
        }
        catch (AskException)
        {
            // Banka listesi alınamazsa otomatik seçimle devam edilir.
        }
    }

    // --- Yardımcılar ---

    private bool CanStart() => _session.IsConnected && !Screen.IsBusy && (ModeOperation is not { } operation || Allows(operation));

    // --- Cihazın desteklediği işlemler ---
    // Bağlı değilken her şey seçilebilir; bağlanınca cihazın bildirdiği listeye göre daralır.

    private bool Allows(string operation) => _session.Device is not { } device || device.Supports(operation);

    /// <summary>Satış sekmesi: lisans satış türlerinden birini açıyorsa seçilebilir; türün izni başlatırken denetlenir.</summary>
    public bool CanSale => Allows(AskOperations.Sale) || Allows(AskOperations.Installment)
        || Allows(AskOperations.VariableInstallment) || Allows(AskOperations.PointsSale);
    public bool CanPreAuthOpen => Allows(AskOperations.PreAuth);
    public bool CanPreAuthClose => Allows(AskOperations.PreAuthClose);
    public bool CanPreAuthCancel => Allows(AskOperations.PreAuthCancel);
    public bool CanPreAuth => CanPreAuthOpen || CanPreAuthClose || CanPreAuthCancel;
    /// <summary>
    /// İptal sekmesi: satış iptali ya da açık batch'teki ön provizyonun iptali açıksa seçilebilir. Hangisinin gerektiğini
    /// asıl işlem belirler; cihaz asıl işlemi bulunca denetler.
    /// </summary>
    public bool CanVoid => Allows(AskOperations.Void) || Allows(AskOperations.PreAuthVoid);
    /// <summary>İade sekmesi: eşleniksiz iade ya da RRN ile iade açıksa seçilebilir; asıl işlem alanı hangisi olduğunu belirler.</summary>
    public bool CanRefund => Allows(AskOperations.Refund) || Allows(AskOperations.RefundWithRrn);
    public bool CanQueryAtPos => Allows(AskOperations.CheckTransaction);

    /// <summary>
    /// Seçili işlemin lisanstaki adı. Sonuç sorgusunun adı yoktur (<c>null</c>): lisans işlemi değil protokol mesajıdır,
    /// ASK her zaman yanıtlar.
    /// </summary>
    private string? ModeOperation => Mode switch
    {
        PaymentMode.PreAuth => PreAuthStep switch
        {
            PreAuthStep.Close => AskOperations.PreAuthClose,
            PreAuthStep.Cancel => AskOperations.PreAuthCancel,
            _ => AskOperations.PreAuth,
        },
        PaymentMode.Void => Allows(AskOperations.Void) ? AskOperations.Void : AskOperations.PreAuthVoid,
        PaymentMode.Refund => Blank(OriginalReference) is null && Blank(PosNumber) is null
            ? AskOperations.Refund
            : AskOperations.RefundWithRrn,
        PaymentMode.Query => QueryKind == QueryKind.Result ? null : AskOperations.CheckTransaction,
        _ => SaleOperation,
    };

    /// <summary>Satış türünün lisanstaki adı: tek çekim, taksitli satış, vade farklı taksit ya da puan kullanımı ayrı izindir.</summary>
    private string SaleOperation => SelectedSaleType?.Type switch
    {
        SaleType.VariableInstallment => AskOperations.VariableInstallment,
        SaleType.PointsSale => AskOperations.PointsSale,
        _ => (SelectedInstallment?.Count ?? 0) > 1 ? AskOperations.Installment : AskOperations.Sale,
    };

    /// <summary>Yeni cihaz bağlanınca seçili işlem orada yoksa desteklenen ilk işleme geçilir.</summary>
    private void FitToDevice()
    {
        foreach (var name in new[] { nameof(CanSale), nameof(CanPreAuthOpen), nameof(CanPreAuthClose), nameof(CanPreAuthCancel),
                     nameof(CanPreAuth), nameof(CanVoid), nameof(CanRefund), nameof(CanQueryAtPos) })
        {
            OnPropertyChanged(name);
        }
        if (Mode == PaymentMode.PreAuth && !CanPreAuth)
        {
            Mode = PaymentMode.Sale;
        }
        else if (Mode == PaymentMode.PreAuth && !Allows(ModeOperation!))
        {
            PreAuthStep = CanPreAuthOpen ? PreAuthStep.Open : CanPreAuthClose ? PreAuthStep.Close : PreAuthStep.Cancel;
        }
        if (QueryKind != QueryKind.Result && !CanQueryAtPos)
        {
            QueryKind = QueryKind.Result;
        }
        StartCommand.NotifyCanExecuteChanged();
    }

    private bool CanRecover() => _session.CanRecover && !Screen.IsBusy;

    /// <summary>
    /// Formdaki ortak alanları (açıklama, kart bekleme süresi, Metadata, banka, adisyon) isteğe ekler. Bir alan geçersizse
    /// uyarı gösterir ve null döner; istek gönderilmez.
    /// </summary>
    private T? Extras<T>(T request) where T : PaymentRequestBase
    {
        var description = Blank(Description);
        if (description is { Length: > PaymentRequestBase.MaxDescriptionLength })
        {
            Notice = new Notice(Tone.Bad, $"Açıklama en fazla {PaymentRequestBase.MaxDescriptionLength} karakter olabilir.");
            return null;
        }
        TimeSpan? timeout = null;
        if (Blank(CardTimeout) is { } seconds)
        {
            if (!int.TryParse(seconds, out var value) || value <= 0)
            {
                Notice = new Notice(Tone.Bad, "Kart bekleme süresi sıfırdan büyük bir saniye olmalı.");
                return null;
            }
            timeout = TimeSpan.FromSeconds(value);
        }
        JsonObject? metadata = null;
        if (Blank(MetadataText) is { } json)
        {
            try
            {
                metadata = JsonNode.Parse(json) as JsonObject;
            }
            catch (JsonException)
            {
                // Aşağıda bildirilir.
            }
            if (metadata is null)
            {
                Notice = new Notice(Tone.Bad, "Metadata bir JSON nesnesi olmalı.", "Örnek: {\"Kasa\":\"1\",\"Kasiyer\":\"Ayşe\"}");
                return null;
            }
        }
        return (T)((PaymentRequestBase)request with
        {
            Description = description,
            Timeout = timeout,
            Metadata = metadata,
            AcquirerId = SelectedBank?.AcquirerId,
            GuestCheck = Blank(ZNo) is null && Blank(RNo) is null && Blank(InvoiceNo) is null
                ? null
                : new GuestCheck(Blank(ZNo), Blank(RNo), Blank(InvoiceNo)),
        });
    }

    private bool ReadOriginal(out string? original, out string? number)
    {
        original = Blank(OriginalReference);
        number = Blank(PosNumber);
        if (original is null && number is null)
        {
            Notice = new Notice(Tone.Bad, "Asıl işlemin referans no'sunu ya da RRN / işlem no'sunu girin.");
            return false;
        }
        return true;
    }

    private void ShowResult(PaymentResult result)
    {
        _session.LicenseAccepted();
        // Önce kayıt: kesin sonuç geldi, bir sonraki işlem yeni referansla başlar. Fiş en son çizilir;
        // fiş verisinde bir sorun olsa bile sonuç son işlemlere düşmüş olur.
        if (result.Reference == Reference)
        {
            Reference = NewReference();
        }
        Completed?.Invoke(result);
        Screen.Show(Slip.From(result, _session.Device?.DeviceSerial));
    }

    private Money? ReadAmount()
    {
        if (Amount is not > 0)
        {
            Notice = new Notice(Tone.Bad, "Tutar girin.");
            return null;
        }
        if (Amount > MaxAmount)
        {
            Notice = new Notice(Tone.Bad, $"Tutar en fazla {MaxAmount:N2} TL olabilir.");
            return null;
        }
        return Money.FromLira(decimal.Round(Amount.Value, 2));
    }

    /// <summary>Tek işlemde kabul edilen en büyük tutar (TL). Kuruşa çevrilirken taşmayı da önler.</summary>
    private const decimal MaxAmount = 999_999_999.99m;

    /// <summary>Örnek referans biçimi. Gerçek uygulamada fiş ya da sipariş no'nuzu kullanın.</summary>
    private static string NewReference() => $"HSU-{DateTime.Now:yyMMdd-HHmmss}-{Random.Shared.Next(0x100, 0xFFF):X3}";

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DeviceSession.State) or nameof(DeviceSession.CanRecover) or nameof(DeviceSession.Device))
        {
            OnPropertyChanged(nameof(IsSimulator));
            StartCommand.NotifyCanExecuteChanged();
            RecoverCommand.NotifyCanExecuteChanged();
            if (e.PropertyName == nameof(DeviceSession.Device))
            {
                FitToDevice();
            }
            if (e.PropertyName == nameof(DeviceSession.State) && _session.IsConnected)
            {
                _ = LoadBanksAsync();
            }
        }
    }
}
