// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Payera.Ask.Client.Transport;
using Payera.Ask.Simulator;

namespace Payera.Ask.Client.Tests;

/// <summary>Kod incelemesinde bulunan hataların testleri: her biri bir daha geri gelmesin diye.</summary>
public sealed class RobustnessTests : IAsyncLifetime
{
    private static readonly AskCredentials Dev = new("dev", "dev-license");
    private readonly CancellationTokenSource _stop = new();
    private AskSimulator _simulator = null!;
    private Task _running = Task.CompletedTask;
    private int _port;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _simulator = new AskSimulator(new SimulatorOptions
        {
            Port = 0,
            CardDelay = TimeSpan.FromMilliseconds(20),
            HostDelay = TimeSpan.FromMilliseconds(20),
        });
        _running = _simulator.RunAsync(_stop.Token);
        _port = await _simulator.Listening;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _running;
        _stop.Dispose();
    }

    private async Task<AskClient> Connected()
    {
        var client = new AskClient(new TcpTransport("127.0.0.1", _port), Dev);
        await client.ConnectAsync(Token);
        return client;
    }

    [Fact]
    public async Task Undefined_sale_type_is_rejected_instead_of_becoming_a_cash_sale()
    {
        await using var client = await Connected();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => client.SaleAsync(new SaleRequest("S-X", Money.FromLira(10)) { SaleType = (SaleType)9 }, cancellationToken: Token));
    }

    [Fact]
    public async Task Void_drops_the_sale_from_end_of_day_and_totals_reset_per_batch()
    {
        await using var client = await Connected();
        await client.SaleAsync(new SaleRequest("S-1", Money.FromLira(100)), cancellationToken: Token);
        await client.VoidAsync(new VoidRequest("V-1", "S-1"), cancellationToken: Token);
        await client.SaleAsync(new SaleRequest("S-2", Money.FromLira(50)), cancellationToken: Token);
        await client.RefundAsync(new RefundRequest("R-1", Money.FromLira(20)) { OriginalReference = "S-2" }, cancellationToken: Token);

        var first = Assert.Single((await client.EndOfDayAsync(cancellationToken: Token)).Totals);
        var second = Assert.Single((await client.EndOfDayAsync(cancellationToken: Token)).Totals);

        Assert.Equal((Money.FromLira(50), 1), (first.PositiveAmount, first.PositiveCount));
        Assert.Equal((Money.FromLira(20), 1), (first.NegativeAmount, first.NegativeCount));
        Assert.Equal(0, second.PositiveCount + second.NegativeCount);
    }

    [Fact]
    public async Task Device_reports_only_licensed_operations_and_refuses_the_rest()
    {
        // Eski ASK (yalnızca satış, iptal, iade) gibi davranan cihaz.
        var old = new AskSimulator(new SimulatorOptions
        {
            Port = 0,
            CardDelay = TimeSpan.Zero,
            HostDelay = TimeSpan.Zero,
            Operations = ["SALE", "VOID", "REFUND"],
        });
        using var stop = new CancellationTokenSource();
        var running = old.RunAsync(stop.Token);
        await using var client = new AskClient(new TcpTransport("127.0.0.1", await old.Listening), Dev);

        var device = await client.ConnectAsync(Token);

        Assert.True(device.Supports("SALE"));
        Assert.False(device.Supports("END_OF_DAY"));
        var refused = await Assert.ThrowsAsync<AskErrorException>(() => client.EndOfDayAsync(cancellationToken: Token));
        Assert.Equal(AskErrorCodes.OperationNotAllowed, refused.Code);
        var preAuth = await Assert.ThrowsAsync<AskErrorException>(() => client.SaleAsync(
            new SaleRequest("P-1", Money.FromLira(10)) { SaleType = SaleType.OpenPreAuth }, cancellationToken: Token));
        Assert.Equal(AskErrorCodes.OperationNotAllowed, preAuth.Code);

        await stop.CancelAsync();
        await running;
    }

    // ------------------------------------------------------------------ Okunamayan yanıt

    [Fact]
    public async Task Unreadable_reply_fails_the_request_at_once_instead_of_waiting_for_the_timeout()
    {
        await using var device = new BrokenDevice();
        await using var client = new AskClient(new TcpTransport("127.0.0.1", device.Port), Dev);
        await client.ConnectAsync(Token);

        var started = DateTime.UtcNow;
        await Assert.ThrowsAsync<AskProtocolException>(() => client.GetStatusAsync(Token));

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Unreadable_payment_result_is_an_interruption_so_the_cashier_recovers_instead_of_charging_again()
    {
        await using var device = new BrokenDevice();
        await using var client = new AskClient(new TcpTransport("127.0.0.1", device.Port), Dev);
        await client.ConnectAsync(Token);

        var error = await Assert.ThrowsAsync<PaymentInterruptedException>(
            () => client.SaleAsync(new SaleRequest("S-BOZUK", Money.FromLira(10)), cancellationToken: Token));

        Assert.Equal("S-BOZUK", error.Reference);
        Assert.IsType<AskProtocolException>(error.InnerException);
    }

    // ------------------------------------------------------------------ Sonucu belirsiz hata

    [Theory]
    [InlineData("INTERNAL_ERROR")]
    [InlineData("TIMEOUT")]
    public async Task Uncertain_error_during_payment_is_an_interruption_not_a_refusal(string code)
    {
        // ASK ödeme sürerken beklenmeyen hata alırsa ERROR INTERNAL_ERROR döner ("sonucu RESULT ile sorun"); REST 504
        // TIMEOUT da aynı anlamdadır. "Çekim yok" denirse kasiyer yeniden çeker: çift çekim.
        await using var device = new BrokenDevice(id => $$"""{"Type":"ERROR","MessageId":"{{id}}","Code":"{{code}}","Message":"İstek işlenemedi"}""");
        await using var client = new AskClient(new TcpTransport("127.0.0.1", device.Port), Dev);
        await client.ConnectAsync(Token);

        var error = await Assert.ThrowsAsync<PaymentInterruptedException>(
            () => client.SaleAsync(new SaleRequest("S-BELIRSIZ", Money.FromLira(10)), cancellationToken: Token));

        Assert.Equal("S-BELIRSIZ", error.Reference);
        Assert.Equal(code, Assert.IsType<AskErrorException>(error.InnerException).Code);
    }

    [Fact]
    public async Task Ordinary_refusal_during_payment_stays_a_refusal()
    {
        await using var device = new BrokenDevice(id => $$"""{"Type":"ERROR","MessageId":"{{id}}","Code":"DEVICE_BUSY","Message":"Meşgul"}""");
        await using var client = new AskClient(new TcpTransport("127.0.0.1", device.Port), Dev);
        await client.ConnectAsync(Token);

        var error = await Assert.ThrowsAsync<AskErrorException>(
            () => client.SaleAsync(new SaleRequest("S-MESGUL", Money.FromLira(10)), cancellationToken: Token));

        Assert.Equal(AskErrorCodes.DeviceBusy, error.Code);
    }

    /// <summary>
    /// HELLO'ya doğru yanıt veren, sonraki her isteğe verilen yanıtı (varsayılan: aynı MessageId ile okunamayan yanıt)
    /// dönen sahte cihaz.
    /// </summary>
    private sealed class BrokenDevice : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _serving;
        private readonly Func<string?, string> _reply;

        public BrokenDevice(Func<string?, string>? reply = null)
        {
            // "Busy" ve "Amount" yanlış türde: istemci bu yanıtı okuyamaz.
            _reply = reply ?? (id => $$"""{"Type":"RESULT","MessageId":"{{id}}","Busy":"evet","Amount":"on lira"}""");
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _serving = ServeAsync();
        }

        public int Port { get; }

        private async Task ServeAsync()
        {
            try
            {
                using var socket = await _listener.AcceptSocketAsync(_stop.Token);
                await using var stream = new NetworkStream(socket);
                while (await FrameCodec.ReadAsync(stream, _stop.Token) is { } frame)
                {
                    var request = JsonNode.Parse(frame)!;
                    var id = (string?)request["MessageId"];
                    var reply = (string?)request["Type"] == "HELLO"
                        ? $$"""{"Type":"HELLO_OK","MessageId":"{{id}}","ProtocolVersion":2,"Operations":[]}"""
                        : _reply(id);
                    await FrameCodec.WriteAsync(stream, Encoding.UTF8.GetBytes(reply), _stop.Token);
                }
            }
            catch (Exception error) when (error is OperationCanceledException or IOException or SocketException)
            {
                // Test bitti.
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            _listener.Stop();
            await _serving;
            _stop.Dispose();
        }
    }
}
