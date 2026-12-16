// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

namespace Payera.Ask.Client;

/// <summary>
/// <see cref="AskClient"/> ayarları. Varsayılanlar ASK'nın kendi sürelerine göre seçildi; çoğu entegrasyonda değiştirmeyin.
/// </summary>
public sealed record AskClientOptions
{
    /// <summary>Bağlantı kurma ve kimlik doğrulama için en uzun süre.</summary>
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Durum, sonuç sorgusu ve ping gibi kısa isteklerin yanıt süresi. Beklemeli sonuç sorgusunda bekleme süresi
    /// buna eklenir.
    /// </summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Ödeme komutlarının en uzun süresi. ASK sonucu kart bekleme süresi artı 120 sn banka payı kadar bekler ve süre
    /// dolunca kendisi <c>UNKNOWN</c> sonuç döner; kart bekleme süresi TSM'de en çok 600 sn olabildiği için en uzun
    /// ödeme 12 dakikadır. Bu süre onun üstünde tutuldu. Süre dolarsa <see cref="PaymentInterruptedException"/> fırlatılır.
    /// </summary>
    public TimeSpan PaymentTimeout { get; init; } = TimeSpan.FromMinutes(13);

    /// <summary>
    /// Bağlantıyı sınamak için bu aralıkla <c>PING</c> gönderilir; kopan hat (çekilen kablo, düşen Wi-Fi) erken fark
    /// edilir. ASK 15 dakika veri gelmeyen bağlantıyı kapatır; PING göndermek zorunlu değildir.
    /// <see cref="TimeSpan.Zero"/>: kapalı.
    /// </summary>
    public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gün sonu ve son fiş komutlarının en uzun süresi. Gün sonu bankaya bağlanır, dakikalar sürebilir.
    /// ASK TechPOS'u 10 dk bekler ve süre dolunca <c>POS_TIMEOUT</c> döner; o yanıt gelebilsin diye biraz daha uzun.
    /// </summary>
    public TimeSpan TerminalCommandTimeout { get; init; } = TimeSpan.FromMinutes(11);

    /// <summary>
    /// <see cref="AskClient.RecoverPaymentAsync"/> sonucu sorarken cihazda bekleme süresi (<c>RESULT.Wait</c>).
    /// İşlem bu sürede biterse sonuç hemen gelir; bitmezse yeniden sorulur. En çok 30 sn.
    /// </summary>
    public TimeSpan RecoveryWait { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>
    /// <see cref="AskClient.RecoverPaymentAsync"/> cihaza ulaşılamazken (ya da beklemeli sorguyu tanımayan eski ASK'da)
    /// bu aralıkla yeniden dener.
    /// </summary>
    public TimeSpan RecoveryPollInterval { get; init; } = TimeSpan.FromSeconds(2);
}
