// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Payera.Ask.Client.Transport;
using Payera.Ask.Simulator;

namespace Payera.Ask.Client.Tests;

/// <summary>
/// Tel biçiminin protokol 2 kuralları; kütüphanenin artık göndermediği mesajlar dahil. Simülatöre ham
/// JSON çerçeveleriyle konuşulur: .NET dışı bir entegratörün göreceği budur.
/// </summary>
public sealed class ProtocolTests : IAsyncLifetime
{
    private readonly CancellationTokenSource _stop = new();
    private Task _running = Task.CompletedTask;
    private int _port;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var simulator = new AskSimulator(new SimulatorOptions
        {
            Port = 0,
            CardDelay = TimeSpan.FromMilliseconds(20),
            HostDelay = TimeSpan.FromMilliseconds(20),
        });
        _running = simulator.RunAsync(_stop.Token);
        _port = await simulator.Listening;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _running;
        _stop.Dispose();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Hello_accepts_version_1_or_2_and_always_answers_2(int version)
    {
        await using var wire = await Wire.OpenAsync(_port);

        var reply = await wire.AskAsync($$"""{"Type":"HELLO","MessageId":"h","ProtocolVersion":{{version}},"ClientId":"dev","LicenseKey":"dev-license"}""");

        Assert.Equal("HELLO_OK", (string?)reply["Type"]);
        Assert.Equal(2, (int?)reply["ProtocolVersion"]);
    }

    [Theory]
    [InlineData("""{"Type":"HELLO","MessageId":"h","ClientId":"dev","LicenseKey":"dev-license"}""")]
    [InlineData("""{"Type":"HELLO","MessageId":"h","ProtocolVersion":3,"ClientId":"dev","LicenseKey":"dev-license"}""")]
    public async Task Hello_without_a_supported_version_is_refused(string hello)
    {
        await using var wire = await Wire.OpenAsync(_port);

        var reply = await wire.AskAsync(hello);

        Assert.Equal(("ERROR", "PROTOCOL_UNSUPPORTED"), ((string?)reply["Type"], (string?)reply["Code"]));
    }

    [Theory]
    [InlineData("POWER_CUT_RECOVERY")]
    [InlineData("OPEN_POS_MENU")]
    [InlineData("PROPERTIES_INFO")]
    [InlineData("KEY_EXCHANGE")]
    [InlineData("PARAM_DOWNLOAD")]
    [InlineData("INSTALL_TERMINAL")]
    public async Task Risky_messages_run_when_the_license_lists_them(string type)
    {
        // Geliştirme lisansı 28 işlemin hepsini taşır: bakım mesajı çalışır.
        await using var wire = await Wire.HelloAsync(_port);

        var reply = await wire.AskAsync($$"""{"Type":"{{type}}","MessageId":"k-1"}""");

        Assert.Equal("k-1", (string?)reply["MessageId"]);
        Assert.Equal(type == "PROPERTIES_INFO" ? "PROPERTIES_INFO" : "COMMAND_RESULT", (string?)reply["Type"]);
    }

    [Theory]
    [InlineData("DELETE_KEYS")]
    [InlineData("DELETE_PARAMETERS")]
    [InlineData("DELETE_REVERSALS")]
    [InlineData("DELETE_BATCH")]
    [InlineData("DELETE_ADVICE")]
    public async Task Deletion_messages_are_not_part_of_the_external_protocol(string type)
    {
        // Silme komutları yalnız TSM'in uzak komutudur; harici uygulamaya bilinmeyen mesaj türü olarak yanıtlanır.
        await using var wire = await Wire.HelloAsync(_port);

        var reply = await wire.AskAsync($$"""{"Type":"{{type}}","MessageId":"d-1"}""");

        Assert.Equal(("ERROR", "UNKNOWN_TYPE"), ((string?)reply["Type"], (string?)reply["Code"]));
    }

