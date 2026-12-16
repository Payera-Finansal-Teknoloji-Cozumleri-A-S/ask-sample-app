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
/// TechPOS'un ödeme dışı metotları: gün sonu, son fiş, banka listesi; lisans açıkça listelediğinde kesinti kurtarma,
/// POS menüsü, terminal bilgisi, kurulum ve bakım. Sonuçlar sağdaki terminal ekranında, kısa sonuçlar bu panelde görünür.
/// Lisansın izin vermediği komut pasiftir.
/// </summary>
public sealed partial class TerminalOpsViewModel : ViewModelBase
{
    private readonly DeviceSession _session;

    public TerminalOpsViewModel(DeviceSession session, ScreenViewModel screen)
    {
        _session = session;
        Screen = screen;
        _session.PropertyChanged += OnChanged;
        Screen.PropertyChanged += OnChanged;
    }

    public ScreenViewModel Screen { get; }

    [ObservableProperty]
    public partial Notice? Notice { get; set; }

    /// <summary>Kurulum ve bakım komutları (riskli; lisans açıkça listelemeli).</summary>
    public IReadOnlyList<MaintenanceItem> Maintenance { get; } =
    [
        new(TerminalCommand.KeyExchange, "Anahtar değişimi", "Bankayla şifreleme anahtarı alınır", "Key"),
        new(TerminalCommand.ParamDownload, "Parametre indir", "Terminal parametreleri güncellenir", "Download"),
        new(TerminalCommand.InstallTerminal, "Terminal kurulumu", "Kurulu terminalde bir şey yapmaz", "Settings"),
    ];

    // --- Komutlar ---

    /// <summary>Gün sonu. Referans örnek olarak tarihten üretilir; sonuçta geri döner, yineleme anahtarı değildir.</summary>
    [RelayCommand(CanExecute = nameof(CanEndOfDay))]
    private Task EndOfDayAsync() => RunAsync("Gün sonu", "Bankaya bağlanılıyor", "Batch kapatılıyor; birkaç dakika sürebilir.", async (client, token) =>
    {
        var result = await client.EndOfDayAsync(reference: $"GS-{DateTime.Now:yyMMdd-HHmmss}", cancellationToken: token);
        Screen.Show(Slip.From(result, Terminal));
        return result.Approved ? null : new Notice(Tone.Bad, "Gün sonu alınamadı.", result.Message ?? "");
    }, endOfDay: true);

    /// <summary>Son fişi cihazda yeniden yazdırır. Fişin içeriği gelmez; yalnızca sonuç bildirilir.</summary>
    [RelayCommand(CanExecute = nameof(CanPrintLastReceipt))]
    private Task PrintLastReceiptAsync() => RunAsync("Son fiş", "Fiş yazdırılıyor", "", async (client, token) =>
    {
        var result = await client.PrintLastReceiptAsync(ReceiptCopy.Both, token);
        return result.IsSuccess
            ? new Notice(Tone.Ok, result.Printed ? "Son fiş cihazda yazdırıldı." : "Son fiş komutu tamamlandı.", result.Message ?? "")
            : new Notice(Tone.Bad, $"Son fiş yazdırılamadı: {result.ResultCode.Title().ToLower(Display.Turkish)}.", result.Message ?? "");
    });

    [RelayCommand(CanExecute = nameof(CanAcquirers))]
    private Task AcquirersAsync() => RunAsync("Banka listesi", "Okunuyor", "", async (client, token) =>
    {
        var banks = await client.GetAcquirersAsync(token);
        Screen.Show(new Report("Tanımlı bankalar", banks
            .Select(b => new SlipLine(
                (b.IsDefault ? $"{b.Name} (varsayılan)" : b.Name) + (b.IsActive ? "" : " · kapalı"),
                $"{b.AcquirerId} · {string.Join(", ", b.TerminalNumbers)}"))
            .ToList()));
        return null;
    });

    /// <summary>Elektrik kesintisinden sonra yarım kalan işlemi TechPOS'a tamamlatır; TechPOS'un yanıtı fiş olarak çizilir.</summary>
    [RelayCommand(CanExecute = nameof(CanPowerCutRecovery))]
    private Task PowerCutRecoveryAsync() => RunAsync("Kesinti kurtarma", "TechPOS'a soruluyor", "", async (client, token) =>
    {
        var result = await client.PowerCutRecoveryAsync(token);
        if (result.Pos is { } pos)
        {
            Screen.Show(Slip.From(pos, "KESİNTİ KURTARMA", Terminal));
        }
        return Outcome(result, "Kesinti kurtarma");
    });

