// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

namespace Payera.Ask.Client;

/// <summary>
/// ASK'nın döndürdüğü hata kodları. <see cref="AskErrorException.Code"/> ve
/// <see cref="PaymentResult.ErrorCode"/> bu değerlerden birini taşır.
/// </summary>
public static class AskErrorCodes
{
    // --- Kimlik ve lisans: HELLO'da ve açık oturumdaki HER istekte gelebilir ---

    /// <summary>
    /// Lisans geçerli değil: bilinmeyen istemci kimliği ya da yanlış anahtar, lisans kaldırıldı, başlangıç tarihi gelmedi,
    /// TSM'deki tarih çözülemedi. Oturum kapanmaz; lisans TSM'de düzelince aynı bağlantı çalışmayı sürdürür.
    /// </summary>
    public const string LicenseInvalid = "LICENSE_INVALID";
    /// <summary>Lisansın süresi (tolerans günleri dahil) dolmuş. Her istekte gelebilir.</summary>
    public const string LicenseExpired = "LICENSE_EXPIRED";
    /// <summary>
    /// Lisansın kanal listesi (<c>Channels</c>) bağlanılan kanalı kapsamıyor: Wi-Fi ve USB = 2, Bluetooth = 8, REST = 6.
    /// Kanal cihazda kapalıysa (<c>EnabledChannels</c>'ta yok) bu kod gelmez, bağlantı kurulamaz. Her istekte gelebilir.
    /// </summary>
    public const string ChannelDisabled = "CHANNEL_DISABLED";
    /// <summary>Cihaz bu protokol sürümünü desteklemiyor.</summary>
    public const string ProtocolUnsupported = "PROTOCOL_UNSUPPORTED";
    /// <summary>HELLO gönderilmeden iş isteği gönderildi.</summary>
    public const string NotAuthenticated = "NOT_AUTHENTICATED";
    /// <summary>Mesaj geçerli bir JSON nesnesi değil ya da Type alanı eksik.</summary>
    public const string InvalidMessage = "INVALID_MESSAGE";
    /// <summary>Cihaz bu mesaj türünü tanımıyor.</summary>
    public const string UnknownType = "UNKNOWN_TYPE";
    /// <summary>
    /// İşlem ASK kataloğunda var ama TechPOS henüz istemeye açmadı (<see cref="AskOperations.Unsupported"/>). Lisansa
    /// bakılmadan döner; işlem başlamadı, çekim yok.
    /// </summary>
    public const string NotSupported = "NOT_SUPPORTED";

    // --- İstek reddi (işlem başlamadı, çekim yok) ---

    /// <summary>Alanlardan biri geçersiz (tutar, referans, taksit, Wait...). Ayrıntı DeviceMessage'dadır.</summary>
    public const string InvalidRequest = "INVALID_REQUEST";
    /// <summary>
    /// İşleme izin verilmiyor: işlem lisansınızda yok (ileti işlemin adını söyler; riskli işlemler lisansta açıkça
    /// listelenmeli) ya da (gün sonunda) TSM'de uzaktan gün sonu kapalı. İzinliler: <see cref="DeviceInfo.Operations"/>.
    /// </summary>
    public const string OperationNotAllowed = "OPERATION_NOT_ALLOWED";
    /// <summary>
    /// Bu referans daha önce farklı bir işlemde kullanılmış: işlem türü, tutar, para birimi, taksit ya da satış türü farklı.
    /// </summary>
    public const string DuplicateReference = "DUPLICATE_REFERENCE";
    /// <summary>ASK 0.1'deki adı. ASK 0.2.0 bu kodu göndermez.</summary>
    [Obsolete("ASK 0.2.0 bu kodu göndermez; AskErrorCodes.DuplicateReference kullanın.")]
    public const string ReferenceConflict = "REFERENCE_CONFLICT";
    /// <summary>Bu referansla bir işlem şu anda sürüyor. Bitmesini bekleyip sonucu sorun.</summary>
    public const string InProgress = "IN_PROGRESS";
    /// <summary>Bu referansla işlem yok.</summary>
    public const string NotFound = "NOT_FOUND";
    /// <summary>İptal/iade edilecek asıl işlem bulunamadı ya da türü uymuyor.</summary>
    public const string OriginalNotFound = "ORIGINAL_NOT_FOUND";
    /// <summary>İptal/iade edilecek asıl işlem onaylanmamış.</summary>
    public const string OriginalNotApproved = "ORIGINAL_NOT_APPROVED";
    /// <summary>Cihazda başka bir ödeme ya da komut sürüyor. Aynı anda tek komut yürür.</summary>
    public const string DeviceBusy = "DEVICE_BUSY";
    /// <summary>
    /// Cihaz işlem alamıyor: hizmet dışı ya da güvenlik kilidinde, ödeme uygulaması bağlı değil ya da kurulumu tamam değil.
    /// Ödemede ve terminal komutlarında gelir. Terminal komutunda ayrıca "komut sürerken ödeme uygulaması gitti, sonuç
    /// belirsiz" anlamına da gelebilir (DeviceMessage söyler): komut çalışmış olabilir.
    /// </summary>
    public const string DeviceUnavailable = "DEVICE_UNAVAILABLE";
    /// <summary>Ödeme uygulaması komuta (gün sonu, son fiş) süresinde yanıt vermedi. Komut çalışmış olabilir.</summary>
    public const string PosTimeout = "POS_TIMEOUT";

