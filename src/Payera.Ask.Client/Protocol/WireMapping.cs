// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

#if NETSTANDARD2_0
// .NET Framework'te DateOnly yoktur; tarih orada DateTime (saat 00:00) olarak verilir.
using DateOnly = System.DateTime;
#endif

namespace Payera.Ask.Client.Protocol;

/// <summary>Teldeki mesajlarla genel (public) modeller arasındaki çeviri. Protokol ayrıntısı bu sınırın dışına çıkmaz.</summary>
internal static class WireMapping
{
    // Metadata boyutu cihazdaki gibi ölçülür: sıkışık JSON, Türkçe karakterler kaçışlanmadan UTF-8.
    private static readonly JsonSerializerOptions CompactJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // --- İstekler ---

    public static PaymentMessage ToMessage(this SaleRequest request) => Common(new PaymentMessage(MessageTypes.Sale, request.Reference)
    {
        Amount = request.Amount.MinorUnits,
        CurrencyCode = request.Amount.CurrencyCode,
        Installment = request.Installment,
        SaleType = request.SaleType is { } type ? SaleTypeName(type) : null,
        OriginalReference = request.OriginalReference,
        ReferenceNumber = Checked(request.ReferenceNumber),
    }, request);

    public static PaymentMessage ToMessage(this VoidRequest request) => Common(new PaymentMessage(MessageTypes.Void, request.Reference)
    {
        OriginalReference = request.OriginalReference,
        ReferenceNumber = Checked(request.ReferenceNumber),
    }, request);

    public static PaymentMessage ToMessage(this RefundRequest request) => Common(new PaymentMessage(MessageTypes.Refund, request.Reference)
    {
        Amount = request.Amount.MinorUnits,
        CurrencyCode = request.Amount.CurrencyCode,
        OriginalReference = request.OriginalReference,
        ReferenceNumber = Checked(request.ReferenceNumber),
    }, request);

    public static PaymentMessage ToMessage(this PreAuthCancelRequest request) => Common(new PaymentMessage(MessageTypes.PreAuthCancel, request.Reference)
    {
        Amount = request.Amount.MinorUnits,
        CurrencyCode = request.Amount.CurrencyCode,
        OriginalReference = request.OriginalReference,
        ReferenceNumber = Checked(request.ReferenceNumber),
    }, request);

    /// <summary>Ortak alanlar. Cihazın sınırlarını aşan istek tele hiç çıkmaz.</summary>
    private static PaymentMessage Common(PaymentMessage message, PaymentRequestBase request)
    {
        if (request.Reference.Length > PaymentRequestBase.MaxReferenceLength)
        {
            throw new ArgumentException(
                $"Reference en fazla {PaymentRequestBase.MaxReferenceLength} karakter olabilir.", nameof(request));
        }
        if (request.Description is { Length: > PaymentRequestBase.MaxDescriptionLength })
        {
            throw new ArgumentException(
                $"Description en fazla {PaymentRequestBase.MaxDescriptionLength} karakter olabilir ({request.Description.Length} karakter verildi).",
                nameof(request));
        }
        // Derinlik önce: aşırı derin nesne JSON'a çevrilirken de hata verir. Cihaz derin mesajı MessageId'siz reddeder;
        // yanıt isteğe eşlenemez ve ödeme süresi dolana kadar beklenirdi.
        if (request.Metadata is { } deep && MetadataDepth(deep) is var depth && depth > PaymentRequestBase.MaxMetadataDepth)
        {
            throw new ArgumentException(
                $"Metadata en çok {PaymentRequestBase.MaxMetadataDepth} düzey iç içe olabilir ({depth} düzey verildi).", nameof(request));
        }
        if (request.Metadata is { } metadata && MetadataBytes(metadata) is var size && size > PaymentRequestBase.MaxMetadataBytes)
        {
            throw new ArgumentException(
                $"Metadata en fazla {PaymentRequestBase.MaxMetadataBytes} bayt olabilir ({size} bayt verildi).", nameof(request));
        }
        return message with
        {
            AcquirerId = request.AcquirerId,
            ZNo = request.GuestCheck?.ZNo,
            RNo = request.GuestCheck?.RNo,
            InvoiceNo = request.GuestCheck?.InvoiceNo,
            Timeout = TimeoutSeconds(request.Timeout),
            Description = request.Description,
            Metadata = request.Metadata,
        };
    }