    [RelayCommand(CanExecute = nameof(CanOpenMenu))]
    private Task OpenMenuAsync() => RunAsync("POS menüsü", "Menü cihazda açık", "Menü kapanınca sonuç gelir.", async (client, token) =>
        Outcome(await client.OpenPosMenuAsync(token), "POS menüsü"));

    [RelayCommand(CanExecute = nameof(CanTerminalInfo))]
    private Task TerminalInfoAsync() => RunAsync("Terminal bilgisi", "Okunuyor", "", async (client, token) =>
    {
        var info = await client.GetTerminalInfoAsync(token);
        Screen.Show(new Report("Terminal bilgisi",
        [
            new("Terminal no", info.TerminalNo ?? "-"),
            new("İşyeri no", info.MerchantNo ?? "-"),
            new("GİB seri no", info.PaymentSerialNo ?? "-"),
            new("Batch no", info.BatchNo ?? "-"),
            new("TechPOS sürümü", $"{info.AppVersion ?? "-"} · sözleşme {info.ContractVersion}"),
            new("Kip", info.Mode ?? "-"),
            new("Kurulum", info.SetupComplete ? "Tamam" : $"Eksik (anahtar {(info.KeysLoaded ? "var" : "yok")}, parametre {(info.ParamsLoaded ? "var" : "yok")})"),
            new("Son gün sonu", info.LastEndOfDay?.ToString("dd.MM.yyyy HH:mm", Display.Turkish) ?? "-"),
            new("Son parametre", info.LastParamDownload?.ToString("dd.MM.yyyy HH:mm", Display.Turkish) ?? "-"),
        ]));
        return null;
    });

    /// <summary>Bakım komutu seçildi: hemen çalışır.</summary>
    [RelayCommand(CanExecute = nameof(CanRunMaintenance))]
    private Task SelectMaintenanceAsync(MaintenanceItem? item) => item is null ? Task.CompletedTask : RunMaintenanceAsync(item);

    private Task RunMaintenanceAsync(MaintenanceItem item) => RunAsync(item.Title, "Komut cihazda yürüyor", "Birkaç dakika sürebilir.", async (client, token) =>
        Outcome(await client.RunCommandAsync(item.Command, token), item.Title));

    private static Notice Outcome(CommandResult result, string title) => result.IsSuccess
        ? new Notice(Tone.Ok, $"{title}: {result.ResultCode.Title().ToLower(Display.Turkish)}.", result.Message ?? "")
        : new Notice(Tone.Bad, $"{title}: {result.ResultCode.Title().ToLower(Display.Turkish)}.", result.Message ?? "");

    /// <summary>Ortak akış: komut terminal ekranında yürür; hata ve kısa sonuç bu panelde bildirilir.</summary>
    private async Task RunAsync(string title, string stage, string detail, Func<AskClient, CancellationToken, Task<Notice?>> run, bool endOfDay = false)
    {
        Notice = null;
        try
        {
            await Screen.RunAsync(title, null, stage, detail, async token => Notice = await run(_session.Client, token));
        }
        catch (AskErrorException error) when (endOfDay && error.Code == AskErrorCodes.OperationNotAllowed)
        {
            // Gün sonunda bu kodun iki nedeni olabilir: TSM'de uzaktan gün sonu kapalı ya da lisans gün sonunu kapsamıyor.
            Notice = new Notice(Tone.Bad, "Gün sonuna izin verilmiyor.",
                $"TSM'de harici uygulamadan gün sonu kapalı ya da lisansınız gün sonunu kapsamıyor. Kod: {error.Code}");
        }
        catch (AskErrorException error) when (endOfDay && error.Code == AskErrorCodes.DeviceUnavailable)
        {
            // Bu kod gün sonunda iki şey demek olabilir: komut hiç başlamadı (hizmet dışı, TechPOS'a ulaşılamadı) ya da
            // TechPOS komut sürerken gitti ("sonuç belirsiz"): batch kapanmış olabilir. Ayrımı cihazın iletisi yapar.
            _session.Note(error);
            var said = error.DeviceMessage?.Trim().TrimEnd('.');
            Notice = said is not null && said.Contains("belirsiz", StringComparison.OrdinalIgnoreCase)
                ? new Notice(Tone.Warn, "Gün sonu sonucu belirsiz.",
                    "Komut sürerken TechPOS yanıt vermeyi kesti. " + UncertainEndOfDay + $" Kod: {error.Code}")
                : new Notice(Tone.Bad, "Gün sonu başlatılamadı.",
                    $"{(string.IsNullOrEmpty(said) ? "Cihaz hizmet dışı ya da TechPOS hazır değil" : said)}. Batch açık. Kod: {error.Code}");
        }
        catch (AskErrorException error) when (endOfDay && error.Code is AskErrorCodes.PosTimeout or AskErrorCodes.InternalError or AskErrorCodes.Timeout)
        {
            // TechPOS süresinde yanıt vermedi ya da cihaz yanıtı veremedi: gün sonu tamamlanmış olabilir.
            _session.Note(error);
            Notice = new Notice(Tone.Warn, "Gün sonu sonucu belirsiz.",
                $"{AskErrorCodes.Describe(error.Code)}. {UncertainEndOfDay} Kod: {error.Code}");
        }
        catch (AskErrorException error)
        {
            _session.Note(error);
            Notice = Display.Explain(error);
        }
        catch (Exception error) when (endOfDay && error is AskConnectionException or AskTimeoutException)
        {
            Notice = new Notice(Tone.Warn, "Gün sonu sonucu belirsiz.", $"{error.Message} {UncertainEndOfDay}");
        }
        catch (OperationCanceledException)
        {
            Notice = new Notice(Tone.Warn, "Bekleme bırakıldı.", "Komut cihazda sürüyor olabilir.");
        }
        catch (AskException error)
        {
            Notice = new Notice(Tone.Bad, error.Message);
        }
    }

