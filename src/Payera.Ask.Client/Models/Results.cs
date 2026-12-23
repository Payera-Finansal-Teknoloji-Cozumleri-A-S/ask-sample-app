// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

#if NETSTANDARD2_0
// .NET Framework'te DateOnly yoktur; tarih orada DateTime (saat 00:00) olarak verilir.
using DateOnly = System.DateTime;
#endif

namespace Payera.Ask.Client;

/// <summary>Ödeme işleminin türü.</summary>
public enum PaymentOperation
{
    /// <summary>Satış (peşin, taksitli, puanlı).</summary>
    Sale,
    /// <summary>İptal.</summary>
    Void,
    /// <summary>İade.</summary>
    Refund,
    /// <summary>Ön provizyon açma.</summary>
    PreAuth,
    /// <summary>Ön provizyon kapama.</summary>
    PreAuthClose,
    /// <summary>Batch dışı ön provizyon iptali.</summary>
    PreAuthCancel,
}

/// <summary>Ödemenin sonucu. Yalnızca <see cref="Approved"/> paranın çekildiği (ya da bloke edildiği) anlamına gelir.</summary>
public enum PaymentStatus
{
    /// <summary>Banka onayladı.</summary>
    Approved,
    /// <summary>Banka reddetti. <see cref="PaymentResult.ErrorCode"/> bankanın kodudur.</summary>
    Declined,
    /// <summary>Kart süresinde okutulmadı.</summary>
    Timeout,
    /// <summary>Müşteri ya da kasiyer cihaz ekranından vazgeçti.</summary>
    Cancelled,
    /// <summary>İşlem tamamlanamadı; çekim yok.</summary>
    Failed,
    /// <summary>
    /// Sonuç belirsiz: cihaz bankadan yanıt alamadan koptu. Çekim yapılmış olabilir;
    /// müşteriyi tekrar çekmeden önce mutabakat yapın.
    /// </summary>
    Unknown,
    /// <summary>
    /// İşlem cihazda sürüyor; henüz sonuç değildir. Yalnızca beklemeli sonuç sorgusunda
    /// (<see cref="AskClient.GetResultAsync(string, TimeSpan, CancellationToken)"/>) süre dolunca gelir.
    /// Bir süre sonra yeniden sorun.
    /// </summary>
    Pending,
}

/// <summary>
/// Ödeme sürerken TechPOS'un bildirdiği aşama (EcrStatus). Kasiyer ekranında göstermek için.
/// Yeni TechPOS sürümleri aşama ekleyebilir; tanınmayan aşama bildirilmez.
/// </summary>
public enum PaymentStage
{
    /// <summary>Kart bekleniyor (PRESENT_CARD).</summary>
    CardWaiting,
    /// <summary>Kart okundu, işlem hazırlanıyor (PROCESSING).</summary>
    Processing,
    /// <summary>İşlem başladı (STARTED).</summary>
    Started,
    /// <summary>Bankaya bağlanılıyor (ONLINE).</summary>
    Online,
    /// <summary>Fiş basılıyor (PRINTING).</summary>
    Printing,
    /// <summary>Kart sahibi karttaki uygulamayı seçiyor (SELECT_APPLICATION).</summary>
    SelectApplication,
    /// <summary>Banka seçim ekranı açık (SELECT_ACQUIRER).</summary>
    SelectAcquirer,
    /// <summary>Puan seçim ekranı açık (SELECT_POINTS).</summary>
    SelectPoints,
    /// <summary>Bölüm seçim ekranı açık (SELECT_DEPARTMENT).</summary>
    SelectDepartment,
    /// <summary>Kart sahibi işlemi onaylıyor (ONLINE_CONFIRMATION).</summary>
    OnlineConfirmation,
    /// <summary>Çiftçi Kart kredi bilgileri giriliyor (CIFTCI_CREDIT).</summary>
    FarmerCardCredit,
    /// <summary>Çip okunamadı, başka okuyucuya yönlendiriliyor (CHIP_READ_FAILED).</summary>
    ChipReadFailed,
    /// <summary>Temassız limit aşıldı, çipe yönlendiriliyor (CONTACTLESS_LIMIT_EXCEEDED).</summary>
    ContactlessLimitExceeded,
    /// <summary>Çipli kart; çip okuyucu kullanılmalı (USE_CHIP_INTERFACE).</summary>
    UseChipInterface,
    /// <summary>Şifre giriliyor (PIN_ENTRY).</summary>
    PinEntry,
    /// <summary>Şifre girildi (PIN_ENTERED).</summary>
    PinEntered,
    /// <summary>Kart okunurken çekildi, yeniden okutulması isteniyor (CARD_REMOVED).</summary>
    CardRemoved,
    /// <summary>Banka seçildi (ACQUIRER_SELECTED).</summary>
    AcquirerSelected,
    /// <summary>Terminal seçim ekranı açık (SELECT_TERMINAL).</summary>
    SelectTerminal,
    /// <summary>Terminal seçildi (TERMINAL_SELECTED).</summary>
    TerminalSelected,
    /// <summary>Kart okunuyor (CARD_READING_IN_PROGRESS).</summary>
    CardReading,
    /// <summary>Kart okundu (CARD_READ_SUCCESS).</summary>
    CardRead,
    /// <summary>Karekod ekranı açık (QR_SCREEN_OPEN).</summary>
    QrScreenOpen,
    /// <summary>Karekod ekranda (QR_CREATED_SUCCESS).</summary>
    QrCreated,
    /// <summary>Kart numarası elle giriliyor (MANUAL_ENTRY_SCREEN).</summary>
    ManualEntry,
    /// <summary>Şifre adımı şifresiz geçildi (BYPASS_PIN).</summary>
    PinBypassed,
}

