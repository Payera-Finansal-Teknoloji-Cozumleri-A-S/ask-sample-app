// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

namespace Payera.Ask.Client;

/// <summary>
/// ASK'nın işlem kataloğu: cihazın <see cref="DeviceInfo.Operations"/> listesinde bildirdiği adlar, aynı sırayla.
/// Adlar TSM'nin lisans işlem kataloğuyla birebir aynıdır. Hangi işlemin açık olduğuna yalnızca lisansınız karar
/// verir; bir işlemi göstermeden önce <c>client.Device.Supports(AskOperations.EndOfDay)</c> ile sorun.
/// </summary>
/// <remarks>
/// İşlem sonucu sorgusu (<c>RESULT</c>) ve cihaz durumu (<c>STATUS</c>) bu katalogda yoktur: lisans işlemi değil,
/// <c>HELLO</c> ve <c>PING</c> gibi protokol mesajıdır. ASK 1.0.7 ve üstü onları bağlanmış her uygulamaya yanıtlar.
/// </remarks>
/// <remarks>
/// Ödeme işlemleri TechPOS'un 18 işlem türüdür, aynı sırayla. İptal ve iade asıl işleme göre ayrı izindir: asıl işlemi ön
/// provizyon olan iptal (açık batch'teki ön provizyon) <see cref="PreAuthVoid"/>, asıl işlemle ya da TechPOS numarasıyla
/// yapılan iade <see cref="RefundWithRrn"/> ister; mesajları yine <c>VOID</c> ve <c>REFUND</c>'dur.
/// <see cref="Unsupported"/> işlemleri TechPOS henüz istemeye açmadı: lisansta bulunabilirler ama cihaz listelemez
/// (<c>Supports</c> false döner) ve istenirse <see cref="AskErrorCodes.NotSupported"/> yanıtlar.
/// </remarks>
/// <remarks>
/// <see cref="Risky"/> işlemler (kurulum ve bakım, POS menüsü, kesinti kurtarma, terminal bilgisi) TSM'de riskli
/// işaretlidir: yalnızca lisans açıkça listelediğinde çalışır ve her çalışması TSM'de kayıt bırakır.
/// </remarks>
public static class AskOperations
{
    // Ödeme ailesi: TechPOS'un 18 işlem türü, aynı sırayla. Satış türleri ayrı izindir: SALE yalnız tek çekim satışı açar;
    // taksitli satış, vade farklı taksit ve puan kullanımı için lisansta kendi adları bulunmalıdır. Mesaj her birinde
    // SALE + SaleType'tır.
    /// <summary>Tek çekim satış (<c>SALE</c>; <see cref="SaleType.Sale"/>, taksit en çok 1). TechPOS: sale.</summary>
    public const string Sale = "SALE";
    /// <summary>İptal (gün sonu alınmamış işlem; ön provizyon değil). TechPOS: cancel.</summary>
    public const string Void = "VOID";
    /// <summary>Ön provizyon açma (<c>SALE</c> + <see cref="SaleType.OpenPreAuth"/>). TechPOS: preAuthorization.</summary>
    public const string PreAuth = "PRE_AUTH";
    /// <summary>Ön provizyon kapama (<c>SALE</c> + <see cref="SaleType.ClosePreAuth"/>). TechPOS: preAuthorizationClose.</summary>
    public const string PreAuthClose = "PRE_AUTH_CLOSE";
    /// <summary>
    /// Ön provizyon iptali: açık batch'teki ön provizyonun iptali (<c>VOID</c>, asıl işlem ön provizyon). TechPOS:
    /// preAuthorizationCancel.
    /// </summary>
    public const string PreAuthVoid = "PRE_AUTH_VOID";
    /// <summary>Batch dışı ön provizyon iptali (<c>PRE_AUTH_CANCEL</c>). TechPOS: offBatchPreAuthorizationCancel.</summary>
    public const string PreAuthCancel = "PRE_AUTH_CANCEL";
    /// <summary>Eşleniksiz iade (<c>REFUND</c>, asıl işlem ve TechPOS numarası yok). TechPOS: refund.</summary>
    public const string Refund = "REFUND";
    /// <summary>
    /// RRN ile iade: asıl işlemle (<c>OriginalReference</c>) ya da TechPOS numarasıyla (<c>ReferenceNumber</c>) yapılan
    /// <c>REFUND</c>. TechPOS: refundWithRRN.
    /// </summary>
    public const string RefundWithRrn = "REFUND_WITH_RRN";
    /// <summary>Taksitli satış (<c>SALE</c> + <see cref="SaleType.Installment"/> ya da 1'den büyük taksit). TechPOS: loyaltyInstallment.</summary>
    public const string Installment = "INSTALLMENT";
    /// <summary>Puan kullanımı (<c>SALE</c> + <see cref="SaleType.PointsSale"/>). TechPOS: loyaltyPointsUsage.</summary>
    public const string PointsSale = "POINTS_SALE";
    /// <summary>Puan sorgusu. TechPOS henüz istemeye açmadı (<see cref="Unsupported"/>).</summary>
    public const string PointsInquiry = "POINTS_INQUIRY";
    /// <summary>Vade farklı (değişken) taksitli satış (<c>SALE</c> + <see cref="SaleType.VariableInstallment"/>). TechPOS: lateChargeInstallment.</summary>
    public const string VariableInstallment = "VAR_INSTALLMENT";
    /// <summary>Vade farklı taksit sorgusu. TechPOS henüz istemeye açmadı.</summary>
    public const string VariableInstallmentInquiry = "VAR_INSTALLMENT_INQUIRY";
    /// <summary>Online imprinter. TechPOS henüz istemeye açmadı.</summary>
    public const string OnlineImprinter = "ONLINE_IMPRINTER";
    /// <summary>Taksitlendirilemeyen satış. TechPOS henüz istemeye açmadı.</summary>
    public const string NonInstallableSale = "NON_INSTALLABLE_SALE";
    /// <summary>Çiftçi kartı satışı. TechPOS henüz istemeye açmadı.</summary>
    public const string FarmerCardSale = "FARMER_CARD_SALE";
    /// <summary>Çiftçi kartı kampanya satışı. TechPOS henüz istemeye açmadı.</summary>
    public const string FarmerCardCampaignSale = "FARMER_CARD_CAMPAIGN_SALE";
    /// <summary>Çiftçi kartı sorgusu. TechPOS henüz istemeye açmadı.</summary>
    public const string FarmerCardInquiry = "FARMER_CARD_INQUIRY";