    [Theory]
    [InlineData("POINTS_INQUIRY")]
    [InlineData("VAR_INSTALLMENT_INQUIRY")]
    [InlineData("ONLINE_IMPRINTER")]
    [InlineData("NON_INSTALLABLE_SALE")]
    [InlineData("FARMER_CARD_SALE")]
    [InlineData("FARMER_CARD_CAMPAIGN_SALE")]
    [InlineData("FARMER_CARD_INQUIRY")]
    public async Task Operations_techpos_has_not_opened_answer_not_supported(string type)
    {
        // Katalogda ve lisansta var ama TechPOS istemeye açmadı: HELLO_OK'ta yok, istenirse NOT_SUPPORTED.
        await using var wire = await Wire.HelloAsync(_port);

        var reply = await wire.AskAsync($$"""{"Type":"{{type}}","MessageId":"u-1"}""");

        Assert.Equal(("ERROR", AskErrorCodes.NotSupported), ((string?)reply["Type"], (string?)reply["Code"]));
        Assert.Contains(type, AskOperations.Unsupported);
    }

    [Fact]
    public async Task Matched_refund_needs_refund_with_rrn_and_pre_auth_void_needs_its_own_permission()
    {
        var restricted = new AskSimulator(new SimulatorOptions { Port = 0, Operations = ["SALE", "PRE_AUTH", "VOID", "REFUND"] });
        _ = restricted.RunAsync(_stop.Token);
        await using var wire = await Wire.HelloAsync(await restricted.Listening);
        await wire.AskAsync("""{"Type":"SALE","MessageId":"s","Reference":"S1","Amount":9000}""");
        await wire.AskAsync("""{"Type":"SALE","MessageId":"o","Reference":"O1","Amount":5000,"SaleType":"OPEN_PRE_AUTH"}""");

        var plain = await wire.AskAsync("""{"Type":"REFUND","MessageId":"r1","Reference":"I1","Amount":1000}""");
        var matched = await wire.AskAsync("""{"Type":"REFUND","MessageId":"r2","Reference":"I2","Amount":1000,"OriginalReference":"S1"}""");
        var byNumber = await wire.AskAsync("""{"Type":"REFUND","MessageId":"r3","Reference":"I3","Amount":1000,"ReferenceNumber":"620906167424"}""");
        var saleVoid = await wire.AskAsync("""{"Type":"VOID","MessageId":"v1","Reference":"V1","OriginalReference":"S1"}""");
        var preAuthVoid = await wire.AskAsync("""{"Type":"VOID","MessageId":"v2","Reference":"V2","OriginalReference":"O1"}""");

        Assert.Equal("RESULT", (string?)plain["Type"]);
        Assert.Equal("Bu lisansla izin verilmeyen işlem: REFUND_WITH_RRN", (string?)matched["Message"]);
        Assert.Equal("Bu lisansla izin verilmeyen işlem: REFUND_WITH_RRN", (string?)byNumber["Message"]);
        Assert.Equal("RESULT", (string?)saleVoid["Type"]);
        Assert.Equal("OPERATION_NOT_ALLOWED", (string?)preAuthVoid["Code"]);
        Assert.Equal("Bu lisansla izin verilmeyen işlem: PRE_AUTH_VOID", (string?)preAuthVoid["Message"]);
    }

    [Fact]
    public async Task Pre_auth_void_permission_alone_voids_only_a_pre_authorization()
    {
        var restricted = new AskSimulator(new SimulatorOptions { Port = 0, Operations = ["SALE", "PRE_AUTH", "PRE_AUTH_VOID"] });
        _ = restricted.RunAsync(_stop.Token);
        await using var wire = await Wire.HelloAsync(await restricted.Listening);
        await wire.AskAsync("""{"Type":"SALE","MessageId":"s","Reference":"S1","Amount":9000}""");
        await wire.AskAsync("""{"Type":"SALE","MessageId":"o","Reference":"O1","Amount":5000,"SaleType":"OPEN_PRE_AUTH"}""");

        var preAuthVoid = await wire.AskAsync("""{"Type":"VOID","MessageId":"v1","Reference":"V1","OriginalReference":"O1"}""");
        var saleVoid = await wire.AskAsync("""{"Type":"VOID","MessageId":"v2","Reference":"V2","OriginalReference":"S1"}""");

        Assert.Equal(("RESULT", "VOID"), ((string?)preAuthVoid["Type"], (string?)preAuthVoid["Operation"]));
        Assert.Equal("Bu lisansla izin verilmeyen işlem: VOID", (string?)saleVoid["Message"]);
    }