    /// <summary>İç içe nesne ve dizi düzeyi (Metadata'nın kendisi 1). Yığın taşmasın diye özyinelemesiz sayılır.</summary>
    public static int MetadataDepth(System.Text.Json.Nodes.JsonNode metadata)
    {
        var deepest = 0;
        var pending = new Stack<(System.Text.Json.Nodes.JsonNode Node, int Depth)>();
        pending.Push((metadata, 1));
        while (pending.Count > 0)
        {
            var (node, depth) = pending.Pop();
            deepest = Math.Max(deepest, depth);
            IEnumerable<System.Text.Json.Nodes.JsonNode?> children = node switch
            {
                System.Text.Json.Nodes.JsonObject obj => obj.Select(p => p.Value),
                System.Text.Json.Nodes.JsonArray array => array,
                _ => [],
            };
            foreach (var child in children)
            {
                if (child is System.Text.Json.Nodes.JsonObject or System.Text.Json.Nodes.JsonArray)
                {
                    pending.Push((child, depth + 1));
                }
            }
        }
        return deepest;
    }

    /// <summary>Metadata nesnesinin cihazda ölçülen boyutu: sıkışık JSON metninin UTF-8 bayt sayısı.</summary>
    public static int MetadataBytes(System.Text.Json.Nodes.JsonObject metadata) =>
        Encoding.UTF8.GetByteCount(metadata.ToJsonString(CompactJson));