    private const string UncertainEndOfDay =
        "Batch kapanmış olabilir: tekrar denemeden önce son gün sonu zamanına bakın (Terminal bilgisi ya da cihazdaki TechPOS).";

    private string? Terminal => _session.Device?.DeviceSerial;

    private bool CanRun() => _session.IsConnected && !Screen.IsBusy;

    // Lisans izin vermiyorsa komut pasiftir; basılıp hata alınmaz.
    private bool Allows(string operation) => _session.Device?.Supports(operation) == true;
    private bool CanEndOfDay() => CanRun() && Allows(AskOperations.EndOfDay);
    private bool CanPrintLastReceipt() => CanRun() && Allows(AskOperations.PrintLastReceipt);
    private bool CanAcquirers() => CanRun() && Allows(AskOperations.AcquirerList);
    private bool CanPowerCutRecovery() => CanRun() && Allows(AskOperations.PowerCutRecovery);
    private bool CanOpenMenu() => CanRun() && Allows(AskOperations.OpenPosMenu);
    private bool CanTerminalInfo() => CanRun() && Allows(AskOperations.PropertiesInfo);
    private bool CanRunMaintenance(MaintenanceItem? item) => CanRun() && item is not null && Allows(Display.OperationName(item.Command));

    private static readonly string[] AllOperations =
    [
        AskOperations.EndOfDay, AskOperations.PrintLastReceipt, AskOperations.AcquirerList,
        AskOperations.PowerCutRecovery, AskOperations.OpenPosMenu, AskOperations.PropertiesInfo,
    ];

    /// <summary>Bağlı cihaz bazı komutları desteklemiyorsa kısa açıklama; hepsi destekleniyorsa boş.</summary>
    public string? SupportHint => _session.Device is { } device && !AllOperations.All(device.Supports)
        ? "Soluk komutlara lisansınız izin vermiyor. Riskli komutlar (kurtarma, menü, terminal bilgisi, bakım) lisansta açıkça listelenmeli."
        : null;

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DeviceSession.State) or nameof(DeviceSession.Device) or nameof(ScreenViewModel.IsBusy))
        {
            OnPropertyChanged(nameof(SupportHint));
            EndOfDayCommand.NotifyCanExecuteChanged();
            PrintLastReceiptCommand.NotifyCanExecuteChanged();
            AcquirersCommand.NotifyCanExecuteChanged();
            PowerCutRecoveryCommand.NotifyCanExecuteChanged();
            OpenMenuCommand.NotifyCanExecuteChanged();
            TerminalInfoCommand.NotifyCanExecuteChanged();
            SelectMaintenanceCommand.NotifyCanExecuteChanged();
        }
    }
}

/// <summary>Kurulum ve bakım listesindeki bir komut.</summary>
/// <param name="Icon">Simge anahtarı (Themes/Icons.axaml, "Icon." öneki olmadan).</param>
public sealed record MaintenanceItem(TerminalCommand Command, string Title, string Detail, string Icon);