    [Fact]
    public async Task Message_missing_from_the_license_is_refused_by_name()
    {
        var restricted = new AskSimulator(new SimulatorOptions { Port = 0, Operations = ["SALE"] });
        _ = restricted.RunAsync(_stop.Token);
        await using var wire = await Wire.HelloAsync(await restricted.Listening);

        var voidReply = await wire.AskAsync("""{"Type":"VOID","MessageId":"v","Reference":"V1"}""");
        var batch = await wire.AskAsync("""{"Type":"KEY_EXCHANGE","MessageId":"d"}""");

        Assert.Equal("OPERATION_NOT_ALLOWED", (string?)voidReply["Code"]);
        Assert.Equal("Bu lisansla izin verilmeyen işlem: VOID", (string?)voidReply["Message"]);
        Assert.Equal("Bu lisansla izin verilmeyen işlem: KEY_EXCHANGE", (string?)batch["Message"]);
    }

    [Fact]
    public async Task Result_and_status_are_answered_whatever_the_license_lists()
    {
        // İşlem sonucu ve cihaz durumu lisans işlemi değildir: listede olmasalar da yanıtlanır, katalogda görünmezler.
        var restricted = new AskSimulator(new SimulatorOptions { Port = 0, Operations = ["REFUND"] });
        _ = restricted.RunAsync(_stop.Token);
        await using var wire = await Wire.HelloAsync(await restricted.Listening);

        var status = await wire.AskAsync("""{"Type":"STATUS","MessageId":"s"}""");
        var result = await wire.AskAsync("""{"Type":"RESULT","MessageId":"r","Reference":"YOK"}""");

        Assert.Equal("STATUS", (string?)status["Type"]);
        Assert.NotEqual("OPERATION_NOT_ALLOWED", (string?)result["Code"]);
        Assert.Equal("r", (string?)result["MessageId"]);
        Assert.DoesNotContain("RESULT", AskOperations.All);
        Assert.DoesNotContain("STATUS", AskOperations.All);
    }

    [Theory]
    [InlineData("""{"Type":"SALE","MessageId":"a","Reference":"A1","Amount":100,"Installment":3}""", "INSTALLMENT")]
    [InlineData("""{"Type":"SALE","MessageId":"b","Reference":"B1","Amount":100,"Installment":3,"SaleType":"INSTALLMENT"}""", "INSTALLMENT")]
    [InlineData("""{"Type":"SALE","MessageId":"c","Reference":"C1","Amount":100,"Installment":3,"SaleType":"VAR_INSTALLMENT"}""", "VAR_INSTALLMENT")]
    [InlineData("""{"Type":"SALE","MessageId":"d","Reference":"D1","Amount":100,"SaleType":"POINTS_SALE"}""", "POINTS_SALE")]
    public async Task Sale_kinds_need_their_own_license_entry(string sale, string operation)
    {
        // Yalnız SALE taşıyan lisans tek çekim satışı açar; taksit, vade farkı ve puan kendi adını ister.
        var restricted = new AskSimulator(new SimulatorOptions { Port = 0, Operations = ["SALE"] });
        _ = restricted.RunAsync(_stop.Token);
        await using var wire = await Wire.HelloAsync(await restricted.Listening);

        var reply = await wire.AskAsync(sale);

        Assert.Equal("OPERATION_NOT_ALLOWED", (string?)reply["Code"]);
        Assert.Equal($"Bu lisansla izin verilmeyen işlem: {operation}", (string?)reply["Message"]);
    }