/// <summary>
/// Ödeme sürerken cihazın gönderdiği bir ara bildirim (EVENT), olduğu gibi. <see cref="AskClient.PaymentUpdated"/> ile gelir.
/// </summary>
/// <param name="Stage">Tanınan aşama; bu kütüphane sürümünün bilmediği yeni bir aşamada null.</param>
/// <param name="Status">TechPOS'un aşama adı (EcrStatus), ör. <c>ACQUIRER_SELECTED</c>.</param>
/// <param name="StatusCode">TechPOS'un aşama kodu.</param>
/// <param name="Message">Cihazın açıklaması, ör. seçilen banka ya da terminal. Tanınmayan aşamada bunu gösterin.</param>
public sealed record PaymentUpdate(PaymentStage? Stage, string? Status, int? StatusCode, string? Message);

/// <summary>Bağlantının durumu.</summary>
public enum AskConnectionState
{
    /// <summary>Bağlı değil.</summary>
    Disconnected,
    /// <summary>Bağlanıyor ve kimlik doğruluyor.</summary>
    Connecting,
    /// <summary>Bağlı ve kimliği doğrulandı; istek gönderilebilir.</summary>
    Connected,
}

/// <summary>
/// Bir ödeme işleminin sonucu: ödeme komutlarının yanıtı, sonuç sorgusu ve TechPOS'ta işlem sorgusu
/// (<see cref="AskClient.CheckTransactionAsync(string, CancellationToken)"/>) aynı biçimdedir.
/// </summary>
/// <remarks>
/// Üst düzey alanlar işlemin özetidir. TechPOS'un yanıtının tamamı (RRN, işlem ve batch no, maskeli kart no, banka,
/// işyeri ve terminal no, fiş verisi) <see cref="Pos"/>'tadır. Fişi siz basıyorsanız (TSM'de <c>PrintOwner</c> 2) müşteri
/// fişinin düz metni ayrıca <see cref="SlipText"/> ile gelir.
/// </remarks>
/// <param name="Reference">
/// İsteği gönderirken verdiğiniz referans. Yalnızca TechPOS'ta numarayla sorgulanan ve ASK'dan geçmemiş işlemde boş.
/// </param>
/// <param name="TransactionId">
/// Cihazın işleme verdiği tekil kimlik. Destek taleplerinde bunu iletin. ASK'dan geçmemiş işlemde boş.
/// </param>
/// <param name="Operation">İşlem türü. ASK'dan geçmemiş işlemde boş.</param>
/// <param name="Status">Sonuç.</param>
/// <param name="Amount">
/// İstekteki tutar. İptal isteğinde tutar gönderilmediyse 0'dır; iptal edilen tutarı asıl işlemin sonucundan okuyun.
/// TechPOS sorgusunda TechPOS'un onayladığı tutardır.
/// </param>
/// <param name="AuthCode">Bankanın onay kodu. Yalnızca onaylı işlemde dolu.</param>
/// <param name="CompletedAt">İşlemin bittiği an. Süren ve ASK'dan geçmemiş işlemde boş.</param>
/// <param name="ErrorCode">
/// Onaylanmayan işlemde neden: ASK'nın kodu (<see cref="AskErrorCodes.ResultUnknown"/>,
/// <see cref="AskErrorCodes.PosNotReached"/>, <see cref="AskErrorCodes.NotSent"/>), TechPOS'un hata kodu ya da bankanın
/// yanıt kodu. Onaylı işlemde boş.
/// </param>
public sealed record PaymentResult(
    string? Reference,
    string? TransactionId,
    PaymentOperation? Operation,
    PaymentStatus Status,
    Money Amount,
    string? AuthCode,
    DateTimeOffset? CompletedAt,
    string? ErrorCode)
{
    /// <summary>Para çekildi/iade edildi/bloke edildi mi.</summary>
    public bool IsApproved => Status == PaymentStatus.Approved;

    /// <summary>İşlem hâlâ sürüyor (<see cref="PaymentStatus.Pending"/>): bu bir sonuç değildir, yeniden sorun.</summary>
    public bool IsPending => Status == PaymentStatus.Pending;

    /// <summary>Satış ailesinde TechPOS'a giden satış türü; iptal ve iadede boş.</summary>
    public SaleType? SaleType { get; init; }

    /// <summary>Taksit sayısı (0 ya da 1: peşin).</summary>
    public int Installment { get; init; }

    /// <summary>
    /// Onaylanmayan işlemde okunabilir neden (TechPOS'un iletisi, yoksa ASK'nın açıklaması; en çok 200 karakter).
    /// Onaylı işlemde boş.
    /// </summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Fişi cihaz bastı mı.</summary>
    public bool Printed { get; init; }

    /// <summary>
    /// Müşteri fişinin satırları, düz metin. Yalnızca TSM'de <c>PrintOwner</c> 2 ise (fişi harici uygulama basar)
    /// ve TechPOS fiş verisi döndürdüyse dolu; diğer durumlarda boş. Her satırı olduğu gibi, düz metin olarak basın.
    /// İşyeri nüshası <see cref="PosResponse.MerchantSlip"/>'tedir.
    /// </summary>
    public IReadOnlyList<string>? SlipText { get; init; }

    /// <summary>Fişi sizin basmanız gerekiyor mu: cihaz basmadı ve fiş metni geldi.</summary>
    public bool HasSlipText => SlipText is { Count: > 0 };

    /// <summary>
    /// TechPOS'un işlemden sonra döndüğü yanıt: RRN, işlem ve batch no, maskeli kart no, banka, işyeri ve terminal no,
    /// fiş verisi. Komut TechPOS'a ulaşmadıysa ya da sonuç henüz yoksa (<see cref="IsPending"/>) boş.
    /// </summary>
    public PosResponse? Pos { get; init; }
}

