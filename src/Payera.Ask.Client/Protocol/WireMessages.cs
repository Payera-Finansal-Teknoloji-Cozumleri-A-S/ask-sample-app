// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Payera.Ask.Client.Protocol;

// ASK protokolünün (sürüm 2) mesajları. Her mesaj "Type" alanı taşıyan tek bir JSON nesnesidir; alan adları PascalCase'dir.
// İstekler bir MessageId taşır; cihaz yanıtı (ve ara olayları) aynı MessageId ile döner. Ayrıntılı tablo: docs/PROTOKOL.md

/// <summary>Mesaj türleri.</summary>
internal static class MessageTypes
{
    public const string Hello = "HELLO";
    public const string HelloOk = "HELLO_OK";
    public const string Sale = "SALE";
    public const string Void = "VOID";
    public const string Refund = "REFUND";
    public const string PreAuthCancel = "PRE_AUTH_CANCEL";
    public const string Result = "RESULT";
    public const string Status = "STATUS";
    public const string Event = "EVENT";
    public const string Ping = "PING";
    public const string Pong = "PONG";
    public const string Error = "ERROR";

    // TechPOS'un harici uygulamaya açık ödeme dışı metotları
    public const string EndOfDay = "END_OF_DAY";
    public const string EndOfDayResult = "END_OF_DAY_RESULT";
    public const string PrintLastReceipt = "PRINT_LAST_RECEIPT";
    public const string CheckTransaction = "CHECK_TRANSACTION";
    public const string AcquirerList = "ACQUIRER_LIST";
    public const string CommandResult = "COMMAND_RESULT";

    // Ayrı izin isteyen işlemler: lisans açıkça listelediğinde çalışır.
    public const string PowerCutRecovery = "POWER_CUT_RECOVERY";
    public const string OpenPosMenu = "OPEN_POS_MENU";
    public const string PropertiesInfo = "PROPERTIES_INFO";
}

/// <summary>Cihaza giden bütün mesajların tabanı. <c>Type</c> ve <c>MessageId</c> JSON'da en başta yazılır.</summary>
internal abstract record OutgoingMessage([property: JsonPropertyOrder(-2)] string Type)
{
    [JsonPropertyOrder(-1)]
    public string? MessageId { get; init; }
}

/// <summary>Bağlantının ilk mesajı: kimlik doğrulama. Yanıt <c>HELLO_OK</c> ya da <c>ERROR</c>.</summary>
internal sealed record HelloMessage(int ProtocolVersion, string ClientId, string LicenseKey)
    : OutgoingMessage(MessageTypes.Hello);

/// <summary>
/// <c>SALE</c>, <c>VOID</c>, <c>REFUND</c> ya da <c>PRE_AUTH_CANCEL</c>.
/// Yanıt: sıfır ya da daha çok <c>EVENT</c>, sonra <c>RESULT</c> ya da <c>ERROR</c>.
/// </summary>
internal sealed record PaymentMessage(string Type, string Reference) : OutgoingMessage(Type)
{
    public long? Amount { get; init; }
    public string? CurrencyCode { get; init; }
    public int? Installment { get; init; }
    /// <summary>TechPOS'un SaleType adı: SALE, INSTALLMENT, VAR_INSTALLMENT, POINTS_SALE, OPEN_PRE_AUTH, CLOSE_PRE_AUTH.</summary>
    public string? SaleType { get; init; }
    public string? OriginalReference { get; init; }
    public string? ReferenceNumber { get; init; }
    public string? AcquirerId { get; init; }
    public string? ZNo { get; init; }
    public string? RNo { get; init; }
    public string? InvoiceNo { get; init; }
    /// <summary>Kart bekleme süresi, saniye.</summary>
    public long? Timeout { get; init; }
    public string? Description { get; init; }
    public JsonObject? Metadata { get; init; }
}

/// <summary>
/// Referansla sonuç sorgusu. <c>Wait</c> (0 ile 30 sn) verilirse işlem sürüyorken o kadar beklenir; süre dolarsa
/// <c>Status: PENDING</c> döner. Yanıt <c>RESULT</c> ya da <c>ERROR</c> (<c>NOT_FOUND</c>, <c>IN_PROGRESS</c>).
/// </summary>
internal sealed record ResultQueryMessage(string Reference) : OutgoingMessage(MessageTypes.Result)
{
    public double? Wait { get; init; }
}

/// <summary>Gün sonu. Yanıt <c>END_OF_DAY_RESULT</c>.</summary>
internal sealed record EndOfDayMessage(int ReportOption, string? ZNo) : OutgoingMessage(MessageTypes.EndOfDay)
{
    public string? Reference { get; init; }
}

/// <summary>Son fişi yazdırma. Yanıt <c>COMMAND_RESULT</c>.</summary>
internal sealed record PrintReceiptMessage(int CopyType) : OutgoingMessage(MessageTypes.PrintLastReceipt);

/// <summary>TechPOS'ta işlem sorgusu: referansla ya da işlem no / RRN ile. Yanıt <c>RESULT</c>.</summary>
internal sealed record CheckTransactionMessage(string? Reference, string? ProcessOrReferenceNumber)
    : OutgoingMessage(MessageTypes.CheckTransaction);

/// <summary>Alanı olmayan mesajlar: <c>STATUS</c>, <c>PING</c>, <c>ACQUIRER_LIST</c>.</summary>
internal sealed record SimpleMessage(string Type) : OutgoingMessage(Type);

