// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

namespace Payera.Ask.Client;

// TechPOS'un ödeme dışı komutlarının sonuçları: gün sonu, son fiş, banka listesi, terminal bilgisi, kurulum ve bakım.

/// <summary>TechPOS'un komut sonuç kodu (<c>COMMAND_RESULT.ResultCode</c>).</summary>
public enum PosResultCode
{
    /// <summary>Tamamlandı.</summary>
    Approved = 0,
    /// <summary>Reddedildi.</summary>
    Declined = 1,
    /// <summary>Kasiyer ya da kart sahibi vazgeçti.</summary>
    Cancelled = 2,
    /// <summary>Süre doldu.</summary>
    Timeout = 3,
    /// <summary>TechPOS'ta başka bir işlem sürüyor.</summary>
    Busy = 4,
    /// <summary>Terminal kurulu değil: anahtar ya da parametre yok.</summary>
    NotProvisioned = 5,
    /// <summary>İstek hatalı.</summary>
    BadRequest = 6,
    /// <summary>Komut bu TechPOS sürümünde ya da kipte yok.</summary>
    NotSupported = 7,
    /// <summary>Hata.</summary>
    Error = 8,
}

/// <summary>TechPOS'un kurulum ve bakım komutları. Riskli işlemlerdir: lisansınız açıkça listelemelidir.</summary>
public enum TerminalCommand
{
    /// <summary>Bankayla anahtar değişimi.</summary>
    KeyExchange,
    /// <summary>Parametre indirme.</summary>
    ParamDownload,
    /// <summary>Terminal kurulumu (anahtar, parametre, el sıkışma). Kurulu terminalde bir şey yapmaz.</summary>
    InstallTerminal,
}

/// <summary>Terminal bilgisi (<c>PROPERTIES_INFO</c>). Lisansınız açıkça listelediğinde döner.</summary>
public sealed record TerminalInfo
{
    /// <summary>GİB ödeme kaydedici seri numarası.</summary>
    public string? PaymentSerialNo { get; init; }
    /// <summary>İşyeri numarası.</summary>
    public string? MerchantNo { get; init; }
    /// <summary>Terminal numarası.</summary>
    public string? TerminalNo { get; init; }
    /// <summary>Açık batch numarası.</summary>
    public string? BatchNo { get; init; }
    /// <summary>TechPOS sürümü.</summary>
    public string? AppVersion { get; init; }
    /// <summary>TechPOS'un ECR sözleşme sürümü.</summary>
    public int ContractVersion { get; init; }
    /// <summary>GİB seri numarası tanımlı mı.</summary>
    public bool PaymentSerialNoAvailable { get; init; }
    /// <summary>Anahtarlar yüklü mü.</summary>
    public bool KeysLoaded { get; init; }
    /// <summary>Parametreler yüklü mü.</summary>
    public bool ParamsLoaded { get; init; }
    /// <summary>Kurulum tamam mı.</summary>
    public bool SetupComplete { get; init; }
    /// <summary>Son başarılı gün sonu.</summary>
    public DateTime? LastEndOfDay { get; init; }
    /// <summary>Son parametre indirme.</summary>
    public DateTime? LastParamDownload { get; init; }
    /// <summary>TechPOS'un kipi: STANDALONE, ECR ya da GMU.</summary>
    public string? Mode { get; init; }
}

/// <summary>
/// Ekran açan terminal komutunun sonucu (<c>COMMAND_RESULT</c>): son fiş, kesinti kurtarma, POS menüsü, kurulum ve bakım.
/// </summary>
/// <param name="Command">Komutun adı (ör. <c>PRINT_LAST_RECEIPT</c>).</param>
/// <param name="ResultCode">TechPOS'un sonuç kodu.</param>
/// <param name="Message">TechPOS'un iletisi.</param>
/// <param name="Printed">Fiş basıldı mı (son fiş).</param>
public sealed record CommandResult(string Command, PosResultCode ResultCode, string? Message, bool Printed)
{
    /// <summary>Komut başarılı mı.</summary>
    public bool IsSuccess => ResultCode == PosResultCode.Approved;

    /// <summary>TechPOS'un işlem yanıtı: son fiş ve kesinti kurtarmada dolu (fiş verisiyle), diğer komutlarda boş.</summary>
    public PosResponse? Pos { get; init; }
}

/// <summary>Gün sonunda bir para biriminin toplamları.</summary>
/// <param name="CurrencyCode">ISO 4217 sayısal kod.</param>
/// <param name="PositiveAmount">Satış toplamı.</param>
/// <param name="PositiveCount">Satış adedi.</param>
/// <param name="NegativeAmount">İade/iptal toplamı.</param>
/// <param name="NegativeCount">İade/iptal adedi.</param>
public sealed record CurrencyTotal(string CurrencyCode, Money PositiveAmount, int PositiveCount, Money NegativeAmount, int NegativeCount);

/// <summary>Gün sonunun (batch kapama) sonucu.</summary>
/// <param name="Approved">Gün sonu onaylandı mı.</param>
/// <param name="Message">TechPOS'un mesajı.</param>
/// <param name="ResponseCode">Bankanın yanıt kodu.</param>
/// <param name="BatchNo">Kapanan batch numarası.</param>
/// <param name="ZNo">Kapanan Z raporu numarası.</param>
/// <param name="CompletedAt">Gün sonunun zamanı.</param>
/// <param name="Totals">Para birimi bazında toplamlar.</param>
/// <param name="SlipData">
/// Gün sonu fişi, TechPOS'un verdiği haliyle. Yalnızca TSM'de <c>PrintOwner</c> 2 ise (fişi siz basıyorsanız) ve TechPOS
/// fiş verisi döndürdüyse dolu.
/// </param>
public sealed record EndOfDayResult(
    bool Approved,
    string? Message,
    string? ResponseCode,
    string? BatchNo,
    string? ZNo,
    DateTime? CompletedAt,
    IReadOnlyList<CurrencyTotal> Totals,
    string? SlipData)
{
    /// <summary>TechPOS'un işlem durumu: STATUS_SUCCESS (gün sonu tamamlandı) ya da STATUS_ERROR.</summary>
    public string? Status { get; init; }

    /// <summary>İstekte verdiğiniz referans; vermediyseniz boş.</summary>
    public string? Reference { get; init; }
}

/// <summary>Cihazda tanımlı, işlem yapılabilen bir banka.</summary>
/// <param name="AcquirerId">Banka kodu. Ödeme isteğinde <see cref="PaymentRequestBase.AcquirerId"/> olarak verilir.</param>
/// <param name="Name">Banka adı.</param>
/// <param name="IsDefault">Varsayılan banka mı.</param>
public sealed record Acquirer(string AcquirerId, string Name, bool IsDefault)
{
    /// <summary>Bu bankanın cihazdaki terminal numaraları.</summary>
    public IReadOnlyList<string> TerminalNumbers { get; init; } = [];
    /// <summary>İşyeri numarası.</summary>
    public string? MerchantNo { get; init; }
    /// <summary>Banka işlem yapabilir durumda mı. Etkin olmayan banka da listelenir; ödeme için seçtirmeyin.</summary>
    public bool IsActive { get; init; } = true;
}