    [Theory]
    [InlineData("PRE_AUTH")]
    [InlineData("PRE_AUTH_CLOSE")]
    [InlineData("POS_RESPONSE")]
    public async Task Operation_names_that_are_not_message_types_are_unknown(string type)
    {
        await using var wire = await Wire.HelloAsync(_port);

        var reply = await wire.AskAsync($$"""{"Type":"{{type}}","MessageId":"u"}""");

        Assert.Equal("UNKNOWN_TYPE", (string?)reply["Code"]);
    }

    [Fact]
    public async Task Result_has_the_summary_fields_and_the_techpos_response()
    {
        await using var wire = await Wire.HelloAsync(_port);

        var reply = await wire.AskAsync("""{"Type":"SALE","MessageId":"m-1","Reference":"MBUS-1","Amount":4550,"CurrencyCode":"949"}""");

        Assert.Equal(
            ["Type", "MessageId", "Reference", "TransactionId", "Operation", "SaleType", "Status", "Amount", "CurrencyCode",
             "Installment", "AuthCode", "CompletedAt", "ErrorCode", "ErrorMessage", "Printed", "SlipText", "Pos"],
            reply.Select(p => p.Key).ToArray());
        Assert.Equal("APPROVED", (string?)reply["Status"]);
        // TechPOS'un yanıtı olduğu gibi; kart numarası maskeli.
        var pos = reply["Pos"]!.AsObject();
        Assert.True((bool?)pos["Approved"]);
        Assert.Equal("000000******1234", (string?)pos["MaskedPan"]);
        Assert.Equal((string?)reply["TransactionId"], (string?)pos["TransactionUniqueId"]);
        Assert.NotNull((string?)pos["Rrn"]);
        Assert.NotNull((string?)pos["CustomerSlip"]);
    }

    [Theory]
    [InlineData("31")]
    [InlineData("-1")]
    [InlineData("\"yarım dakika\"")]
    public async Task Result_wait_out_of_range_is_an_invalid_request(string wait)
    {
        await using var wire = await Wire.HelloAsync(_port);

        var reply = await wire.AskAsync($$"""{"Type":"RESULT","MessageId":"r","Reference":"YOK","Wait":{{wait}}}""");

        Assert.Equal("INVALID_REQUEST", (string?)reply["Code"]);
    }

    [Theory]
    [InlineData("\"Timeout\":0", "Timeout")]
    [InlineData("\"Timeout\":\"kısa\"", "Timeout")]
    [InlineData("\"SaleType\":\"INSTALLMENT\",\"Installment\":1", "Installment")]
    [InlineData("\"SaleType\":\"BILINMEYEN\"", "SaleType")]
    public async Task Device_side_payment_rules_refuse_invalid_fields(string fields, string mentioned)
    {
        await using var wire = await Wire.HelloAsync(_port);

        var reply = await wire.AskAsync($$"""{"Type":"SALE","MessageId":"p","Reference":"P-1","Amount":100,{{fields}}}""");

        Assert.Equal("INVALID_REQUEST", (string?)reply["Code"]);
        Assert.Contains(mentioned, (string?)reply["Message"]);
    }

    [Fact]
    public async Task Device_side_limits_for_description_and_metadata()
    {
        await using var wire = await Wire.HelloAsync(_port);
        var description = new string('a', 121);
        var metadata = new JsonObject { ["Not"] = new string('x', 2040) }.ToJsonString();

        var longText = await wire.AskAsync($$"""{"Type":"SALE","MessageId":"d","Reference":"D-1","Amount":100,"Description":"{{description}}"}""");
        var bigObject = await wire.AskAsync($$"""{"Type":"SALE","MessageId":"m","Reference":"D-2","Amount":100,"Metadata":{{metadata}}}""");
        // Nesne olmayan Metadata yok sayılır.
        var notObject = await wire.AskAsync("""{"Type":"SALE","MessageId":"n","Reference":"D-3","Amount":100,"Metadata":[1,2,3]}""");

        Assert.Equal("INVALID_REQUEST", (string?)longText["Code"]);
        Assert.Equal("INVALID_REQUEST", (string?)bigObject["Code"]);
        Assert.Equal("RESULT", (string?)notObject["Type"]);
    }