    // Ekran açan terminal komutları
    /// <summary>Gün sonu.</summary>
    public const string EndOfDay = "END_OF_DAY";
    /// <summary>Son fişi yeniden yazdırma.</summary>
    public const string PrintLastReceipt = "PRINT_LAST_RECEIPT";
    /// <summary>Elektrik kesintisi kurtarma (riskli).</summary>
    public const string PowerCutRecovery = "POWER_CUT_RECOVERY";
    /// <summary>Cihazda POS menüsünü açma (riskli).</summary>
    public const string OpenPosMenu = "OPEN_POS_MENU";

    // Ekran açmayan sorgular
    /// <summary>TechPOS'ta işlem sorgusu (referansla ya da işlem no / RRN ile).</summary>
    public const string CheckTransaction = "CHECK_TRANSACTION";
    /// <summary>Terminal bilgisi (riskli).</summary>
    public const string PropertiesInfo = "PROPERTIES_INFO";
    /// <summary>Banka listesi.</summary>
    public const string AcquirerList = "ACQUIRER_LIST";

    // Kurulum ve bakım (riskli): adları TerminalCommand değerlerinin teldeki adlarıdır.
    /// <summary>Anahtar değişimi.</summary>
    public const string KeyExchange = "KEY_EXCHANGE";
    /// <summary>Parametre indirme.</summary>
    public const string ParamDownload = "PARAM_DOWNLOAD";
    /// <summary>Terminal kurulumu.</summary>
    public const string InstallTerminal = "INSTALL_TERMINAL";

    /// <summary>Bütün işlemler, ASK kataloğundaki sırayla (28 işlem; 18'i ödeme).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Sale, Void, PreAuth, PreAuthClose, PreAuthVoid, PreAuthCancel, Refund, RefundWithRrn,
        Installment, PointsSale, PointsInquiry, VariableInstallment, VariableInstallmentInquiry,
        OnlineImprinter, NonInstallableSale, FarmerCardSale, FarmerCardCampaignSale, FarmerCardInquiry,
        EndOfDay, PrintLastReceipt, PowerCutRecovery, OpenPosMenu,
        CheckTransaction, PropertiesInfo, AcquirerList,
        KeyExchange, ParamDownload, InstallTerminal,
    ];

    /// <summary>
    /// TechPOS'un henüz istemeye açmadığı işlemler: lisansta bulunabilir, cihaz listelemez ve istenirse
    /// <see cref="AskErrorCodes.NotSupported"/> yanıtlar.
    /// </summary>
    public static IReadOnlyList<string> Unsupported { get; } =
    [
        PointsInquiry, VariableInstallmentInquiry, OnlineImprinter, NonInstallableSale,
        FarmerCardSale, FarmerCardCampaignSale, FarmerCardInquiry,
    ];

    /// <summary>TSM'de riskli işaretli işlemler: lisans açıkça listelemeli, her çalışması kayıt bırakır.</summary>
    public static IReadOnlyList<string> Risky { get; } =
    [
        PowerCutRecovery, OpenPosMenu, PropertiesInfo,
        KeyExchange, ParamDownload, InstallTerminal,
    ];
}
