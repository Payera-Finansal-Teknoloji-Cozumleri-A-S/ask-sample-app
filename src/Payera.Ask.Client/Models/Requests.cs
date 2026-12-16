// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace Payera.Ask.Client;

// Ödeme istekleri. Ortak kural: her istek sizin ürettiğiniz, tekil bir Reference taşır.
//
//   * Reference, ASK'nın çift çekimi önleme anahtarıdır. Aynı Reference ile ikinci kez gelen istek
//     karttan tekrar çekim yapmaz; ilk işlemin sonucu döner.
//   * Bu yüzden Reference'ı sipariş/fiş numaranızdan türetin ve tekrar denemelerde DEĞİŞTİRMEYİN.
//   * En fazla 100 karakter. Örnek: "FIS-2026-000123".
//
//   * Aynı Reference başka işlem türü, tutar, para birimi, taksit ya da satış türüyle gelirse cihaz
//     DUPLICATE_REFERENCE döner. Yalnızca Description ya da Metadata farkı aynı istek sayılır.
//
// İstekler TechPOS'un ECR sözleşmesini (IECRPos) birebir karşılar:
//   SaleRequest        → sale        (SaleType: Sale, Installment, VariableInstallment, PointsSale, OpenPreAuth, ClosePreAuth)
//   VoidRequest        → voidTxn
//   RefundRequest      → refund
//   PreAuthCancelRequest → offBatchPreAuthCancel

/// <summary>
/// TechPOS'un satış türleri (SaleRequest.saleType). Ön provizyon da bir satış türüdür.
/// </summary>
public enum SaleType
{
    /// <summary>Peşin satış.</summary>
    Sale,
    /// <summary>Taksitli satış. <see cref="SaleRequest.Installment"/> en az 2 olmalı.</summary>
    Installment,
    /// <summary>Değişken (esnek) taksitli satış. <see cref="SaleRequest.Installment"/> en az 2 olmalı.</summary>
    VariableInstallment,
    /// <summary>Kart puanıyla satış.</summary>
    PointsSale,
    /// <summary>Ön provizyon açma: tutar karttan bloke edilir, çekilmez.</summary>
    OpenPreAuth,
    /// <summary>
    /// Ön provizyon kapama: bloke edilen tutar (ya da daha azı) çekilir. Açılan ön provizyon
    /// <see cref="SaleRequest.OriginalReference"/> ya da <see cref="SaleRequest.ReferenceNumber"/> ile verilir.
    /// </summary>
    ClosePreAuth,
}

/// <summary>Adisyon bilgisi. TechPOS'a gider ve cihazda saklanır; sonuçta geri dönmez.</summary>
/// <param name="ZNo">İşlemin ait olduğu Z raporu numarası.</param>
/// <param name="RNo">Fiş numarası.</param>
/// <param name="InvoiceNo">Fatura numarası.</param>
public sealed record GuestCheck(string? ZNo = null, string? RNo = null, string? InvoiceNo = null);

/// <summary>Bütün ödeme isteklerinin ortak alanları.</summary>
/// <remarks>
/// Kütüphane sınırları göndermeden önce denetler; aşan istek cihaza gitmez, <see cref="ArgumentException"/> fırlatılır.
/// </remarks>
public abstract record PaymentRequestBase(string Reference)
{
    /// <summary><see cref="Reference"/> için en uzun metin.</summary>
    public const int MaxReferenceLength = 100;

    /// <summary><see cref="Description"/> için en uzun metin.</summary>
    public const int MaxDescriptionLength = 120;

    /// <summary><see cref="Metadata"/> nesnesinin JSON metni için en büyük boyut (UTF-8 bayt).</summary>
    public const int MaxMetadataBytes = 2048;

    /// <summary>
    /// <see cref="Metadata"/>'nın en çok iç içe düzeyi (nesne ve diziler, Metadata'nın kendisi dahil). Cihaz mesajın
    /// tamamını en çok 32 düzey kabul eder; mesajın kendisi bir düzeydir.
    /// </summary>
    public const int MaxMetadataDepth = 31;

    /// <summary><c>ReferenceNumber</c> (TechPOS numarası) için en uzun metin.</summary>
    public const int MaxReferenceNumberLength = 20;

    /// <summary>
    /// Serbest açıklama, en fazla 120 karakter. Fişe basılmaz; cihazdaki ve TSM'deki işlem kaydına yazılır.
    /// Kart verisi ya da kişisel veri koymayın.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Kendi verileriniz (ör. kasa no, kasiyer). Yorumlanmaz, cihazdaki ve TSM'deki işlem kaydına olduğu gibi yazılır.
    /// JSON metni UTF-8 olarak en fazla 2048 bayt, en çok 31 düzey iç içe. Kart verisi ya da kişisel veri koymayın.
    /// </summary>
    public JsonObject? Metadata { get; init; }