    [Fact]
    public async Task Check_transaction_needs_a_reference_or_a_number()
    {
        await using var wire = await Wire.HelloAsync(_port);

        var reply = await wire.AskAsync("""{"Type":"CHECK_TRANSACTION","MessageId":"c"}""");

        Assert.Equal("INVALID_REQUEST", (string?)reply["Code"]);
    }

    [Fact]
    public async Task Status_and_acquirer_list_have_the_version_2_shape()
    {
        await using var wire = await Wire.HelloAsync(_port);

        var status = await wire.AskAsync("""{"Type":"STATUS","MessageId":"s"}""");
        var banks = await wire.AskAsync("""{"Type":"ACQUIRER_LIST","MessageId":"a"}""");

        Assert.Equal(
            ["Type", "MessageId", "Available", "Busy", "PosConnected", "Mode", "OutOfServiceReason", "License", "AppVersion", "PaymentSerialNo"],
            status.Select(p => p.Key).ToArray());
        Assert.Equal(["ValidTo", "DaysLeft", "InGrace"], status["License"]!.AsObject().Select(p => p.Key).ToArray());
        Assert.Equal("STATUS_SUCCESS", (string?)banks["Status"]);
        Assert.All(banks["Acquirers"]!.AsArray(), bank =>
            Assert.Equal(["AcquirerId", "Name", "TerminalNo", "MerchantNo", "IsDefault", "IsActive"], bank!.AsObject().Select(p => p.Key).ToArray()));
    }

    [Fact]
    public async Task Too_deeply_nested_message_is_invalid()
    {
        await using var wire = await Wire.HelloAsync(_port);

        var reply = await wire.AskAsync("""{"Type":"PING","MessageId":"x","Metadata":""" + new string('[', 40) + new string(']', 40) + "}");

        Assert.Equal("INVALID_MESSAGE", (string?)reply["Code"]);
    }

    [Fact]
    public async Task A_new_connection_replaces_the_client_only_after_a_valid_hello()
    {
        await using var till = await Wire.HelloAsync(_port);
        await using var stranger = await Wire.OpenAsync(_port);
        await stranger.AskAsync("""{"Type":"PING","MessageId":"p"}""");

        // Lisanssız bağlantı kasayı düşürmez.
        Assert.Equal("STATUS", (string?)(await till.AskAsync("""{"Type":"STATUS","MessageId":"s1"}"""))["Type"]);

        await using var second = await Wire.HelloAsync(_port);
        await Assert.ThrowsAnyAsync<IOException>(() => till.AskAsync("""{"Type":"STATUS","MessageId":"s2"}"""));
    }

    [Fact]
    public async Task Five_refused_licenses_close_the_connection()
    {
        await using var wire = await Wire.OpenAsync(_port);
        const string wrong = """{"Type":"HELLO","MessageId":"h","ProtocolVersion":2,"ClientId":"dev","LicenseKey":"yanlis"}""";

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal("LICENSE_INVALID", (string?)(await wire.AskAsync(wrong))["Code"]);
        }

