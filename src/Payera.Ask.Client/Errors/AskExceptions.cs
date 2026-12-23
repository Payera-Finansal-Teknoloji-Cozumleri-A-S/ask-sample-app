// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

namespace Payera.Ask.Client;

// Hata türleri, entegratörün "ne yapmalıyım?" sorusuna göre ayrıldı:
//
//   AskErrorException            Cihaz isteği reddetti. Ödeme komutunda: çekim YAPILMADI. Code'a bakın.
//                                (Ödemede sonucu belirsiz kodlar INTERNAL_ERROR ve REST TIMEOUT bu türle gelmez,
//                                PaymentInterruptedException olur.)
//   PaymentInterruptedException  Ödeme yolda kesildi. Çekim yapılmış olabilir: RecoverPaymentAsync ile sonucu alın.
//   AskConnectionException       Bağlanılamadı ya da bağlantı koptu. Yeniden bağlanın.
//   AskTimeoutException          Cihaz süresinde yanıt vermedi.
//   AskProtocolException         Cihazın yanıtı okunamadı (sürüm uyumsuzluğu). Ödemede kesinti gibi ele alınır.

/// <summary>Bu kütüphanenin bütün hatalarının ortak tabanı.</summary>
public class AskException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// Cihaz isteği <c>ERROR</c> mesajıyla reddetti. Ödeme komutlarında bu, işlemin hiç başlamadığı anlamına gelir.
/// İstisna: sonucu belirsiz kodlar (<see cref="AskErrorCodes.IsOutcomeUncertain"/>) ödemede
/// <see cref="PaymentInterruptedException"/> olarak fırlatılır.
/// </summary>
/// <remarks>Kodların anlamı için <see cref="AskErrorCodes"/>.</remarks>
public sealed class AskErrorException(string code, string? deviceMessage)
    : AskException($"{AskErrorCodes.Describe(code)} [{code}]")
{
    /// <summary>Makinece okunacak hata kodu. Örnek: <c>DEVICE_BUSY</c>. Sabitler: <see cref="AskErrorCodes"/>.</summary>
    public string Code { get; } = code;

    /// <summary>Cihazın gönderdiği açıklama. Geliştirici içindir; son kullanıcıya <see cref="Exception.Message"/> gösterin.</summary>
    public string? DeviceMessage { get; } = deviceMessage;
}

/// <summary>Cihaza bağlanılamadı ya da kurulmuş bağlantı koptu.</summary>
public sealed class AskConnectionException(string message, Exception? innerException = null)
    : AskException(message, innerException);

/// <summary>Cihaz beklenen sürede yanıt vermedi.</summary>
public sealed class AskTimeoutException(string message) : AskException(message);

/// <summary>
/// Cihazın yanıtı geldi ama okunamadı (beklenmeyen alan türü; çoğunlukla ASK ile kütüphane sürümü uyumsuz).
/// Ödeme komutunda <see cref="PaymentInterruptedException"/> olarak bildirilir: işlem cihazda tamamlanmış olabilir.
/// </summary>
public sealed class AskProtocolException(string message, Exception? innerException = null) : AskException(message, innerException);

/// <summary>
/// Ödeme komutu cihaza gönderildi ama sonucu alınamadan bağlantı koptu ya da süre doldu.
/// Cihaz işlemi tamamlamış olabilir; <b>aynı ödemeyi yeni bir referansla tekrar başlatmayın</b>.
/// </summary>
/// <remarks>
/// Doğru adım: <c>await client.RecoverPaymentAsync(ex.Reference)</c>. Kütüphane yeniden bağlanır,
/// işlem hâlâ sürüyorsa bitmesini bekler ve kesin sonucu döner.
/// </remarks>
public sealed class PaymentInterruptedException(string reference, Exception innerException)
    : AskException($"'{reference}' referanslı ödemenin sonucu alınamadı: {innerException.Message}", innerException)
{
    /// <summary>Kesilen ödemenin referansı. Sonucu bu referansla sorgulayın.</summary>
    public string Reference { get; } = reference;
}
