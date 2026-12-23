// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;
using Payera.Ask.Client;

namespace Payera.Ask.SampleApp.ViewModels;

/// <summary>Uyarı ve sonuç renkleri. Görünümde <c>Classes.ok</c> gibi sınıflara bağlanır.</summary>
public enum Tone
{
    Neutral,
    Ok,
    Warn,
    Bad,
}

/// <summary>Kısa uyarı satırı (ret, bağlantı kopması, komut sonucu).</summary>
/// <param name="ShowRecover">"Sonucu getir" düğmesi gösterilsin mi.</param>
public sealed record Notice(Tone Tone, string Title, string Detail = "", bool ShowRecover = false)
{
    public bool IsOk => Tone == Tone.Ok;
    public bool IsWarn => Tone == Tone.Warn;
    public bool IsBad => Tone == Tone.Bad;
    public bool HasDetail => Detail.Length > 0;
}

/// <summary>Slip üzerindeki bir satır.</summary>
public sealed record SlipLine(string Label, string Value);

/// <summary>Fiş satırı. <see cref="Big"/>: gün sonu fişinde FONT1 (büyük, kalın, 32 sütun).</summary>
public sealed record ReceiptLine(string Text, bool Big);

/// <summary>
/// Sağdaki terminal ekranında gösterilen fiş. Fişi harici uygulama basıyorsa (TSM PrintOwner 2) cihazın gönderdiği
/// fiş metni (<see cref="Receipt"/>) çizilir; göndermediyse işlemin özetinden bir slip kurulur.
/// </summary>
public sealed record Slip(
    Tone Tone,
    string Operation,
    string Amount,
    string Status,
    string Advice,
    string Date,
    string Time,
    string Terminal,
    IReadOnlyList<SlipLine> Lines)
{
    public bool IsOk => Tone == Tone.Ok;
    public bool IsWarn => Tone == Tone.Warn;
    public bool IsBad => Tone == Tone.Bad;

    /// <summary>Basılacak fiş satırları (müşteri nüshası ya da gün sonu fişi). Boşsa özet slip gösterilir.</summary>
    public IReadOnlyList<ReceiptLine>? Receipt { get; init; }

    public bool HasReceipt => Receipt is { Count: > 0 };
    public bool HasSummary => !HasReceipt;

    /// <summary>Fiş düz metin olarak: yazıcıya, cihaza ya da dosyaya gönderilecek hali.</summary>
    public string ReceiptText => Receipt is { } lines ? string.Join(Environment.NewLine, lines.Select(l => l.Text)) : "";

    /// <summary>Ödeme sonucu, sonuç sorgusu ya da TechPOS'ta işlem sorgusu.</summary>
    /// <param name="title">Başlık; boşsa işlemin adı.</param>
    public static Slip From(PaymentResult r, string? terminal, string? title = null)
    {
        var at = (r.CompletedAt ?? DateTimeOffset.Now).LocalDateTime;
        var lines = new List<SlipLine>();
        if (r.AuthCode is { } auth) lines.Add(new("ONAY KODU", auth));
        if (r.Operation == PaymentOperation.Sale) lines.Add(new("TAKSİT", r.Installment > 1 ? $"{r.Installment} TAKSİT" : "PEŞİN"));
        if (r.Reference is { } reference) lines.Add(new("REF NO", reference));
        if (r.ErrorCode is { } code) lines.Add(new("HATA KODU", code));
        if (r.ErrorMessage is { } reason) lines.Add(new("NEDEN", reason));
        if (r.Pos is { } pos) lines.AddRange(PosLines(pos));
        if (r.Printed) lines.Add(new("FİŞ", "CİHAZDA BASILDI"));

        return new Slip(
            r.Status.Tone(),
            (title ?? r.Title()).ToUpper(Display.Turkish),
            r.Amount.MinorUnits > 0 ? r.Amount.ToString() : "",
            r.Status.SlipTitle(),
            r.HasSlipText ? $"{r.Status.Advice(r.ErrorCode, r.ErrorMessage)} Fişi siz basın." : r.Status.Advice(r.ErrorCode, r.ErrorMessage),
            at.ToString("dd.MM.yyyy", Display.Turkish),
            at.ToString("HH:mm:ss", Display.Turkish),
            terminal ?? "-",
            lines)
        {
            // Fişi siz basıyorsanız cihazın gönderdiği düz metin; değilse TechPOS'un müşteri fişi (Pos.CustomerSlip).
            Receipt = r.SlipText?.Select(line => new ReceiptLine(line, false)).ToList() ?? Display.ParseReceipt(r.Pos?.CustomerSlip),
        };
    }

    /// <summary>TechPOS'un yanıtından fiş: kesinti kurtarma gibi PaymentResult'sız yanıtlar için.</summary>
    public static Slip From(PosResponse pos, string title, string? terminal)
    {
        var at = pos.TransDateTime ?? DateTime.Now;
        return new Slip(
            pos.Approved ? Tone.Ok : Tone.Bad,
            title,
            pos.Amount > 0 ? Money.FromKurus(pos.Amount).ToString() : "",
            pos.Approved ? "ONAYLANDI" : "ONAYLANMADI",
            pos.Message ?? "",
            at.ToString("dd.MM.yyyy", Display.Turkish),
            at.ToString("HH:mm:ss", Display.Turkish),
            terminal ?? "-",
            PosLines(pos).ToList()) { Receipt = Display.ParseReceipt(pos.CustomerSlip) };
    }

    /// <summary>TechPOS yanıtının fişte gösterilen alanları (kart, banka, işlem numaraları).</summary>
    private static IEnumerable<SlipLine> PosLines(PosResponse pos)
    {
        if (pos.MaskedPan is { } pan) yield return new("KART", $"{pan} {pos.CardType switch { "C" => "KREDİ", "D" => "BANKA", _ => "" }}".TrimEnd());
        if (pos.Rrn is { } rrn) yield return new("RRN", rrn);
        if (pos.ProcessNumber is { } process) yield return new("İŞLEM NO", process);
        if (pos.BatchNo is { } batch) yield return new("BATCH NO", batch);
        if (pos.AcquirerId is { } bank) yield return new("BANKA", bank);
        if (pos.TerminalNo is { } terminal) yield return new("TERMİNAL", terminal);
        if (pos.MerchantNo is { } merchant) yield return new("İŞYERİ", merchant);
        if (pos.OperationCode is { } code) yield return new("İŞLEM KODU", code);
        if (pos.ResponseCode is { } response) yield return new("YANIT KODU", response);
    }

    /// <summary>Gün sonu raporu. Fişi harici uygulama basıyorsa gün sonu fişi de çizilir.</summary>
    public static Slip From(EndOfDayResult r, string? terminal)
    {
        var at = r.CompletedAt ?? DateTime.Now;
        var lines = new List<SlipLine>();
        if (r.BatchNo is { } batch) lines.Add(new("BATCH NO", batch));
        if (r.ZNo is { } z) lines.Add(new("Z NO", z));
        if (r.Reference is { } reference) lines.Add(new("REF NO", reference));
        foreach (var total in r.Totals)
        {
            lines.Add(new($"SATIŞ ({total.PositiveCount})", total.PositiveAmount.ToString()));
            lines.Add(new($"İADE/İPTAL ({total.NegativeCount})", total.NegativeAmount.ToString()));
        }
        var net = r.Totals.Sum(t => t.PositiveAmount.MinorUnits - t.NegativeAmount.MinorUnits);
        var receipt = Display.ParseReceipt(r.SlipData);
        return new Slip(
            r.Approved ? Tone.Ok : Tone.Bad,
            "GÜN SONU",
            Money.FromKurus(net).ToString(),
            r.Approved ? "BAŞARILI" : "BAŞARISIZ",
            (r.Approved ? "Batch kapandı." : r.Message ?? "Gün sonu alınamadı.") + (receipt is { Count: > 0 } ? " Fişi siz basın." : ""),
            at.ToString("dd.MM.yyyy", Display.Turkish),
            at.ToString("HH:mm:ss", Display.Turkish),
            terminal ?? "-",
            lines) { Receipt = receipt };
    }
}