        await Assert.ThrowsAnyAsync<IOException>(() => wire.AskAsync(wrong));
    }

    [Fact]
    public async Task Connection_without_hello_is_closed()
    {
        var simulator = new AskSimulator(new SimulatorOptions { Port = 0, HelloTimeout = TimeSpan.FromMilliseconds(300) });
        _ = simulator.RunAsync(_stop.Token);
        await using var wire = await Wire.OpenAsync(await simulator.Listening);
        await wire.AskAsync("""{"Type":"PING","MessageId":"p"}""");

        await Task.Delay(700, Token);

        await Assert.ThrowsAnyAsync<IOException>(() => wire.AskAsync("""{"Type":"PING","MessageId":"p2"}"""));
    }

    [Fact]
    public async Task License_is_checked_before_the_fields_and_an_empty_license_allows_nothing()
    {
        var simulator = new AskSimulator(new SimulatorOptions { Port = 0, Operations = [] });
        _ = simulator.RunAsync(_stop.Token);
        await using var wire = await Wire.HelloAsync(await simulator.Listening);

        var reply = await wire.AskAsync("""{"Type":"SALE","MessageId":"x","Reference":"X1","Amount":0,"SaleType":"INSTALLMENT","Installment":1}""");

        Assert.Equal("OPERATION_NOT_ALLOWED", (string?)reply["Code"]);
        Assert.Contains("INSTALLMENT", (string?)reply["Message"]);
    }

    [Fact]
    public async Task Techpos_names_installments_and_pre_auth_voids_separately()
    {
        await using var wire = await Wire.HelloAsync(_port);
        var installment = await wire.AskAsync("""{"Type":"SALE","MessageId":"1","Reference":"T1","Amount":9000,"Installment":3}""");
        await wire.AskAsync("""{"Type":"SALE","MessageId":"2","Reference":"T2","Amount":9000,"SaleType":"OPEN_PRE_AUTH"}""");
        var preAuthVoid = await wire.AskAsync("""{"Type":"VOID","MessageId":"3","Reference":"T3","OriginalReference":"T2"}""");
        var saleVoid = await wire.AskAsync("""{"Type":"VOID","MessageId":"4","Reference":"T4","OriginalReference":"T1"}""");

        Assert.Equal("loyaltyInstallment", (string?)installment["Pos"]!["TransactionType"]);
        Assert.Equal("preAuthorizationCancel", (string?)preAuthVoid["Pos"]!["TransactionType"]);
        Assert.Equal("cancel", (string?)saleVoid["Pos"]!["TransactionType"]);
    }

    /// <summary>Ham çerçeveyle konuşan en küçük istemci.</summary>
    private sealed class Wire : IAsyncDisposable
    {
        private readonly TcpClient _tcp;
        private readonly NetworkStream _stream;

        private Wire(TcpClient tcp)
        {
            _tcp = tcp;
            _stream = tcp.GetStream();
        }

        public static async Task<Wire> OpenAsync(int port)
        {
            var tcp = new TcpClient();
            await tcp.ConnectAsync("127.0.0.1", port, Token);
            return new Wire(tcp);
        }

        public static async Task<Wire> HelloAsync(int port)
        {
            var wire = await OpenAsync(port);
            var reply = await wire.AskAsync("""{"Type":"HELLO","MessageId":"h","ProtocolVersion":2,"ClientId":"dev","LicenseKey":"dev-license"}""");
            Assert.Equal("HELLO_OK", (string?)reply["Type"]);
            return wire;
        }

        /// <summary>İsteği gönderir; aynı MessageId ile gelen ilk EVENT dışı yanıtı döner.</summary>
        public async Task<JsonObject> AskAsync(string json)
        {
            var id = (string?)JsonNode.Parse(json)?["MessageId"];
            await FrameCodec.WriteAsync(_stream, Encoding.UTF8.GetBytes(json), Token);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            while (await FrameCodec.ReadAsync(_stream, timeout.Token) is { } frame)
            {
                var reply = JsonNode.Parse(frame)!.AsObject();
                if ((string?)reply["Type"] != "EVENT" && ((string?)reply["MessageId"] == id || reply["MessageId"] is null))
                {
                    return reply;
                }
            }
            throw new IOException("Bağlantı yanıt gelmeden kapandı.");
        }

        public ValueTask DisposeAsync()
        {
            _stream.Dispose();
            _tcp.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