/// <summary>
/// TechPOS'un işlem yanıtı (<c>PosResponse</c>), cihazın gönderdiği haliyle. Kart numarası yalnızca maskeli gelir.
/// </summary>
public sealed record PosResponse
{
    /// <summary>Banka onayladı mı.</summary>
    public bool Approved { get; init; }
    /// <summary>TechPOS'un işlem durumu: <c>STATUS_SUCCESS</c> (işlem tamamlandı, onaydan bağımsız) ya da <c>STATUS_ERROR</c>.</summary>
    public string? Status { get; init; }
    /// <summary>Bankanın yanıt kodu (ISO F39). "00" onay.</summary>
    public string? ResponseCode { get; init; }
    /// <summary>Onaylanmayan işlemde TechPOS'un alt hata kodu.</summary>
    public string? ErrorCode { get; init; }
    /// <summary>TechPOS'un iletisi.</summary>
    public string? Message { get; init; }
    /// <summary>Onaylanan tutar, kuruş. Puan kullanımı nedeniyle istenenden farklı olabilir; iptalde iptal edilen tutar.</summary>
    public long Amount { get; init; }
    /// <summary>Uygulanan taksit sayısı.</summary>
    public int Installment { get; init; }
    /// <summary>Onay kodu (ISO F38).</summary>
    public string? AuthCode { get; init; }
    /// <summary>RRN (ISO F37, 12 hane).</summary>
    public string? Rrn { get; init; }
    /// <summary>STAN (ISO F11, 6 hane).</summary>
    public string? Stan { get; init; }
    /// <summary>Batch içindeki işlem numarası (6 hane).</summary>
    public string? ProcessNumber { get; init; }
    /// <summary>Batch numarası.</summary>
    public string? BatchNo { get; init; }
    /// <summary>Banka referans numarası (~16 hane).</summary>
    public string? BankReferenceNo { get; init; }
    /// <summary>İptal ve iadede asıl işlemin banka referansı.</summary>
    public string? RefundBankReferenceNo { get; init; }
    /// <summary>İşlem zamanı (Türkiye yerel saati).</summary>
    public DateTime? TransDateTime { get; init; }
    /// <summary>Maskeli kart numarası (000000******1234).</summary>
    public string? MaskedPan { get; init; }
    /// <summary>C kredi, D banka kartı.</summary>
    public string? CardType { get; init; }
    /// <summary>O: kart, işlemi yapan bankanın kendi kartı (on-us).</summary>
    public string? OnusType { get; init; }
    /// <summary>Kartı veren banka.</summary>
    public string? IssuerId { get; init; }
    /// <summary>İşlemi yapan banka.</summary>
    public string? AcquirerId { get; init; }
    /// <summary>İşyeri numarası (ISO F42).</summary>
    public string? MerchantNo { get; init; }
    /// <summary>Terminal numarası (ISO F41).</summary>
    public string? TerminalNo { get; init; }
    /// <summary>GİB ödeme kaydedici seri numarası.</summary>
    public string? PaymentSerialNo { get; init; }
    /// <summary>BKM işlem kodu: okuma tipi, online/offline, şifre (ör. C11: çip, online, şifresiz).</summary>
    public string? OperationCode { get; init; }
    /// <summary>TechPOS'un çalıştırdığı işlem türü (sale, cancel, preAuthorization, refundWithRRN...).</summary>
    public string? TransactionType { get; init; }
    /// <summary>Kullanılan puan, kuruş.</summary>
    public long LoyaltyPointAmount { get; init; }
    /// <summary>İstekte gönderdiğiniz adisyon, TechPOS'un geri döndürdüğü haliyle.</summary>
    public GuestCheck? GuestCheck { get; init; }
    /// <summary>İşlemin TechPOS'taki yineleme anahtarı; ASK'dan geçen işlemde <see cref="PaymentResult.TransactionId"/> ile aynı.</summary>
    public string? TransactionUniqueId { get; init; }
    /// <summary>Üretilen fiş nüshaları: NO_SLIP, MERCHANT, CUSTOMER, BOTH.</summary>
    public string? SlipType { get; init; }
    /// <summary>Müşteri nüshası: cihaz serbest fiş servisinin istek gövdesi (JSON).</summary>
    public string? CustomerSlip { get; init; }
    /// <summary>İşyeri nüshası: cihaz serbest fiş servisinin istek gövdesi (JSON).</summary>
    public string? MerchantSlip { get; init; }
    /// <summary>Fişi cihaz bastı mı.</summary>
    public bool Printed { get; init; }
}