/// <summary>Banka listesi gibi kâğıt olmayan sonuçlar.</summary>
public sealed record Report(string Title, IReadOnlyList<SlipLine> Rows);

/// <summary>Satış türü seçeneği (Satış sekmesi).</summary>
public sealed record SaleTypeOption(SaleType Type, string Title)
{
    public override string ToString() => Title;
}

/// <summary>Taksit seçeneği.</summary>
public sealed record InstallmentOption(int Count)
{
    public override string ToString() => Count <= 1 ? "Peşin" : $"{Count} taksit";
}

/// <summary>Banka seçeneği. <see cref="AcquirerId"/> boşsa banka cihaza bırakılır.</summary>
public sealed record BankOption(string? AcquirerId, string Title)
{
    public override string ToString() => Title;
}

/// <summary>
/// Ekranda görünen bütün metinler tek yerde. Kendi uygulamanızda aynen kullanabilir ya da değiştirebilirsiniz.
/// </summary>
public static class Display
{
    public static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static string Title(this PaymentStatus status) => status switch
    {
        PaymentStatus.Approved => "Onaylandı",
        PaymentStatus.Declined => "Reddedildi",
        PaymentStatus.Timeout => "Zaman aşımı",
        PaymentStatus.Cancelled => "Vazgeçildi",
        PaymentStatus.Failed => "Başarısız",
        PaymentStatus.Pending => "Sürüyor",
        _ => "Sonuç belirsiz",
    };