    /// <summary>Kart bekleme süresi tam saniyeye yukarı yuvarlanır; sıfır ya da eksi süre cihaza gitmez.</summary>
    private static long? TimeoutSeconds(TimeSpan? timeout) => timeout switch
    {
        null => null,
        { Ticks: <= 0 } => throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "Timeout sıfırdan büyük olmalı."),
        { } value => (long)Math.Ceiling(value.TotalSeconds),
    };

    private static string? Checked(string? referenceNumber) =>
        referenceNumber is { Length: > PaymentRequestBase.MaxReferenceNumberLength }
            ? throw new ArgumentException(
                $"ReferenceNumber en fazla {PaymentRequestBase.MaxReferenceNumberLength} karakter olabilir.", nameof(referenceNumber))
            : referenceNumber;

    private static string SaleTypeName(SaleType type) => type switch
    {
        SaleType.Installment => "INSTALLMENT",
        SaleType.VariableInstallment => "VAR_INSTALLMENT",
        SaleType.PointsSale => "POINTS_SALE",
        SaleType.OpenPreAuth => "OPEN_PRE_AUTH",
        SaleType.ClosePreAuth => "CLOSE_PRE_AUTH",
        SaleType.Sale => "SALE",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Tanımsız satış türü."),
    };

    // --- Yanıtlar ---

    /// <summary><c>ERROR</c> ise <see cref="AskErrorException"/> fırlatır, değilse mesajı aynen döner.</summary>
    public static IncomingMessage ThrowIfError(this IncomingMessage message) =>
        message.Type == MessageTypes.Error
            ? throw new AskErrorException(message.Code ?? "UNKNOWN", message.Message)
            : message;

    /// <summary>Yanıtın beklenen türde olduğunu doğrular. Protokol dışı bir yanıt kütüphane ya da cihaz hatasıdır.</summary>
    public static IncomingMessage Expect(this IncomingMessage message, string type) =>
        message.ThrowIfError().Type == type
            ? message
            : throw new AskException($"Beklenmeyen yanıt: {type} yerine {message.Type} geldi.");

    public static DeviceInfo ToDeviceInfo(this IncomingMessage message) => new(
        message.DeviceSerial,
        message.ProtocolVersion ?? 0,
        message.Operations ?? []);

    public static DeviceStatus ToDeviceStatus(this IncomingMessage message) => new(
        message.Available ?? false,
        message.Busy ?? false,
        message.PosConnected ?? false)
    {
        Mode = message.Mode is { ValueKind: JsonValueKind.Number } mode && mode.TryGetInt32(out var kind) && Enum.IsDefined(typeof(DeviceMode), kind)
            ? (DeviceMode)kind
            : DeviceMode.Unknown,
        OutOfServiceReason = message.OutOfServiceReason,
        License = message.License is { } license
            ? new LicenseTerm(ParseDate(license.ValidTo), license.DaysLeft, license.InGrace ?? false)
            : null,
        AppVersion = message.AppVersion,
        PaymentSerialNo = message.PaymentSerialNo,
    };

    /// <summary>
    /// <c>RESULT</c>: ödeme komutunun yanıtı, sonuç sorgusu ve TechPOS'ta işlem sorgusu. ASK'dan geçmemiş işlemde
    /// referans, kimlik, tür ve para birimi boş gelir; para birimi boşsa TL sayılır.
    /// </summary>
    public static PaymentResult ToPaymentResult(this IncomingMessage message) => new(
        message.Reference,
        message.TransactionId,
        ParseOperation(message.Operation),
        ParseStatus(message.Status),
        new Money(message.Amount ?? 0, message.CurrencyCode ?? Money.TurkishLira),
        message.AuthCode,
        message.CompletedAt,
        message.ErrorCode)
    {
        SaleType = ParseSaleType(message.SaleType),
        Installment = message.Installment ?? 0,
        ErrorMessage = message.ErrorMessage,
        Printed = message.Printed ?? false,
        SlipText = message.SlipText,
        Pos = message.Pos?.ToPosResponse(),
    };

    /// <summary>TechPOS'un PosResponse'u, cihazın gönderdiği haliyle.</summary>
    private static PosResponse ToPosResponse(this PosWire pos) => new()
    {
        Approved = pos.Approved ?? false,
        Status = pos.Status,
        ResponseCode = pos.ResponseCode,
        ErrorCode = pos.ErrorCode,
        Message = pos.Message,
        Amount = pos.Amount ?? 0,
        Installment = pos.Installment ?? 0,
        AuthCode = pos.AuthCode,
        Rrn = pos.Rrn,
        Stan = pos.Stan,
        ProcessNumber = pos.ProcessNumber,
        BatchNo = pos.BatchNo,
        BankReferenceNo = pos.BankReferenceNo,
        RefundBankReferenceNo = pos.RefundBankReferenceNo,
        TransDateTime = ParsePosTime(pos.TransDateTime),
        MaskedPan = pos.MaskedPan,
        CardType = pos.CardType,
        OnusType = pos.OnusType,
        IssuerId = pos.IssuerId,
        AcquirerId = pos.AcquirerId,
        MerchantNo = pos.MerchantNo,
        TerminalNo = pos.TerminalNo,
        PaymentSerialNo = pos.PaymentSerialNo,
        OperationCode = pos.OperationCode,
        TransactionType = pos.TransactionType,
        LoyaltyPointAmount = pos.LoyaltyPointAmount ?? 0,
        GuestCheck = pos.ZNo is null && pos.RNo is null && pos.InvoiceNo is null ? null : new GuestCheck(pos.ZNo, pos.RNo, pos.InvoiceNo),
        TransactionUniqueId = pos.TransactionUniqueId,
        SlipType = pos.SlipType,
        CustomerSlip = pos.CustomerSlip,
        MerchantSlip = pos.MerchantSlip,
        Printed = pos.Printed ?? false,
    };

    /// <summary>Bakım komutunun teldeki adı: <see cref="TerminalCommand.KeyExchange"/> → <c>KEY_EXCHANGE</c>.</summary>
    public static string WireName(this TerminalCommand command) => command switch
    {
        TerminalCommand.KeyExchange => AskOperations.KeyExchange,
        TerminalCommand.ParamDownload => AskOperations.ParamDownload,
        TerminalCommand.InstallTerminal => AskOperations.InstallTerminal,
        // Tanımsız değer "varsayılan" bir komuta düşmesin: cihaza hiç gitmez.
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Tanımsız terminal komutu."),
    };

    public static TerminalInfo ToTerminalInfo(this IncomingMessage message) => new()
    {
        PaymentSerialNo = message.PaymentSerialNo,
        MerchantNo = message.MerchantNo,
        TerminalNo = message.TerminalNo,
        BatchNo = message.BatchNo,
        AppVersion = message.AppVersion,
        ContractVersion = message.ContractVersion ?? 0,
        PaymentSerialNoAvailable = message.PaymentSerialNoAvailable ?? false,
        KeysLoaded = message.KeysLoaded ?? false,
        ParamsLoaded = message.ParamsLoaded ?? false,
        SetupComplete = message.SetupComplete ?? false,
        LastEndOfDay = ParsePosTime(message.LastEndOfDayDate),
        LastParamDownload = ParsePosTime(message.LastParamDownloadDate),
        Mode = message.Mode is { ValueKind: JsonValueKind.String } mode ? mode.GetString() : null,
    };

    public static CommandResult ToCommandResult(this IncomingMessage message) => new(
        message.Command ?? "",
        message.ResultCodeValue is { } value && Enum.IsDefined(typeof(PosResultCode), value) ? (PosResultCode)value : PosResultCode.Error,
        message.Message,
        message.Printed ?? false)
    {
        Pos = message.Pos?.ToPosResponse(),
    };

    public static EndOfDayResult ToEndOfDayResult(this IncomingMessage message) => new(
        message.Approved ?? false,
        message.Message,
        message.ResponseCode,
        message.BatchNo,
        message.ZNo,
        ParsePosTime(message.TransDateTime),
        (message.Totals ?? []).Select(t =>
        {
            var currency = (t.CurrencyCode ?? Money.TurkishLira).TrimStart('0');
            return new CurrencyTotal(
                currency,
                new Money(t.PositiveAmount ?? 0, currency),
                t.PositiveCount ?? 0,
                new Money(t.NegativeAmount ?? 0, currency),
                t.NegativeCount ?? 0);
        }).ToList(),
        message.SlipData)
    {
        Status = message.Status,
        Reference = message.Reference,
    };

    /// <summary>TechPOS listeyi veremediyse (Approved = false) boş liste yerine nedeni bildirilir.</summary>
    public static IReadOnlyList<Acquirer> ToAcquirers(this IncomingMessage message) => message.Approved == false
        ? throw new AskException($"Banka listesi alınamadı: {message.Message ?? "TechPOS yanıt vermedi"}")
        : (message.Acquirers ?? []).Select(a => new Acquirer(
            a.AcquirerId ?? "",
            a.Name ?? "",
            a.IsDefault ?? false)
        {
            TerminalNumbers = a.TerminalNo ?? [],
            MerchantNo = a.MerchantNo,
            // Eski ASK alanı göndermez ve yalnızca etkin bankaları listeler.
            IsActive = a.IsActive ?? true,
        }).ToList();

    /// <summary>EVENT mesajından aşama: önce TechPOS'un EcrStatus adı, yoksa eski kaba aşama.</summary>
    public static PaymentStage? ParseStage(IncomingMessage message) => message.Status switch
    {
        "PRESENT_CARD" => PaymentStage.CardWaiting,
        "PROCESSING" => PaymentStage.Processing,
        "STARTED" => PaymentStage.Started,
        "ONLINE" => PaymentStage.Online,
        "PRINTING" => PaymentStage.Printing,
        "SELECT_APPLICATION" => PaymentStage.SelectApplication,
        "SELECT_ACQUIRER" => PaymentStage.SelectAcquirer,
        "SELECT_POINTS" => PaymentStage.SelectPoints,
        "SELECT_DEPARTMENT" => PaymentStage.SelectDepartment,
        "ONLINE_CONFIRMATION" => PaymentStage.OnlineConfirmation,
        "CIFTCI_CREDIT" => PaymentStage.FarmerCardCredit,
        "CHIP_READ_FAILED" => PaymentStage.ChipReadFailed,
        "CONTACTLESS_LIMIT_EXCEEDED" => PaymentStage.ContactlessLimitExceeded,
        "USE_CHIP_INTERFACE" => PaymentStage.UseChipInterface,
        "PIN_ENTRY" => PaymentStage.PinEntry,
        "PIN_ENTERED" => PaymentStage.PinEntered,
        "CARD_REMOVED" => PaymentStage.CardRemoved,
        "ACQUIRER_SELECTED" => PaymentStage.AcquirerSelected,
        "SELECT_TERMINAL" => PaymentStage.SelectTerminal,
        "TERMINAL_SELECTED" => PaymentStage.TerminalSelected,
        "CARD_READING_IN_PROGRESS" => PaymentStage.CardReading,
        "CARD_READ_SUCCESS" => PaymentStage.CardRead,
        "QR_SCREEN_OPEN" => PaymentStage.QrScreenOpen,
        "QR_CREATED_SUCCESS" => PaymentStage.QrCreated,
        "MANUAL_ENTRY_SCREEN" => PaymentStage.ManualEntry,
        "BYPASS_PIN" => PaymentStage.PinBypassed,
        _ => message.Stage switch
        {
            "CARD_WAITING" => PaymentStage.CardWaiting,
            "PROCESSING" => PaymentStage.Processing,
            _ => null, // Yeni sürümde eklenen aşama: yok sayılır.
        },
    };

    private static PaymentOperation? ParseOperation(string? operation) => operation switch
    {
        "SALE" => PaymentOperation.Sale,
        "VOID" => PaymentOperation.Void,
        "REFUND" => PaymentOperation.Refund,
        "PRE_AUTH" => PaymentOperation.PreAuth,
        "PRE_AUTH_CLOSE" => PaymentOperation.PreAuthClose,
        "PRE_AUTH_CANCEL" => PaymentOperation.PreAuthCancel,
        _ => null, // ASK'dan geçmemiş işlem (TechPOS sorgusu) ya da tanınmayan tür.
    };

    private static SaleType? ParseSaleType(string? type) => type switch
    {
        "SALE" => SaleType.Sale,
        "INSTALLMENT" => SaleType.Installment,
        "VAR_INSTALLMENT" => SaleType.VariableInstallment,
        "POINTS_SALE" => SaleType.PointsSale,
        "OPEN_PRE_AUTH" => SaleType.OpenPreAuth,
        "CLOSE_PRE_AUTH" => SaleType.ClosePreAuth,
        _ => null,
    };

    /// <summary>
    /// <c>PENDING</c> önce ayrıca ele alınır (işlem sürüyor, sonuç değil); tanınmayan durum güvenli tarafta kalır:
    /// <see cref="PaymentStatus.Unknown"/> (mutabakat gerekir).
    /// </summary>
    private static PaymentStatus ParseStatus(string? status) => status switch
    {
        "PENDING" => PaymentStatus.Pending,
        "APPROVED" => PaymentStatus.Approved,
        "DECLINED" => PaymentStatus.Declined,
        "TIMEOUT" => PaymentStatus.Timeout,
        "CANCELLED" => PaymentStatus.Cancelled,
        "FAILED" => PaymentStatus.Failed,
        _ => PaymentStatus.Unknown,
    };

    /// <summary>Lisans bitiş günü: <c>yyyy-MM-dd</c>.</summary>
    private static DateOnly? ParseDate(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>TechPOS zaman biçimi: <c>yyyyMMddHHmmss</c> (Türkiye yerel saati).</summary>
    private static DateTime? ParsePosTime(string? text) =>
        DateTime.TryParseExact(text, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : null;
}