    // --- Sonucu belirsiz hatalar: ödeme cihazda sürmüş olabilir ---

    /// <summary>
    /// Cihaz isteği işlerken beklenmeyen bir hata aldı. Ödeme komutunda işlem başlamış olabilir: kütüphane bu durumda
    /// <see cref="PaymentInterruptedException"/> fırlatır; sonucu <c>RecoverPaymentAsync</c> ile alın.
    /// </summary>
    public const string InternalError = "INTERNAL_ERROR";
    /// <summary>
    /// REST: son yanıt süresinde gelmedi (HTTP 504). Ödeme cihazda sürüyor olabilir; kütüphane bu durumda
    /// <see cref="PaymentInterruptedException"/> fırlatır.
    /// </summary>
    public const string Timeout = "TIMEOUT";

    // --- REST kanalının HTTP katmanı ---

    /// <summary>REST: istek reddedildi (HTTP 403). Adres olarak cihazın IP'si ya da 127.0.0.1 kullanılmalı; tarayıcıdan istek kabul edilmez.</summary>
    public const string Forbidden = "FORBIDDEN";
    /// <summary>REST: eşzamanlı bağlantı sınırı dolu (HTTP 503). Biraz sonra yeniden deneyin.</summary>
    public const string Busy = "BUSY";
    /// <summary>REST: istek süresinde tamamlanmadı (HTTP 408). İstek işlenmedi.</summary>
    public const string RequestTimeout = "REQUEST_TIMEOUT";

    // --- Sonuçtaki hata kodları (PaymentResult.ErrorCode) ---

    /// <summary>Komut ödeme uygulamasına hiç gönderilmedi; çekim yok.</summary>
    public const string NotSent = "NOT_SENT";
    /// <summary>Komut ödeme uygulamasına ulaştırılamadı; çekim yok.</summary>
    public const string PosNotReached = "POS_NOT_REACHED";
    /// <summary>Sonuç belirsiz: çekim yapılmış olabilir. Elle mutabakat gerekir.</summary>
    public const string ResultUnknown = "RESULT_UNKNOWN";

    /// <summary>
    /// Lisansla ilgili ret mi (<see cref="LicenseInvalid"/>, <see cref="LicenseExpired"/>, <see cref="ChannelDisabled"/>).
    /// Bu kodlar yalnızca bağlanırken değil, açık oturumdaki her istekte gelebilir.
    /// </summary>
    public static bool IsLicenseProblem(string? code) => code is LicenseInvalid or LicenseExpired or ChannelDisabled;

    /// <summary>
    /// İstek cihazda işlenmiş olabilir mi (<see cref="InternalError"/>, <see cref="Timeout"/>). Ödemede bu kodlar
    /// "çekim yok" anlamına gelmez; kütüphane bunları <see cref="PaymentInterruptedException"/>'a çevirir.
    /// </summary>
    public static bool IsOutcomeUncertain(string? code) => code is InternalError or Timeout;

    /// <summary>Kodun son kullanıcıya gösterilebilecek Türkçe açıklaması. Tanınmayan kod (ör. banka kodu) aynen döner.</summary>
    public static string Describe(string? code) => code switch
    {
        LicenseInvalid => "Lisans geçerli değil",
        LicenseExpired => "Lisansın süresi dolmuş",
        ChannelDisabled => "Lisans bu bağlantı yolunu kapsamıyor",
        ProtocolUnsupported => "Cihaz bu protokol sürümünü desteklemiyor",
        NotAuthenticated => "Önce cihaza bağlanılmalı",
        InvalidMessage => "Mesaj cihaz tarafından okunamadı",
        UnknownType => "Cihaz bu komutu tanımıyor",
        NotSupported => "Ödeme uygulaması bu işlemi henüz desteklemiyor",
        InvalidRequest => "İstek geçersiz",
        OperationNotAllowed => "Bu işleme izin verilmiyor",
        DuplicateReference => "Bu referans başka bir işlemde kullanılmış",
        InProgress => "Bu referansla işlem sürüyor",
        NotFound => "Bu referansla işlem bulunamadı",
        OriginalNotFound => "Asıl işlem bulunamadı",
        OriginalNotApproved => "Asıl işlem onaylanmamış",
        DeviceBusy => "Cihazda başka bir işlem sürüyor",
        DeviceUnavailable => "Cihaz işlem alamıyor ya da komutun sonucu belirsiz",
        PosTimeout => "Ödeme uygulaması süresinde yanıt vermedi",
        InternalError => "Cihaz isteği işleyemedi; ödeme isteğiyse sonucu sorgulayın",
        Timeout => "Yanıt süresinde gelmedi; sonucu sorgulayın",
        Forbidden => "Cihaz isteği reddetti: adres olarak cihazın IP'sini ya da 127.0.0.1'i kullanın",
        Busy => "REST kanalı meşgul, biraz sonra yeniden deneyin",
        RequestTimeout => "İstek süresinde tamamlanmadı",
        NotSent => "İşlem ödeme uygulamasına gönderilmedi",
        PosNotReached => "Ödeme uygulamasına ulaşılamadı",
        ResultUnknown => "Sonuç belirsiz, mutabakat gerekli",
        null or "" => "Bilinmeyen hata",
        _ => code,
    };
}