    public static string SlipTitle(this PaymentStatus status) => status.Title().ToUpper(Turkish);

    /// <summary>
    /// Kasiyere ne olduğunu ve ne yapacağını söyleyen kısa metin. Neden, cihazın bildirdiği açıklamadır
    /// (<see cref="PaymentResult.ErrorMessage"/>: TechPOS'un ya da bankanın iletisi); yoksa durumun genel anlamı yazılır.
    /// Kod bankanın ya da TechPOS'un kodudur. Ret her zaman kart sorunu değildir (ör. 91: kart bankasına ulaşılamadı),
    /// bu yüzden "başka kart" tek seçenek olarak sunulmaz.
    /// </summary>
    public static string Advice(this PaymentStatus status, string? errorCode = null, string? errorMessage = null)
    {
        var reason = Sentence(errorMessage);
        var code = errorCode is { Length: > 0 } ? $" Kod: {errorCode}." : "";
        return status switch
        {
            PaymentStatus.Approved => "İşlem onaylandı.",
            PaymentStatus.Declined => $"{reason ?? "Banka işlemi onaylamadı."}{code} Çekim yok. Tekrar deneyin ya da başka kart isteyin.",
            PaymentStatus.Timeout => $"{reason ?? "Kart okutulmadı."}{code} Çekim yok.",
            PaymentStatus.Cancelled => $"{reason ?? "Cihaz ekranından vazgeçildi."}{code} Çekim yok.",
            PaymentStatus.Failed => $"{reason ?? "İşlem tamamlanmadı."}{code} Çekim yok.",
            PaymentStatus.Pending => "İşlem cihazda sürüyor. Sonucu birazdan yeniden sorun.",
            _ => $"{(reason is null ? "" : reason + " ")}Çekim olmuş olabilir. Tekrar çekmeyin: Sorgu sekmesinde \"TechPOS'ta, referansla\" sorgulayın.",
        };
    }

    public static Tone Tone(this PaymentStatus status) => status switch
    {
        PaymentStatus.Approved => ViewModels.Tone.Ok,
        PaymentStatus.Unknown or PaymentStatus.Pending => ViewModels.Tone.Warn,
        _ => ViewModels.Tone.Bad,
    };