    /// <summary>
    /// Kart bekleme süresi. Yalnızca kısaltır: cihaz 10 saniye ile TSM'deki üst sınır (<c>CardWaitTimeoutSec</c>,
    /// varsayılan 60 sn) arasına çeker. Boşsa TSM'deki süre geçerlidir. Tam saniyeye yukarı yuvarlanır.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>
    /// İşlemin yapılacağı banka (<see cref="Acquirer.AcquirerId"/>). Boşsa TSM'nin varsayılan yönlendirme kuralı,
    /// o da yoksa TechPOS seçer.
    /// </summary>
    public string? AcquirerId { get; init; }

    /// <summary>Adisyon bilgisi (Z no, fiş no, fatura no). TechPOS'a gider, sonuçta dönmez.</summary>
    public GuestCheck? GuestCheck { get; init; }
}

/// <summary>Satış: peşin, taksitli, değişken taksitli, puanlı ya da ön provizyon (bkz. <see cref="SaleType"/>).</summary>
/// <param name="Reference">Sizin tekil işlem numaranız; tekrar denemede aynı kalmalı.</param>
/// <param name="Amount">Tutar.</param>
public sealed record SaleRequest(string Reference, Money Amount) : PaymentRequestBase(Reference)
{
    /// <summary>Satış türü. Boşsa taksit sayısına göre <see cref="Payera.Ask.Client.SaleType.Sale"/> ya da <see cref="Payera.Ask.Client.SaleType.Installment"/>.</summary>
    public SaleType? SaleType { get; init; }

    /// <summary>Taksit sayısı. 0 ya da 1: peşin. Üst sınır 99.</summary>
    public int Installment { get; init; }

    /// <summary>Yalnız <see cref="Payera.Ask.Client.SaleType.ClosePreAuth"/>: kapatılacak ön provizyonun Reference'ı.</summary>
    public string? OriginalReference { get; init; }

    /// <summary>
    /// Yalnız <see cref="Payera.Ask.Client.SaleType.ClosePreAuth"/>: ön provizyon ASK'tan geçmediyse TechPOS'taki RRN'si ya da
    /// banka referansı.
    /// </summary>
    public string? ReferenceNumber { get; init; }
}

/// <summary>
/// İptal: gün sonu alınmamış bir işlemin iptali (satış, iade, ön provizyon ya da kapaması). Tutar asıl işlemden alınır.
/// </summary>
/// <param name="Reference">Bu iptal işleminin kendi tekil numarası (asıl işleminkinden farklı).</param>
/// <param name="OriginalReference">İptal edilecek işlemin Reference'ı. ASK'tan geçmemiş işlemde boş bırakıp <see cref="ReferenceNumber"/> verin.</param>
public sealed record VoidRequest(string Reference, string? OriginalReference) : PaymentRequestBase(Reference)
{
    /// <summary>İşlem ASK'tan geçmediyse TechPOS'taki işlem numarası (6 hane) ya da RRN'si (12 hane).</summary>
    public string? ReferenceNumber { get; init; }
}

/// <summary>İade. Kısmi iade yapılabilir. Gün sonu alınmış satış iptal edilemez, iade edilir.</summary>
/// <param name="Reference">Bu iade işleminin kendi tekil numarası.</param>
/// <param name="Amount">İade edilecek tutar.</param>
public sealed record RefundRequest(string Reference, Money Amount) : PaymentRequestBase(Reference)
{
    /// <summary>İade edilen satışın Reference'ı. Hem bu hem <see cref="ReferenceNumber"/> boşsa eşleniksiz iade yapılır.</summary>
    public string? OriginalReference { get; init; }

    /// <summary>Satış ASK'tan geçmediyse TechPOS'taki RRN'si (12 hane) ya da banka referansı (16 hane).</summary>
    public string? ReferenceNumber { get; init; }
}

/// <summary>
/// Batch dışı ön provizyon iptali (BKM 300002): gün sonu alınmış, artık açık batch'te olmayan bir ön provizyonu
/// iptal eder. Açık batch'teki ön provizyon <see cref="VoidRequest"/> ile iptal edilir.
/// </summary>
/// <param name="Reference">Bu iptal işleminin kendi tekil numarası.</param>
/// <param name="Amount">İptal edilen ön provizyonun tutarı.</param>
public sealed record PreAuthCancelRequest(string Reference, Money Amount) : PaymentRequestBase(Reference)
{
    /// <summary>Ön provizyonun Reference'ı (ASK'tan açıldıysa).</summary>
    public string? OriginalReference { get; init; }

    /// <summary>Ön provizyonun TechPOS'taki RRN'si (12 hane) ya da banka referansı (16 hane).</summary>
    public string? ReferenceNumber { get; init; }
}

/// <summary>Son fişin hangi nüshası yeniden yazdırılsın.</summary>
public enum ReceiptCopy
{
    /// <summary>Müşteri ve işyeri nüshası.</summary>
    Both = 0,
    /// <summary>Yalnız müşteri nüshası.</summary>
    Customer = 1,
    /// <summary>Yalnız işyeri nüshası.</summary>
    Merchant = 2,
}
