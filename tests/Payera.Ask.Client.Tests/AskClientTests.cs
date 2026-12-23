// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using Payera.Ask.Client.Transport;
using Payera.Ask.Simulator;

namespace Payera.Ask.Client.Tests;

/// <summary>
/// İstemciyi gerçek TCP üzerinden simülatöre karşı sınar. Simülatör protokolü istemciden bağımsız uygular;
/// bu testler aynı zamanda tel biçiminin sözleşme testidir.
/// </summary>
public sealed class AskClientTests : IAsyncLifetime
{
    private static readonly AskCredentials Dev = new("dev", "dev-license");

    private readonly CancellationTokenSource _stop = new();
    private readonly List<Task> _servers = [];
    private AskSimulator _simulator = null!;
    private int _port;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => (_simulator, _port) = await StartAsync(new SimulatorOptions());

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await Task.WhenAll(_servers);
        _stop.Dispose();
    }

    /// <summary>Hızlı gecikmelerle bir simülatör başlatır; test bitince durur.</summary>
    private async Task<(AskSimulator Simulator, int Port)> StartAsync(SimulatorOptions options)
    {
        var simulator = new AskSimulator(options with
        {
            Port = 0,
            CardDelay = options.CardDelay == new SimulatorOptions().CardDelay ? TimeSpan.FromMilliseconds(150) : options.CardDelay,
            HostDelay = options.HostDelay == new SimulatorOptions().HostDelay ? TimeSpan.FromMilliseconds(100) : options.HostDelay,
        });
        _servers.Add(simulator.RunAsync(_stop.Token));
        return (simulator, await simulator.Listening);
    }

    private AskClient NewClient(AskCredentials? credentials = null, AskClientOptions? options = null, int? port = null) =>
        new(new TcpTransport("127.0.0.1", port ?? _port), credentials ?? Dev, options);

    private async Task<AskClient> ConnectedClient(AskClientOptions? options = null, int? port = null)
    {
        var client = NewClient(options: options, port: port);
        await client.ConnectAsync(Token);
        return client;
    }

    // ------------------------------------------------------------------ Bağlantı

    [Fact]
    public async Task Second_client_takes_over_and_the_first_learns_why_it_was_dropped()
    {
        await using var first = await ConnectedClient();
        var dropped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.StateChanged += (_, state) =>
        {
            if (state == AskConnectionState.Disconnected) dropped.TrySetResult();
        };

        // ASK aynı anda tek istemciye hizmet verir: yeni bağlantı eskisinin yerini alır.
        await using var second = await ConnectedClient();
        await dropped.Task.WaitAsync(TimeSpan.FromSeconds(5), Token);

        Assert.Equal(AskConnectionState.Connected, second.State);
        Assert.NotNull(first.DisconnectReason);
        Assert.Contains("yerini aldı", first.DisconnectReason!.Message);
    }

    [Fact]
    public async Task Disposed_client_does_not_reconnect()
    {
        var client = await ConnectedClient();
        await client.DisposeAsync();

        var error = await Assert.ThrowsAsync<AskConnectionException>(() => client.ConnectAsync(Token));
        Assert.IsType<ObjectDisposedException>(error.InnerException);
    }

    [Fact]
    public async Task Failing_progress_handler_does_not_break_the_payment()
    {
        await using var client = await ConnectedClient();
        client.StateChanged += (_, _) => throw new InvalidOperationException("uygulama hatası");

        var result = await client.SaleAsync(new SaleRequest("THROW-1", Money.FromLira(10m)), new ThrowingProgress(), Token);

        Assert.True(result.IsApproved);
        Assert.Equal(AskConnectionState.Connected, client.State);
    }

    [Theory]
    [InlineData("", 9000)]
    [InlineData("127.0.0.1", 70000)]
    public async Task Invalid_address_is_a_connection_error_not_a_crash(string host, int port)
    {
        await using var client = new AskClient(new TcpTransport(host, port), Dev);
        await Assert.ThrowsAsync<AskConnectionException>(() => client.ConnectAsync(Token));
    }

    [Fact]
    public async Task Payment_updates_carry_the_device_text_with_every_event()
    {
        await using var client = await ConnectedClient();
        var updates = new List<PaymentUpdate>();
        client.PaymentUpdated += (_, update) => { lock (updates) updates.Add(update); };

        await client.SaleAsync(new SaleRequest("UPD-1", Money.FromLira(10m)), cancellationToken: Token);

        lock (updates)
        {
            var card = Assert.Single(updates, u => u.Status == "PRESENT_CARD");
            Assert.Equal(PaymentStage.CardWaiting, card.Stage);
            Assert.Equal(1, card.StatusCode);
            Assert.Equal("Kartı okutun", card.Message);
        }
    }

    [Theory]
    [InlineData(31, true)]
    [InlineData(32, false)]
    public async Task Metadata_deeper_than_the_device_accepts_is_not_sent(int depth, bool accepted)
    {
        await using var client = await ConnectedClient();
        var metadata = new JsonObject();
        var current = metadata;
        for (var level = 1; level < depth; level++)
        {
            var next = new JsonObject();
            current["a"] = next;
            current = next;
        }

        var sale = () => client.SaleAsync(new SaleRequest($"DEEP-{depth}", Money.FromLira(10m)) { Metadata = metadata }, cancellationToken: Token);

        if (accepted)
        {
            Assert.True((await sale()).IsApproved);
        }
        else
        {
            var error = await Assert.ThrowsAsync<ArgumentException>(sale);
            Assert.Contains("31 düzey", error.Message);
        }
    }

    private sealed class ThrowingProgress : IProgress<PaymentStage>
    {
        public void Report(PaymentStage value) => throw new InvalidOperationException("arayüz iş parçacığı dışı erişim");
    }

    [Fact]
    public async Task Connect_authenticates_with_protocol_2_and_returns_device_info()
    {
        await using var client = NewClient();
        var states = new List<AskConnectionState>();
        client.StateChanged += (_, state) => states.Add(state);
        var sent = new List<string>();
        client.MessageLogged += (_, m) => { if (m.Direction == WireDirection.Sent) sent.Add(m.Json); };

        var device = await client.ConnectAsync(Token);

        Assert.Equal("SIM00000001", device.DeviceSerial);
        Assert.Equal(2, device.ProtocolVersion);
        Assert.True(device.Supports(AskOperations.Sale));
        Assert.Equal([AskConnectionState.Connecting, AskConnectionState.Connected], states);
        Assert.Contains(sent, json => json.Contains("\"Type\":\"HELLO\"") && json.Contains("\"ProtocolVersion\":2"));
    }

    [Fact]
    public async Task Wrong_license_is_rejected()
    {
        await using var client = NewClient(new AskCredentials("dev", "yanlis"));

        var error = await Assert.ThrowsAsync<AskErrorException>(() => client.ConnectAsync(Token));

        Assert.Equal(AskErrorCodes.LicenseInvalid, error.Code);
        Assert.Equal(AskConnectionState.Disconnected, client.State);
    }

    [Fact]
    public async Task Unreachable_device_gives_connection_error()
    {
        await using var client = new AskClient(new TcpTransport("127.0.0.1", 1), Dev);
        await Assert.ThrowsAsync<AskConnectionException>(() => client.ConnectAsync(Token));
    }

    [Fact]
    public async Task Requests_before_connect_fail_fast()
    {
        await using var client = NewClient();
        await Assert.ThrowsAsync<AskConnectionException>(() => client.GetStatusAsync(Token));
    }

    [Fact]
    public async Task Ping_and_status_work()
    {
        await using var client = await ConnectedClient();

        Assert.True(await client.PingAsync(Token) > TimeSpan.Zero);
        var status = await client.GetStatusAsync(Token);

        Assert.Equal(new DeviceStatus(Available: true, Busy: false, PosConnected: true)
        {
            Mode = DeviceMode.InService,
            License = new LicenseTerm(null, null, false),
            AppVersion = "1.0.9",
            PaymentSerialNo = "PMRSIM000001",
        }, status);
        Assert.True(status.CanSell);
        Assert.True(status.License!.IsUnlimited);
    }

    [Fact]
    public async Task Heartbeat_keeps_an_idle_connection_open()
    {
        // ASK sessiz bağlantıyı kapatır; bu simülatörde sınır 400 ms, PING aralığı 100 ms.
        var (_, port) = await StartAsync(new SimulatorOptions { IdleTimeout = TimeSpan.FromMilliseconds(400) });

        await using var client = NewClient(options: new AskClientOptions { HeartbeatInterval = TimeSpan.FromMilliseconds(100) }, port: port);
        await client.ConnectAsync(Token);
        await Task.Delay(1000, Token);

        Assert.Equal(AskConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task Dropped_connection_is_reported()
    {
        await using var client = await ConnectedClient();
        var disconnected = new TaskCompletionSource();
        client.StateChanged += (_, state) =>
        {
            if (state == AskConnectionState.Disconnected) disconnected.TrySetResult();
        };

        _simulator.DropClient();

        await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(5), Token);
        Assert.Null(client.Device);
    }

    // ------------------------------------------------------------------ Ödeme

    [Fact]
    public async Task Sale_reports_stages_and_is_approved()
    {
        await using var client = await ConnectedClient();
        var stages = new List<PaymentStage>();

        var result = await client.SaleAsync(
            new SaleRequest("S-1", Money.FromLira(125.50m)) { Installment = 3 },
            new SynchronousProgress<PaymentStage>(stages.Add),
            Token);

        Assert.True(result.IsApproved);
        Assert.Equal("S-1", result.Reference);
        Assert.NotNull(result.TransactionId);
        Assert.Equal(PaymentOperation.Sale, result.Operation);
        Assert.Equal(Money.FromLira(125.50m), result.Amount);
        Assert.NotNull(result.AuthCode);
        Assert.NotNull(result.CompletedAt);
        Assert.Null(result.ErrorCode);
        Assert.Null(result.ErrorMessage);
        // TechPOS'un EcrStatus sırası: kart bekleniyor → kart okundu → bankaya bağlanılıyor.
        Assert.Equal([PaymentStage.CardWaiting, PaymentStage.CardRead, PaymentStage.Online], stages);
        Assert.Equal(SaleType.Installment, result.SaleType);
        Assert.Equal(3, result.Installment);
        // Varsayılan PrintOwner 1: fişi cihaz basar, fiş metni gelmez.
        Assert.True(result.Printed);
        Assert.Null(result.SlipText);
    }

    [Fact]
    public async Task Customer_slip_text_comes_only_when_the_integrator_prints()
    {
        var (_, port) = await StartAsync(new SimulatorOptions { PrintOwner = 2 });
        await using var client = await ConnectedClient(port: port);

        var result = await client.SaleAsync(new SaleRequest("S-SLIP", Money.FromLira(45.50m)), cancellationToken: Token);
        var unknown = await client.SaleAsync(new SaleRequest("S-SLIP-U", Money.FromKurus(1054)), cancellationToken: Token);

        Assert.False(result.Printed);
        Assert.True(result.HasSlipText);
        // Düz metin satırları: biçim bilgisi ve logo satırı atılır, sağdaki boşluk kırpılır.
        Assert.Contains(result.SlipText!, line => line.Contains("MÜŞTERİ NÜSHASI"));
        Assert.DoesNotContain(result.SlipText!, line => line.Contains("lines") || line.Contains("logo.bmp") || line.EndsWith(' '));
        // TechPOS'a ulaşmayan işlemde fiş yoktur.
        Assert.Null(unknown.SlipText);
    }

    [Theory]
    [InlineData(51, PaymentStatus.Declined, "51")]
    [InlineData(52, PaymentStatus.Timeout, "TIMEOUT")]
    [InlineData(53, PaymentStatus.Cancelled, "CANCELLED")]
    [InlineData(54, PaymentStatus.Unknown, AskErrorCodes.ResultUnknown)]
    public async Task Not_approved_outcomes_are_results_not_exceptions(long kurus, PaymentStatus expected, string code)
    {
        await using var client = await ConnectedClient();

        var result = await client.SaleAsync(new SaleRequest($"S-{kurus}", Money.FromKurus(1000 + kurus)), cancellationToken: Token);

        Assert.Equal(expected, result.Status);
        Assert.False(result.IsApproved);
        Assert.Equal(code, result.ErrorCode);
        Assert.False(string.IsNullOrEmpty(result.ErrorMessage));
        Assert.Null(result.AuthCode);
    }

    [Fact]
    public async Task Same_reference_returns_the_first_result_without_charging_again()
    {
        await using var client = await ConnectedClient();
        var request = new SaleRequest("S-REPEAT", Money.FromLira(10)) { Description = "ilk" };

        var first = await client.SaleAsync(request, cancellationToken: Token);
        // Açıklama ve Metadata farkı aynı istek sayılır; para birimi dört haneye tamamlanarak karşılaştırılır.
        var second = await client.SaleAsync(
            request with { Description = "ikinci", Metadata = new JsonObject { ["Kasa"] = 2 }, Amount = new Money(1000, "0949") },
            cancellationToken: Token);

        Assert.Equal(first.TransactionId, second.TransactionId);
        Assert.Equal(first.AuthCode, second.AuthCode);
        Assert.Equal("949", second.Amount.CurrencyCode); // İlk istekteki yazım döner.
    }

    [Fact]
    public async Task Reusing_a_reference_with_different_content_is_a_duplicate_reference()
    {
        await using var client = await ConnectedClient();
        await client.SaleAsync(new SaleRequest("S-DUP", Money.FromLira(10)) { Installment = 3 }, cancellationToken: Token);

        var amount = await Assert.ThrowsAsync<AskErrorException>(
            () => client.SaleAsync(new SaleRequest("S-DUP", Money.FromLira(20)) { Installment = 3 }, cancellationToken: Token));
        // 0.2.0: taksit farkı da başka içerik sayılır.
        var installment = await Assert.ThrowsAsync<AskErrorException>(
            () => client.SaleAsync(new SaleRequest("S-DUP", Money.FromLira(10)) { Installment = 6 }, cancellationToken: Token));

        Assert.Equal(AskErrorCodes.DuplicateReference, amount.Code);
        Assert.Equal(AskErrorCodes.DuplicateReference, installment.Code);
    }

    [Fact]
    public async Task Invalid_amount_is_refused_by_the_device()
    {
        await using var client = await ConnectedClient();

        var error = await Assert.ThrowsAsync<AskErrorException>(
            () => client.SaleAsync(new SaleRequest("S-ZERO", Money.FromKurus(0)), cancellationToken: Token));

        Assert.Equal(AskErrorCodes.InvalidRequest, error.Code);
    }

    [Fact]
    public async Task Description_metadata_and_timeout_limits_are_checked_before_sending()
    {
        await using var client = await ConnectedClient();
        var sent = new List<string>();
        client.MessageLogged += (_, m) => { if (m.Direction == WireDirection.Sent) sent.Add(m.Json); };

        var longText = new SaleRequest("S-LIM-1", Money.FromLira(10)) { Description = new string('a', 121) };
        var bigMetadata = new SaleRequest("S-LIM-2", Money.FromLira(10)) { Metadata = new JsonObject { ["Not"] = new string('ş', 1100) } };
        var zeroTimeout = new SaleRequest("S-LIM-3", Money.FromLira(10)) { Timeout = TimeSpan.Zero };

        await Assert.ThrowsAsync<ArgumentException>(() => client.SaleAsync(longText, cancellationToken: Token));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SaleAsync(bigMetadata, cancellationToken: Token));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => client.SaleAsync(zeroTimeout, cancellationToken: Token));
        Assert.DoesNotContain(sent, json => json.Contains("S-LIM"));

        // Sınırdaki değerler geçer; Timeout tam saniye olarak gider.
        var ok = await client.SaleAsync(new SaleRequest("S-LIM-4", Money.FromLira(10))
        {
            Description = new string('a', 120),
            Metadata = new JsonObject { ["Kasa"] = "1", ["Kasiyer"] = "Ayşe" },
            Timeout = TimeSpan.FromSeconds(29.2),
        }, cancellationToken: Token);
        Assert.True(ok.IsApproved);
        Assert.Contains(sent, json => json.Contains("S-LIM-4") && json.Contains("\"Timeout\":30"));
    }

    [Fact]
    public async Task Second_payment_while_one_is_running_gets_device_busy()
    {
        await using var client = await ConnectedClient();

        var first = client.SaleAsync(new SaleRequest("S-BUSY-1", Money.FromLira(10)), cancellationToken: Token);
        await Task.Delay(50, Token);
        var error = await Assert.ThrowsAsync<AskErrorException>(
            () => client.SaleAsync(new SaleRequest("S-BUSY-2", Money.FromLira(10)), cancellationToken: Token));
        var status = await client.GetStatusAsync(Token); // Ödeme sürerken de yanıtlanır.

        Assert.Equal(AskErrorCodes.DeviceBusy, error.Code);
        // Kendi yürüttüğü iş Available'ı düşürmez; yeni ödeme CanSell ile anlaşılır.
        Assert.True(status.Busy);
        Assert.True(status.Available);
        Assert.False(status.CanSell);
        Assert.Equal(DeviceMode.Busy, status.Mode);
        Assert.True((await first).IsApproved);
    }

    [Fact]
    public async Task Void_cancels_an_approved_sale_and_its_amount_is_zero()
    {
        await using var client = await ConnectedClient();
        await client.SaleAsync(new SaleRequest("S-V", Money.FromLira(40)), cancellationToken: Token);

        var result = await client.VoidAsync(new VoidRequest("V-1", OriginalReference: "S-V"), cancellationToken: Token);

        Assert.True(result.IsApproved);
        Assert.Equal(PaymentOperation.Void, result.Operation);
        Assert.Equal(0, result.Amount.MinorUnits); // İptal edilen tutar asıl işlemin sonucundadır.
    }

    [Fact]
    public async Task Void_of_unknown_sale_is_refused()
    {
        await using var client = await ConnectedClient();

        var error = await Assert.ThrowsAsync<AskErrorException>(
            () => client.VoidAsync(new VoidRequest("V-2", OriginalReference: "YOK"), cancellationToken: Token));

        Assert.Equal(AskErrorCodes.OriginalNotFound, error.Code);
    }

    [Fact]
    public async Task Partial_refund_of_a_sale()
    {
        await using var client = await ConnectedClient();
        await client.SaleAsync(new SaleRequest("S-R", Money.FromLira(100)), cancellationToken: Token);

        var result = await client.RefundAsync(
            new RefundRequest("R-1", Money.FromLira(30)) { OriginalReference = "S-R" }, cancellationToken: Token);

        Assert.True(result.IsApproved);
        Assert.Equal(PaymentOperation.Refund, result.Operation);
        Assert.Equal(Money.FromLira(30), result.Amount);
    }

    // ------------------------------------------------------------------ Sonuç sorgusu, kesinti ve kurtarma

    [Fact]
    public async Task Unknown_reference_is_not_found()
    {
        await using var client = await ConnectedClient();

        var error = await Assert.ThrowsAsync<AskErrorException>(() => client.GetResultAsync("YOK", Token));
        var waited = await Assert.ThrowsAsync<AskErrorException>(() => client.GetResultAsync("YOK", TimeSpan.FromSeconds(1), Token));

        Assert.Equal(AskErrorCodes.NotFound, error.Code);
        Assert.Equal(AskErrorCodes.NotFound, waited.Code);
    }

    [Fact]
    public async Task Result_query_waits_reports_pending_or_in_progress()
    {
        var (_, port) = await StartAsync(new SimulatorOptions { CardDelay = TimeSpan.FromMilliseconds(800) });
        await using var client = await ConnectedClient(port: port);

        var payment = client.SaleAsync(new SaleRequest("S-WAIT", Money.FromLira(10)), cancellationToken: Token);
        await Task.Delay(100, Token);

        var inProgress = await Assert.ThrowsAsync<AskErrorException>(() => client.GetResultAsync("S-WAIT", Token));
        var pending = await client.GetResultAsync("S-WAIT", TimeSpan.Zero, Token);
        var final = await client.GetResultAsync("S-WAIT", TimeSpan.FromSeconds(10), Token);

        Assert.Equal(AskErrorCodes.InProgress, inProgress.Code);
        // Süre doldu: PENDING sonuç değildir; onay, zaman ve hata alanları boş, fiş basılmadı.
        Assert.True(pending.IsPending);
        Assert.Equal(PaymentStatus.Pending, pending.Status);
        Assert.Equal("S-WAIT", pending.Reference);
        Assert.Null(pending.AuthCode);
        Assert.Null(pending.CompletedAt);
        Assert.Null(pending.ErrorCode);
        Assert.False(pending.Printed);
        // Beklemeli sorgu işlemin bitişine bağlanır, kesin sonucu döner.
        Assert.True(final.IsApproved);
        Assert.Equal((await payment).TransactionId, final.TransactionId);
    }

    [Fact]
    public async Task Result_wait_outside_0_to_30_seconds_is_refused_by_the_library()
    {
        await using var client = await ConnectedClient();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetResultAsync("X", TimeSpan.FromSeconds(31), Token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetResultAsync("X", TimeSpan.FromSeconds(-1), Token));
    }

    [Fact]
    public async Task Interrupted_payment_is_recovered_by_reference()
    {
        await using var client = await ConnectedClient(new AskClientOptions { RecoveryPollInterval = TimeSpan.FromMilliseconds(50) });
        var cardWaiting = new TaskCompletionSource();

        var payment = client.SaleAsync(
            new SaleRequest("S-CUT", Money.FromLira(75)),
            new SynchronousProgress<PaymentStage>(_ => cardWaiting.TrySetResult()),
            Token);
        await cardWaiting.Task.WaitAsync(TimeSpan.FromSeconds(5), Token);
        _simulator.DropClient(); // Kablo, kart okutulurken çekildi.

        var interrupted = await Assert.ThrowsAsync<PaymentInterruptedException>(() => payment);
        var recovered = await client.RecoverPaymentAsync(interrupted.Reference, Token);

        Assert.Equal("S-CUT", recovered.Reference);
        Assert.True(recovered.IsApproved);
        Assert.Equal(AskConnectionState.Connected, client.State);
    }

    // ------------------------------------------------------------------ TechPOS satış türleri

    [Fact]
    public async Task Points_sale_and_variable_installment_use_techpos_sale_types()
    {
        await using var client = await ConnectedClient();

        var points = await client.SaleAsync(new SaleRequest("S-PTS", Money.FromLira(80)) { SaleType = SaleType.PointsSale }, cancellationToken: Token);
        var variable = await client.SaleAsync(
            new SaleRequest("S-VAR", Money.FromLira(900)) { SaleType = SaleType.VariableInstallment, Installment = 6 }, cancellationToken: Token);

        Assert.Equal(SaleType.PointsSale, points.SaleType);
        Assert.Equal(SaleType.VariableInstallment, variable.SaleType);
    }

    [Fact]
    public async Task Pre_auth_is_opened_closed_and_cancelled()
    {
        await using var client = await ConnectedClient();

        var open = await client.SaleAsync(
            new SaleRequest("PA-1", Money.FromLira(500)) { SaleType = SaleType.OpenPreAuth, AcquirerId = "0002", GuestCheck = new GuestCheck(ZNo: "12") },
            cancellationToken: Token);
        var close = await client.SaleAsync(
            new SaleRequest("PA-1-K", Money.FromLira(450)) { SaleType = SaleType.ClosePreAuth, OriginalReference = "PA-1" }, cancellationToken: Token);
        var offBatch = await client.PreAuthCancelAsync(
            new PreAuthCancelRequest("PA-OLD-I", Money.FromLira(300)) { ReferenceNumber = "620906167424" }, cancellationToken: Token);

        Assert.Equal(PaymentOperation.PreAuth, open.Operation);
        Assert.Equal(SaleType.OpenPreAuth, open.SaleType);
        Assert.Equal(PaymentOperation.PreAuthClose, close.Operation);
        Assert.Equal(SaleType.ClosePreAuth, close.SaleType);
        Assert.Equal(PaymentOperation.PreAuthCancel, offBatch.Operation);
        Assert.Null(offBatch.SaleType);
    }

    [Fact]
    public async Task Closing_without_a_pre_auth_reference_is_refused()
    {
        await using var client = await ConnectedClient();

        var error = await Assert.ThrowsAsync<AskErrorException>(
            () => client.SaleAsync(new SaleRequest("PA-X", Money.FromLira(10)) { SaleType = SaleType.ClosePreAuth }, cancellationToken: Token));

        Assert.Equal(AskErrorCodes.InvalidRequest, error.Code);
    }

    [Fact]
    public async Task A_transaction_not_made_through_ask_is_voided_by_its_techpos_number()
    {
        await using var client = await ConnectedClient();

        var result = await client.VoidAsync(new VoidRequest("V-RRN", OriginalReference: null) { ReferenceNumber = "000777" }, cancellationToken: Token);

        Assert.True(result.IsApproved);
        Assert.Equal(PaymentOperation.Void, result.Operation);
    }

    // ------------------------------------------------------------------ TechPOS'un ödeme dışı metotları

    [Fact]
    public async Task End_of_day_returns_totals_and_the_reference()
    {
        await using var client = await ConnectedClient();
        await client.SaleAsync(new SaleRequest("S-EOD", Money.FromLira(120)), cancellationToken: Token);

        var eod = await client.EndOfDayAsync(detailed: true, zNo: "0042", reference: "GS-1", Token);

        Assert.True(eod.Approved);
        Assert.Equal("STATUS_SUCCESS", eod.Status);
        Assert.Equal("0042", eod.ZNo);
        Assert.Equal("GS-1", eod.Reference);
        var total = Assert.Single(eod.Totals);
        Assert.Equal(Money.FromLira(120), total.PositiveAmount);
        Assert.Equal(1, total.PositiveCount);
        Assert.NotNull(eod.CompletedAt);
        Assert.Null(eod.SlipData); // PrintOwner 1: gün sonu fişini cihaz basar.
    }

    [Fact]
    public async Task End_of_day_slip_comes_only_when_the_integrator_prints()
    {
        var (_, port) = await StartAsync(new SimulatorOptions { PrintOwner = 2 });
        await using var client = await ConnectedClient(port: port);

        var eod = await client.EndOfDayAsync(cancellationToken: Token);

        Assert.Null(eod.Reference);
        Assert.Contains("GÜN SONU", eod.SlipData);
    }

    [Fact]
    public async Task End_of_day_disabled_in_tsm_is_not_allowed()
    {
        var (_, port) = await StartAsync(new SimulatorOptions { EndOfDayRemoteEnabled = false });
        await using var client = await ConnectedClient(port: port);

        var error = await Assert.ThrowsAsync<AskErrorException>(() => client.EndOfDayAsync(cancellationToken: Token));

        Assert.Equal(AskErrorCodes.OperationNotAllowed, error.Code);
    }

    [Fact]
    public async Task Check_transaction_by_reference_and_by_techpos_number_answers_with_result()
    {
        await using var client = await ConnectedClient();
        var sale = await client.SaleAsync(
            new SaleRequest("S-Q", Money.FromLira(60)) { GuestCheck = new GuestCheck(ZNo: "0042", RNo: "17") }, cancellationToken: Token);

        var byReference = await client.CheckTransactionByReferenceAsync("S-Q", cancellationToken: Token);

        Assert.Equal(PaymentStatus.Approved, byReference.Status);
        Assert.Equal("S-Q", byReference.Reference);
        Assert.Equal(sale.TransactionId, byReference.TransactionId);
        Assert.Equal(PaymentOperation.Sale, byReference.Operation);
        Assert.Equal(sale.AuthCode, byReference.AuthCode);
        Assert.Equal(Money.FromLira(60), byReference.Amount);
        Assert.False(byReference.Printed);

        var missing = await Assert.ThrowsAsync<AskErrorException>(() => client.CheckTransactionByReferenceAsync("YOK", cancellationToken: Token));
        Assert.Equal(AskErrorCodes.NotFound, missing.Code);

        // Fişten okunan numarayla: ASK'dan geçmemiş gibi, referans ve kimlik boş gelir.
        var byNumber = await client.CheckTransactionAsync("000001", Token);
        Assert.Equal(PaymentStatus.Approved, byNumber.Status);
        Assert.Null(byNumber.Reference);
        Assert.Null(byNumber.TransactionId);
        Assert.Null(byNumber.Operation);
        Assert.Null(byNumber.CompletedAt);

        var none = await client.CheckTransactionAsync("999999", Token);
        Assert.Equal(PaymentStatus.Failed, none.Status);
        Assert.NotNull(none.ErrorMessage);
    }

    [Fact]
    public async Task Bank_list_is_the_techpos_response_with_inactive_banks_marked()
    {
        await using var client = await ConnectedClient();

        var banks = await client.GetAcquirersAsync(Token);

        Assert.Equal(4, banks.Count);
        Assert.Single(banks, b => b.IsDefault);
        Assert.Equal(("0002", "Örnek Banka A", false, true), (banks[1].AcquirerId, banks[1].Name, banks[1].IsDefault, banks[1].IsActive));
        Assert.Equal(["SIM10001"], banks[1].TerminalNumbers);
        Assert.Equal("000000000777", banks[1].MerchantNo);
        Assert.False(banks[3].IsActive);
    }

    // ------------------------------------------------------------------ TechPOS yanıtı (Pos)

    [Fact]
    public async Task Payment_result_carries_the_full_techpos_response()
    {
        await using var client = await ConnectedClient();

        var sale = await client.SaleAsync(
            new SaleRequest("S-POS", Money.FromLira(120)) { GuestCheck = new GuestCheck(ZNo: "0042", RNo: "17") }, cancellationToken: Token);

        var pos = Assert.IsType<PosResponse>(sale.Pos);
        Assert.True(pos.Approved);
        Assert.Equal("STATUS_SUCCESS", pos.Status);
        Assert.Equal("00", pos.ResponseCode);
        Assert.Equal(12000, pos.Amount);
        Assert.Equal(sale.AuthCode, pos.AuthCode);
        Assert.Equal(12, pos.Rrn!.Length);
        Assert.Equal("000000******1234", pos.MaskedPan);
        Assert.Equal("SIM10001", pos.TerminalNo);
        Assert.Equal("000000000777", pos.MerchantNo);
        Assert.Equal("sale", pos.TransactionType);
        Assert.Equal(new GuestCheck("0042", "17", null), pos.GuestCheck);
        Assert.Equal(sale.TransactionId, pos.TransactionUniqueId);
        Assert.Contains("lines", pos.CustomerSlip);
        Assert.Contains("lines", pos.MerchantSlip);
        Assert.NotNull(pos.TransDateTime);

        // Saklı sonuç ve TechPOS sorgusu aynı yanıtı taşır.
        var stored = await client.GetResultAsync("S-POS", Token);
        var check = await client.CheckTransactionByReferenceAsync("S-POS", cancellationToken: Token);
        Assert.Equal(pos.Rrn, stored.Pos!.Rrn);
        Assert.Equal(pos.ProcessNumber, check.Pos!.ProcessNumber);
    }

    [Fact]
    public async Task Unknown_result_has_no_techpos_response()
    {
        await using var client = await ConnectedClient();

        var sale = await client.SaleAsync(new SaleRequest("S-UNK", Money.FromLira(10.54m)), cancellationToken: Token);

        Assert.Equal(PaymentStatus.Unknown, sale.Status);
        Assert.Null(sale.Pos);
    }

    [Fact]
    public async Task Risky_commands_run_and_return_the_techpos_response()
    {
        await using var client = await ConnectedClient();
        var sale = await client.SaleAsync(new SaleRequest("S-RISK", Money.FromLira(30)), cancellationToken: Token);

        var reprint = await client.PrintLastReceiptAsync(ReceiptCopy.Both, Token);
        var recovery = await client.PowerCutRecoveryAsync(Token);
        var menu = await client.OpenPosMenuAsync(Token);
        var batch = await client.RunCommandAsync(TerminalCommand.KeyExchange, Token);
        var info = await client.GetTerminalInfoAsync(Token);

        Assert.Equal(sale.Pos!.Rrn, reprint.Pos!.Rrn);
        Assert.True(reprint.Pos.Printed);
        Assert.Equal(sale.Pos.Rrn, recovery.Pos!.Rrn);
        Assert.Equal(("OPEN_POS_MENU", true), (menu.Command, menu.IsSuccess));
        Assert.Equal(("KEY_EXCHANGE", true, null), (batch.Command, batch.IsSuccess, batch.Pos));
        Assert.Equal(("SIM10001", "ECR", true), (info.TerminalNo, info.Mode, info.SetupComplete));
    }

    [Fact]
    public async Task Receipt_reprint_answers_with_command_result()
    {
        await using var client = await ConnectedClient();

        var nothing = await client.PrintLastReceiptAsync(ReceiptCopy.Both, Token);
        await client.SaleAsync(new SaleRequest("S-PR", Money.FromLira(25)), cancellationToken: Token);
        var reprint = await client.PrintLastReceiptAsync(ReceiptCopy.Customer, Token);

        Assert.Equal(PosResultCode.Error, nothing.ResultCode);
        Assert.False(nothing.Printed);
        Assert.Equal("PRINT_LAST_RECEIPT", reprint.Command);
        Assert.True(reprint.IsSuccess);
        Assert.True(reprint.Printed);
    }

    [Fact]
    public async Task Full_license_reports_every_catalog_operation()
    {
        await using var client = await ConnectedClient();

        // ASK kataloğu (28 işlem, 18'i ödeme), aynı sırada; TechPOS'un istemeye açmadığı yedi işlem listelenmez.
        Assert.Equal(AskOperations.All.Except(AskOperations.Unsupported), client.Device!.Operations);
        Assert.Equal(28, AskOperations.All.Distinct().Count());
        Assert.Equal(7, AskOperations.Unsupported.Count);
        Assert.All(AskOperations.Unsupported, name => Assert.False(client.Device.Supports(name)));
        Assert.True(client.Device.Supports(AskOperations.PreAuthVoid));
        Assert.True(client.Device.Supports(AskOperations.RefundWithRrn));
        // Silme komutları harici protokolden çıktı: yalnız TSM'in uzak komutu olarak cihazda çalışır.
        Assert.DoesNotContain(AskOperations.All, name => name.StartsWith("DELETE_", StringComparison.Ordinal));
        Assert.DoesNotContain(Enum.GetNames<TerminalCommand>(), name => name.StartsWith("Delete", StringComparison.Ordinal));
        Assert.All(AskOperations.Risky, name => Assert.Contains(name, AskOperations.All));
        Assert.All(Enum.GetValues<TerminalCommand>(), c => Assert.Contains(AskOperations.All, name => name.Replace("_", "").Equals(c.ToString(), StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task Terminal_command_while_a_payment_runs_gets_device_busy()
    {
        await using var client = await ConnectedClient();

        var payment = client.SaleAsync(new SaleRequest("S-LANE", Money.FromLira(10)), cancellationToken: Token);
        await Task.Delay(50, Token);
        var error = await Assert.ThrowsAsync<AskErrorException>(() => client.EndOfDayAsync(cancellationToken: Token));

        Assert.Equal(AskErrorCodes.DeviceBusy, error.Code);
        Assert.True((await payment).IsApproved);
    }

    // ------------------------------------------------------------------ Cihaz durumu ve lisans

    [Fact]
    public async Task Out_of_service_device_refuses_payments_and_terminal_commands_but_answers_status()
    {
        await using var client = await ConnectedClient();
        await client.SaleAsync(new SaleRequest("S-OOS", Money.FromLira(10)), cancellationToken: Token);
        _simulator.OutOfService = "NTP";

        var sale = await Assert.ThrowsAsync<AskErrorException>(
            () => client.SaleAsync(new SaleRequest("S-OOS-2", Money.FromLira(10)), cancellationToken: Token));
        var eod = await Assert.ThrowsAsync<AskErrorException>(() => client.EndOfDayAsync(cancellationToken: Token));
        var check = await Assert.ThrowsAsync<AskErrorException>(() => client.CheckTransactionByReferenceAsync("S-OOS", cancellationToken: Token));
        var status = await client.GetStatusAsync(Token);
        var result = await client.GetResultAsync("S-OOS", Token); // Sonuç sorgusu hizmet dışında da yanıtlanır.

        Assert.Equal(AskErrorCodes.DeviceUnavailable, sale.Code);
        Assert.Equal(AskErrorCodes.DeviceUnavailable, eod.Code);
        Assert.Equal(AskErrorCodes.DeviceUnavailable, check.Code);
        Assert.Equal(DeviceMode.OutOfService, status.Mode);
        Assert.Equal("NTP", status.OutOfServiceReason);
        Assert.False(status.CanSell);
        Assert.True(result.IsApproved);
    }

    [Fact]
    public async Task Incomplete_techpos_setup_blocks_payments_but_not_read_only_queries()
    {
        await using var client = await ConnectedClient();
        _simulator.PosSetupComplete = false;

        var sale = await Assert.ThrowsAsync<AskErrorException>(
            () => client.SaleAsync(new SaleRequest("S-SETUP", Money.FromLira(10)), cancellationToken: Token));
        var banks = await client.GetAcquirersAsync(Token);
        var status = await client.GetStatusAsync(Token);

        Assert.Equal(AskErrorCodes.DeviceUnavailable, sale.Code);
        Assert.NotEmpty(banks);
        Assert.Equal(("POS_DOWN", DeviceMode.OutOfService), (status.OutOfServiceReason, status.Mode));
    }

    [Fact]
    public async Task License_problems_can_arrive_on_any_request_and_the_session_survives()
    {
        await using var client = await ConnectedClient();
        _simulator.LicenseRefusal = AskErrorCodes.ChannelDisabled;

        var error = await Assert.ThrowsAsync<AskErrorException>(() => client.GetStatusAsync(Token));
        Assert.Equal(AskErrorCodes.ChannelDisabled, error.Code);
        Assert.True(AskErrorCodes.IsLicenseProblem(error.Code));

        // Lisans TSM'de düzelince aynı bağlantı çalışmayı sürdürür.
        _simulator.LicenseRefusal = null;
        Assert.True((await client.GetStatusAsync(Token)).CanSell);
        Assert.Equal(AskConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task License_term_and_grace_days_are_reported_in_status()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var (_, port) = await StartAsync(new SimulatorOptions { LicenseValidTo = today.AddDays(10) });
        var (_, gracePort) = await StartAsync(new SimulatorOptions { LicenseValidTo = today.AddDays(-2), LicenseGraceDays = 7 });
        var (_, expiredPort) = await StartAsync(new SimulatorOptions { LicenseValidTo = today.AddDays(-2) });
        await using var client = await ConnectedClient(port: port);
        await using var inGrace = await ConnectedClient(port: gracePort);
        await using var expired = NewClient(port: expiredPort);

        var term = (await client.GetStatusAsync(Token)).License!;
        var grace = (await inGrace.GetStatusAsync(Token)).License!;
        var refused = await Assert.ThrowsAsync<AskErrorException>(() => expired.ConnectAsync(Token));

        Assert.Equal(today.AddDays(10), term.ValidTo);
        Assert.Equal(10, term.DaysLeft);
        Assert.False(term.InGrace);
        Assert.Equal((0, true), (grace.DaysLeft, grace.InGrace));
        Assert.Equal(AskErrorCodes.LicenseExpired, refused.Code);
    }

    [Fact]
    public async Task License_key_never_appears_in_the_wire_log()
    {
        await using var client = NewClient();
        var log = new System.Collections.Concurrent.ConcurrentQueue<WireMessage>();
        client.MessageLogged += (_, message) => log.Enqueue(message);

        await client.ConnectAsync(Token);

        Assert.Contains(log, m => m.Direction == WireDirection.Sent && m.Json.Contains("\"Type\":\"HELLO\""));
        Assert.DoesNotContain(log, m => m.Json.Contains("dev-license"));
    }

    /// <summary><see cref="Progress{T}"/> raporu sonradan gönderir; testte sırayı kesin görmek için eşzamanlı sürüm.</summary>
    private sealed class SynchronousProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