/// <summary>Bağlanınca cihazın kendini tanıttığı bilgi.</summary>
/// <param name="DeviceSerial">Cihazın seri numarası. Cihaz henüz bilmiyorsa boş.</param>
/// <param name="ProtocolVersion">Cihazın konuştuğu protokol sürümü (2).</param>
/// <param name="Operations">Lisansınızla yapabileceğiniz işlemler (<see cref="AskOperations"/>). Örnek: <c>SALE</c>, <c>PRE_AUTH</c>, <c>END_OF_DAY</c>.</param>
public sealed record DeviceInfo(string? DeviceSerial, int ProtocolVersion, IReadOnlyList<string> Operations)
{
    /// <summary>Lisans bu işleme izin veriyor mu. Örnek: <c>Supports(AskOperations.Refund)</c>.</summary>
    public bool Supports(string operation) => Operations.Contains(operation, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Cihazın kipi (<c>STATUS.Mode</c>).</summary>
public enum DeviceMode
{
    /// <summary>Cihaz kipi bildirmedi (eski ASK).</summary>
    Unknown = 0,
    /// <summary>Hizmette.</summary>
    InService = 1,
    /// <summary>Hizmet dışı; nedeni <see cref="DeviceStatus.OutOfServiceReason"/>.</summary>
    OutOfService = 2,
    /// <summary>Meşgul: ödeme ya da komut yürüyor, ya da cihaz güncelleme kuruyor.</summary>
    Busy = 3,
    /// <summary>Güvenlik kilidi.</summary>
    SecurityLock = 4,
}

/// <summary>Bağlantıdaki lisansın süresi (<c>STATUS.License</c>).</summary>
/// <param name="ValidTo">Lisansın bitiş günü; süresiz lisansta boş. Tolerans günlerini katmaz.</param>
/// <param name="DaysLeft">Bitiş gününe kalan tam gün; süresiz lisansta boş, tolerans süresinde 0.</param>
/// <param name="InGrace">Bitiş günü geçti ama tolerans süresi sürüyor: istekler hâlâ kabul ediliyor.</param>
public sealed record LicenseTerm(DateOnly? ValidTo, int? DaysLeft, bool InGrace)
{
    /// <summary>Lisans süresiz mi.</summary>
    public bool IsUnlimited => ValidTo is null;
}

/// <summary>Cihazın anlık durumu.</summary>
/// <param name="Available">Cihaz hizmette ve ödeme uygulaması hazır. ASK'nın kendi yürüttüğü iş bunu değiştirmez.</param>
/// <param name="Busy">Şu anda bir ödeme ya da terminal komutu sürüyor mu.</param>
/// <param name="PosConnected">Cihazdaki ödeme uygulamasına bağlı mı.</param>
public sealed record DeviceStatus(bool Available, bool Busy, bool PosConnected)
{
    /// <summary>Yeni ödeme kabul edilir mi: <c>Available &amp;&amp; !Busy</c>.</summary>
    public bool CanSell => Available && !Busy;

    /// <summary>Cihazın kipi.</summary>
    public DeviceMode Mode { get; init; }

    /// <summary>
    /// Hizmet dışı ya da kilitliyken neden: <c>POS_DOWN</c> (ödeme uygulaması hazır değil) ya da launcher'ın bildirdiği
    /// <c>STATUS</c>, <c>MERCHANT</c>, <c>COMMAND</c>, <c>NTP</c>, <c>SAFE_MODE</c>, <c>NOT_ENROLLED</c>, <c>UPDATING</c>, <c>SERVICE_MODE</c>,
    /// <c>NO_OWNER</c>, <c>KEY_REJECTED</c>, <c>APP_MISSING</c>, <c>ASK_DOWN</c>, <c>TAMPERED</c>. Hizmette ve meşgulken boş.
    /// </summary>
    public string? OutOfServiceReason { get; init; }

    /// <summary>Bağlantıdaki lisansın süresi. Eski ASK bildirmezse boş.</summary>
    public LicenseTerm? License { get; init; }

    /// <summary>Cihazdaki ASK'nın sürümü. Örnek: <c>1.0.9</c>.</summary>
    public string? AppVersion { get; init; }

    /// <summary>
    /// Cihazın ödeme seri numarası (TSM'deki değer). TSM'de tanımlı değilse boş. Cihazın kendi seri numarası
    /// <see cref="DeviceInfo.DeviceSerial"/>'dır.
    /// </summary>
    public string? PaymentSerialNo { get; init; }
}

/// <summary>Protokol günlüğündeki tek mesaj. Hata ayıklama ve destek kayıtları için.</summary>
/// <param name="Direction">Mesajın yönü.</param>
/// <param name="Json">Mesajın JSON metni. Lisans anahtarı maskelenmiştir.</param>
/// <param name="Timestamp">Gönderildiği ya da alındığı an.</param>
public sealed record WireMessage(WireDirection Direction, string Json, DateTimeOffset Timestamp);

/// <summary>Mesajın yönü.</summary>
public enum WireDirection
{
    /// <summary>Uygulamadan cihaza.</summary>
    Sent,
    /// <summary>Cihazdan uygulamaya.</summary>
    Received,
}