    /// <summary>İşlemin kısa adı; satışta satış türüyle birlikte.</summary>
    public static string Title(this PaymentResult result) => result.Operation switch
    {
        PaymentOperation.Sale => result.SaleType switch
        {
            SaleType.PointsSale => "Puan kullanımı",
            SaleType.VariableInstallment => "Vade farklı taksit",
            SaleType.Installment => "Taksitli satış",
            _ => result.Installment > 1 ? "Taksitli satış" : "Satış",
        },
        { } operation => operation.Title(),
        null => "İşlem",
    };

    public static string Title(this PaymentOperation operation) => operation switch
    {
        PaymentOperation.Void => "İptal",
        PaymentOperation.Refund => "İade",
        PaymentOperation.PreAuth => "Ön provizyon",
        PaymentOperation.PreAuthClose => "Ön prov. kapama",
        PaymentOperation.PreAuthCancel => "Ön prov. iptali",
        _ => "Satış",
    };

    public static string Text(this PaymentStage stage) => stage switch
    {
        PaymentStage.CardWaiting => "Kart bekleniyor",
        PaymentStage.Started => "İşlem başladı",
        PaymentStage.Processing => "İşlem hazırlanıyor",
        PaymentStage.Online => "Provizyon bekleniyor",
        PaymentStage.Printing => "Fiş basılıyor",
        PaymentStage.SelectApplication => "Kart uygulaması seçiliyor",
        PaymentStage.SelectAcquirer => "Banka seçiliyor",
        PaymentStage.SelectPoints => "Puan seçiliyor",
        PaymentStage.SelectDepartment => "Bölüm seçiliyor",
        PaymentStage.OnlineConfirmation => "Müşteri onayı bekleniyor",
        PaymentStage.FarmerCardCredit => "Çiftçi Kart bilgileri giriliyor",
        PaymentStage.ChipReadFailed => "Çip okunamadı",
        PaymentStage.ContactlessLimitExceeded => "Temassız limit aşıldı",
        PaymentStage.UseChipInterface => "Kartı çipten okutun",
        PaymentStage.PinEntry => "Şifre bekleniyor",
        PaymentStage.PinEntered => "Şifre girildi",
        PaymentStage.CardRemoved => "Kart çekildi",
        PaymentStage.AcquirerSelected => "Banka seçildi",
        PaymentStage.SelectTerminal => "Terminal seçiliyor",
        PaymentStage.TerminalSelected => "Terminal seçildi",
        PaymentStage.CardReading => "Kart okunuyor",
        PaymentStage.CardRead => "Kart okundu",
        PaymentStage.QrScreenOpen => "Karekod hazırlanıyor",
        PaymentStage.QrCreated => "Karekod ekranda",
        PaymentStage.ManualEntry => "Kart no elle giriliyor",
        PaymentStage.PinBypassed => "Şifresiz devam ediliyor",
        _ => stage.ToString(),
    };

    public static string Detail(this PaymentStage stage) => stage switch
    {
        PaymentStage.CardWaiting => "Müşteri kartı taksın, okutsun ya da temassız yaklaştırsın.",
        PaymentStage.Online => "Kart okundu, bankadan yanıt bekleniyor.",
        PaymentStage.ChipReadFailed => "Kart başka okuyucudan okutulacak.",
        PaymentStage.ContactlessLimitExceeded => "Kartı takarak okutun.",
        PaymentStage.UseChipInterface => "Çipli kart: kartı çip okuyucuya takın.",
        PaymentStage.PinEntry => "Müşteri şifresini cihaza girsin.",
        PaymentStage.CardRemoved => "Kartı yeniden okutun.",
        PaymentStage.OnlineConfirmation => "Müşteri işlemi cihaz ekranında onaylasın.",
        PaymentStage.QrCreated => "Müşteri karekodu okutsun.",
        _ => "",
    };

    public static string Text(this AskConnectionState state) => state switch
    {
        AskConnectionState.Connected => "Bağlı",
        AskConnectionState.Connecting => "Bağlanıyor",
        _ => "Bağlı değil",
    };