/// <summary>
/// Cihazdan gelen bütün mesajlar bu tek zarfla okunur; hangi alanların dolu olduğunu <see cref="Type"/> belirler.
/// Bilinmeyen alanlar yok sayılır: cihaz yeni alan eklediğinde uygulamanız bozulmaz.
/// </summary>
internal sealed record IncomingMessage
{
    public string? Type { get; init; }
    public string? MessageId { get; init; }

    // ERROR (Code, Message); COMMAND_RESULT, END_OF_DAY_RESULT ve ACQUIRER_LIST de Message taşır.
    public string? Code { get; init; }
    public string? Message { get; init; }

    // EVENT
    public string? Stage { get; init; }
    public int? StatusCode { get; init; }

    // HELLO_OK
    public string? DeviceSerial { get; init; }
    public int? ProtocolVersion { get; init; }
    public List<string>? Operations { get; init; }

    // RESULT: sabit 17 alan (Pos aşağıda). Status: işlemin sonucu; EVENT'te TechPOS aşaması; END_OF_DAY_RESULT'ta STATUS_SUCCESS/ERROR.
    public string? Reference { get; init; }
    public string? TransactionId { get; init; }
    public string? Operation { get; init; }
    public string? SaleType { get; init; }
    public string? Status { get; init; }
    public long? Amount { get; init; }
    public string? CurrencyCode { get; init; }
    public int? Installment { get; init; }
    public string? AuthCode { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
    public bool? Printed { get; init; }
    public List<string>? SlipText { get; init; }

    /// <summary>TechPOS'un yanıtı: RESULT, CHECK_TRANSACTION ve son fiş / kurtarma COMMAND_RESULT'ı.</summary>
    public PosWire? Pos { get; init; }

    // COMMAND_RESULT
    public string? Command { get; init; }
    public string? ResultCode { get; init; }
    public int? ResultCodeValue { get; init; }

    // END_OF_DAY_RESULT
    public bool? Approved { get; init; }
    public string? ResponseCode { get; init; }
    public string? BatchNo { get; init; }
    public string? ZNo { get; init; }
    public string? TransDateTime { get; init; }
    public List<CurrencyTotalWire>? Totals { get; init; }
    public string? SlipData { get; init; }

    // ACQUIRER_LIST
    public List<AcquirerWire>? Acquirers { get; init; }

    // STATUS
    public bool? Available { get; init; }
    public bool? Busy { get; init; }
    public bool? PosConnected { get; init; }
    /// <summary>STATUS'ta sayı (cihaz kipi), PROPERTIES_INFO'da metin (TechPOS kipi): ikisi de okunur.</summary>
    public JsonElement? Mode { get; init; }

    // PROPERTIES_INFO (BatchNo yukarıda, AppVersion aşağıda); PaymentSerialNo STATUS'ta da gelir
    public string? PaymentSerialNo { get; init; }
    public string? MerchantNo { get; init; }
    public string? TerminalNo { get; init; }
    public int? ContractVersion { get; init; }
    public bool? PaymentSerialNoAvailable { get; init; }
    public bool? KeysLoaded { get; init; }
    public bool? ParamsLoaded { get; init; }
    public bool? SetupComplete { get; init; }
    public string? LastEndOfDayDate { get; init; }
    public string? LastParamDownloadDate { get; init; }
    public string? OutOfServiceReason { get; init; }
    public LicenseWire? License { get; init; }
    public string? AppVersion { get; init; }
}

internal sealed record CurrencyTotalWire
{
    public string? CurrencyCode { get; init; }
    public long? PositiveAmount { get; init; }
    public int? PositiveCount { get; init; }
    public long? NegativeAmount { get; init; }
    public int? NegativeCount { get; init; }
}

internal sealed record AcquirerWire
{
    public string? AcquirerId { get; init; }
    public string? Name { get; init; }
    public bool? IsDefault { get; init; }
    public List<string>? TerminalNo { get; init; }
    public string? MerchantNo { get; init; }
    public bool? IsActive { get; init; }
}

internal sealed record LicenseWire
{
    /// <summary><c>yyyy-MM-dd</c>; süresiz lisansta null.</summary>
    public string? ValidTo { get; init; }
    public int? DaysLeft { get; init; }
    public bool? InGrace { get; init; }
}

/// <summary>TechPOS'un PosResponse alanları.</summary>
internal sealed record PosWire
{
    public bool? Approved { get; init; }
    public string? Status { get; init; }
    public string? ResponseCode { get; init; }
    public string? ErrorCode { get; init; }
    public string? Message { get; init; }
    public long? Amount { get; init; }
    public int? Installment { get; init; }
    public string? AuthCode { get; init; }
    public string? Rrn { get; init; }
    public string? Stan { get; init; }
    public string? ProcessNumber { get; init; }
    public string? BatchNo { get; init; }
    public string? BankReferenceNo { get; init; }
    public string? RefundBankReferenceNo { get; init; }
    public string? TransDateTime { get; init; }
    public string? MaskedPan { get; init; }
    public string? CardType { get; init; }
    public string? OnusType { get; init; }
    public string? IssuerId { get; init; }
    public string? AcquirerId { get; init; }
    public string? MerchantNo { get; init; }
    public string? TerminalNo { get; init; }
    public string? PaymentSerialNo { get; init; }
    public string? OperationCode { get; init; }
    public string? TransactionType { get; init; }
    public long? LoyaltyPointAmount { get; init; }
    public string? ZNo { get; init; }
    public string? RNo { get; init; }
    public string? InvoiceNo { get; init; }
    public string? TransactionUniqueId { get; init; }
    public string? SlipType { get; init; }
    public string? CustomerSlip { get; init; }
    public string? MerchantSlip { get; init; }
    public bool? Printed { get; init; }
}