    public static string Title(this PosResultCode code) => code switch
    {
        PosResultCode.Approved => "Tamamlandı",
        PosResultCode.Declined => "Reddedildi",
        PosResultCode.Cancelled => "Vazgeçildi",
        PosResultCode.Timeout => "Zaman aşımı",
        PosResultCode.Busy => "Meşgul",
        PosResultCode.NotProvisioned => "Terminal kurulu değil",
        PosResultCode.BadRequest => "Hatalı istek",
        PosResultCode.NotSupported => "Desteklenmiyor",
        _ => "Hata",
    };

    /// <summary>Bakım komutunun teldeki adı (lisans denetimi için): <see cref="TerminalCommand.KeyExchange"/> → <c>KEY_EXCHANGE</c>.</summary>
    public static string OperationName(TerminalCommand command) => command switch
    {
        TerminalCommand.KeyExchange => AskOperations.KeyExchange,
        TerminalCommand.ParamDownload => AskOperations.ParamDownload,
        TerminalCommand.InstallTerminal => AskOperations.InstallTerminal,
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Tanımsız terminal komutu."),
    };

    /// <summary>Cihazın kipi, nedeniyle birlikte. Örnek: "Hizmet dışı: saat eşitlenmedi".</summary>
    public static string Text(this DeviceStatus status) => status.Mode switch
    {
        DeviceMode.InService => "Hizmette",
        DeviceMode.Busy => "Meşgul",
        DeviceMode.OutOfService => status.OutOfServiceReason is { } reason ? $"Hizmet dışı: {Reason(reason)}" : "Hizmet dışı",
        DeviceMode.SecurityLock => status.OutOfServiceReason is { } reason ? $"Güvenlik kilidi: {Reason(reason)}" : "Güvenlik kilidi",
        _ => "Bildirilmedi",
    };

    /// <summary><c>STATUS.OutOfServiceReason</c> kodlarının Türkçesi. Tanınmayan kod aynen döner.</summary>
    public static string Reason(string code) => code switch
    {
        "POS_DOWN" => "ödeme uygulaması hazır değil",
        "STATUS" => "cihaz TSM'de aktif değil",
        "MERCHANT" => "işyeri kapalı",
        "COMMAND" => "TSM komutuyla",
        "NTP" => "cihaz saati eşitlenmedi",
        "SAFE_MODE" => "güvenli kip",
        "NOT_ENROLLED" => "cihaz TSM'ye kayıtlı değil",
        "UPDATING" => "uygulama güncelleniyor",
        "SERVICE_MODE" => "yetkili servis modunda",
        "NO_OWNER" => "cihaz yönetim yetkisi yok (teknik servis)",
        "KEY_REJECTED" => "TSM cihaz kimliğini reddetti, yeni aktivasyon kodu gerekli",
        "APP_MISSING" => "yönetilen uygulama yeniden kurulamadı",
        "ASK_DOWN" => "Ara Satış Katmanı çalışmıyor",
        "TAMPERED" => "uygulama bütünlüğü doğrulanamadı",
        _ => code,
    };

    /// <summary>Lisans süresi: "31.12.2026'ya kadar · 39 gün", "Süresiz", "Süresi doldu, tolerans süresinde".</summary>
    public static string Text(this LicenseTerm? license) => license switch
    {
        null => "-",
        { IsUnlimited: true } => "Süresiz",
        { InGrace: true } => $"{license.ValidTo:dd.MM.yyyy} tarihinde bitti, tolerans süresinde",
        { DaysLeft: { } days } => $"{license.ValidTo:dd.MM.yyyy} tarihine kadar · {days} gün",
        _ => $"{license.ValidTo:dd.MM.yyyy} tarihine kadar",
    };

    /// <summary>
    /// Cihazın reddini kasiyere ve geliştiriciye anlatır. Ödeme komutunda <c>ERROR</c> işlemin hiç başlamadığı anlamına
    /// gelir: çekim yoktur. Sonucu belirsiz kodlar (INTERNAL_ERROR, REST TIMEOUT) ödemede kütüphaneden
    /// PaymentInterruptedException olarak gelir; burada yine de "çekim yok" denmez.
    /// </summary>
    /// <param name="payment">Ret bir ödeme komutuna mı geldi ("çekim yok" notu eklenir).</param>
    public static Notice Explain(AskErrorException error, bool payment = false)
    {
        var noCharge = payment ? "İşlem yapılmadı, çekim yok. " : "";
        var code = $"Kod: {error.Code}";
        return error.Code switch
        {
            AskErrorCodes.LicenseInvalid => new Notice(ViewModels.Tone.Bad, "Lisans geçerli değil.",
                $"{noCharge}İstemci kodu ya da anahtar cihazdaki lisansla uyuşmuyor, lisans kaldırılmış ya da başlangıç tarihi " +
                $"gelmemiş. Lisans TSM'de yeni tanımlandıysa cihazda servis menüsünden \"Parametre güncelle\" yapın. {code}"),
            AskErrorCodes.LicenseExpired => new Notice(ViewModels.Tone.Bad, "Lisansın süresi dolmuş.",
                $"{noCharge}Payera'dan lisans yenilemesi isteyin; yenilenince bağlantı kendiliğinden çalışır. {code}"),
            AskErrorCodes.ChannelDisabled => new Notice(ViewModels.Tone.Bad, "Lisans bu bağlantı yolunu kapsamıyor.",
                $"{noCharge}TSM'de lisansın kanal listesine (Channels) bu kanalı ekletin: Wi-Fi / USB 2, Bluetooth 8, REST 6. {code}"),
            // İstek cihazda işlenmiş olabilir: "çekim yok" denmez.
            AskErrorCodes.InternalError or AskErrorCodes.Timeout => new Notice(ViewModels.Tone.Warn, "Sonuç alınamadı.",
                payment
                    ? $"İstek cihazda işlenmiş olabilir; çekim olmuş olabilir. Tekrar çekmeyin, Sonucu getir ile bakın. {code}"
                    : $"Cihaz isteği işleyemedi ya da yanıt süresinde gelmedi; komut çalışmış olabilir. {code}",
                ShowRecover: payment),
            // Bu istek işlenmedi ama aynı referanslı ilk işlem onaylanmış olabilir: önce onun sonucu sorulur.
            AskErrorCodes.DuplicateReference => new Notice(ViewModels.Tone.Warn, "Bu referans başka bir işlemde kullanılmış.",
                "Bu istek işlenmedi. Aynı referansla daha önce farklı tutar, taksit ya da türde bir işlem yapılmış; o işlem " +
                $"onaylanmış olabilir. Önce Sonucu getir ile bakın; ayrı bir işlemse yeni referans no üretin. {code}", ShowRecover: payment),
            // İlk deneme hâlâ sürüyor: çekim olabilir, "çekim yok" denmez.
            AskErrorCodes.InProgress => new Notice(ViewModels.Tone.Warn, "Bu referansla işlem cihazda sürüyor.",
                $"Önceki deneme henüz bitmedi; çekim olabilir. Tekrar başlatmayın, Sonucu getir ile bekleyin. {code}", ShowRecover: payment),
            AskErrorCodes.DeviceUnavailable => new Notice(ViewModels.Tone.Bad,
                payment ? "Cihaz şu an işlem alamıyor." : "Komut çalıştırılamadı ya da sonucu belirsiz.",
                $"{noCharge}{Sentence(error.DeviceMessage) ?? "Cihaz hizmet dışı ya da ödeme uygulaması hazır değil."} Soldan Yenile ile durumu görün. {code}"),
            AskErrorCodes.OperationNotAllowed => new Notice(ViewModels.Tone.Bad, "Bu işleme izin verilmiyor.",
                $"{noCharge}{Sentence(error.DeviceMessage) ?? "İşlem lisansınızda yok ya da cihazda harici uygulamaya kapalı."} {code}"),
            AskErrorCodes.UnknownType => new Notice(ViewModels.Tone.Bad, "Cihaz bu komutu tanımıyor.",
                $"{noCharge}Cihazdaki ASK bu kütüphaneden eski olabilir; ASK'yı güncelleyin. {code}"),
            AskErrorCodes.OriginalNotFound => new Notice(ViewModels.Tone.Bad, "Asıl işlem bulunamadı.",
                $"{noCharge}Asıl işlemin referansını kontrol edin. İşlem bu uygulamadan yapılmadıysa TechPOS numarasıyla deneyin. {code}"),
            AskErrorCodes.OriginalNotApproved => new Notice(ViewModels.Tone.Bad, "Asıl işlem onaylanmamış.",
                $"{noCharge}Onaylanmamış işlem iptal ya da iade edilemez. {code}"),
            AskErrorCodes.DeviceBusy => new Notice(ViewModels.Tone.Warn, "Cihazda başka bir işlem sürüyor.",
                $"{noCharge}Bitmesini bekleyip yeniden deneyin. {code}"),
            AskErrorCodes.InvalidRequest => new Notice(ViewModels.Tone.Bad, "İstek geçersiz.",
                $"{noCharge}{(error.DeviceMessage is { Length: > 0 } detail ? detail + ". " : "")}{code}"),
            _ => new Notice(ViewModels.Tone.Bad, $"{AskErrorCodes.Describe(error.Code)}.", $"{noCharge}{code}"),
        };
    }

    /// <summary>Cihazın açıklamasını noktayla biten tek cümle yapar; boşsa null.</summary>
    private static string? Sentence(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text!.Trim().TrimEnd('.') + ".";

    /// <summary>"SALE, VOID, PRE_AUTH" → "Satış, İptal, Ön provizyon". Yalnızca ödeme ailesi listelenir.</summary>
    public static string Operations(IEnumerable<string> operations)
    {
        var names = operations.Select(o => o switch
        {
            AskOperations.Sale => "Satış",
            AskOperations.Void => "İptal",
            AskOperations.PreAuth => "Ön provizyon",
            AskOperations.PreAuthVoid => "Ön provizyon iptali",
            AskOperations.Refund => "İade",
            AskOperations.RefundWithRrn => "RRN ile iade",
            AskOperations.Installment => "Taksitli satış",
            AskOperations.PointsSale => "Puan kullanımı",
            AskOperations.VariableInstallment => "Vade farklı taksit",
            _ => null,
        }).Where(n => n is not null).ToList();
        return names.Count == 0 ? "-" : string.Join(", ", names);
    }

    /// <summary>
    /// Gün sonu fişini okur. TechPOS fişi cihaz serbest fiş gövdesi olarak verir:
    /// <c>{"lines":[{"format":["FONT1","BOLD"],"line":"..."}]}</c>; satırlar zaten boşlukla hizalıdır, logo (BITMAPFILE)
    /// satırları atlanır. Bu biçimde değilse satır satır düz metin sayılır.
    /// </summary>
    public static IReadOnlyList<ReceiptLine>? ParseReceipt(string? data)
    {
        if (string.IsNullOrWhiteSpace(data)) return null;
        try
        {
            using var document = JsonDocument.Parse(data);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("lines", out var lines)
                && lines.ValueKind == JsonValueKind.Array)
            {
                var result = new List<ReceiptLine>();
                foreach (var line in lines.EnumerateArray())
                {
                    if (line.ValueKind != JsonValueKind.Object) continue;
                    var format = line.TryGetProperty("format", out var f) && f.ValueKind == JsonValueKind.Array
                        ? f.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()).ToList()
                        : [];
                    if (format.Contains("BITMAPFILE")) continue;
                    var text = line.TryGetProperty("line", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() ?? "" : "";
                    result.Add(new ReceiptLine(text.TrimEnd(), format.Contains("FONT1")));
                }
                return result;
            }
        }
        catch (JsonException)
        {
            // JSON değil: düz metin.
        }
        return data.Replace("\r\n", "\n").Split('\n').Select(line => new ReceiptLine(line.TrimEnd(), false)).ToList();
    }
}
