// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using Payera.Ask.Client.Transport;
using Payera.Ask.Simulator;

namespace Payera.Ask.Client.Tests;

/// <summary>
/// Bağlantı yolları: yerel REST simülatörün gerçek HTTP ucuna karşı uçtan uca, Bluetooth donanımsız sınanabilen
/// kısmıyla (port seçimi ve hata iletileri).
/// </summary>
public sealed class TransportTests : IAsyncLifetime
{
    private static readonly AskCredentials Dev = new("dev", "dev-license");

    private readonly CancellationTokenSource _stop = new();
    private Task _running = Task.CompletedTask;
    private int _restPort;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var simulator = new AskSimulator(new SimulatorOptions
        {
            Port = 0,
            RestPort = 0,
            CardDelay = TimeSpan.FromMilliseconds(100),
            HostDelay = TimeSpan.FromMilliseconds(50),
        });
        _running = simulator.RunAsync(_stop.Token);
        _restPort = await simulator.RestListening;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _running;
        _stop.Dispose();
    }

    // ------------------------------------------------------------------ Yerel REST

    [Fact]
    public async Task Rest_client_runs_the_same_flow_as_the_socket()
    {
        await using var client = new AskClient(new RestTransport("127.0.0.1", _restPort), Dev);
        var stages = new StageRecorder();

        var device = await client.ConnectAsync(Token);
        var sale = await client.SaleAsync(
            new SaleRequest("R-1", Money.FromLira(45.50m)),
            stages,
            Token);
        var status = await client.GetStatusAsync(Token);
        var stored = await client.GetResultAsync("R-1", Token);
        var voided = await client.VoidAsync(new VoidRequest("R-1-V", "R-1"), cancellationToken: Token);

        Assert.Equal("SIM00000001", device.DeviceSerial);
        Assert.Equal(AskOperations.All.Except(AskOperations.Unsupported), device.Operations);
        Assert.Equal(PaymentStatus.Approved, sale.Status);
        Assert.Equal("000000******1234", sale.Pos!.MaskedPan);
        Assert.True(status.Available);
        Assert.Equal(sale.TransactionId, stored.TransactionId);
        Assert.Equal(PaymentStatus.Approved, voided.Status);
        Assert.Equal("cancel", voided.Pos!.TransactionType);
        // REST'te ara olaylar son yanıtla birlikte gelir; yine de sonuçtan önce ve sırasıyla bildirilir.
        Assert.Equal(PaymentStage.CardWaiting, stages.Items[0]);
    }

    [Fact]
    public async Task Rest_refuses_a_wrong_license_on_connect()
    {
        await using var client = new AskClient(new RestTransport("127.0.0.1", _restPort), new AskCredentials("dev", "yanlis"));

        var error = await Assert.ThrowsAsync<AskErrorException>(() => client.ConnectAsync(Token));

        Assert.Equal(AskErrorCodes.LicenseInvalid, error.Code);
    }

    [Theory]
    [InlineData("Origin", "http://ornek.test", 403, "FORBIDDEN")]
    [InlineData("Host", "kasa.ornek.test", 403, "FORBIDDEN")]
    [InlineData("Content-Type", "text/plain", 415, "UNSUPPORTED_MEDIA_TYPE")]
    public async Task Rest_refuses_browser_requests_host_names_and_other_content_types(string header, string value, int status, string code)
    {
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{_restPort}/v1/messages")
        {
            Content = new StringContent("{\"Type\":\"PING\"}", System.Text.Encoding.UTF8, header == "Content-Type" ? value : "application/json"),
        };
        if (header != "Content-Type")
        {
            request.Headers.TryAddWithoutValidation(header, value);
        }

        using var response = await http.SendAsync(request, Token);

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Contains(code, await response.Content.ReadAsStringAsync(Token));
    }

    [Fact]
    public async Task Rest_reports_an_unreachable_device()
    {
        await using var client = new AskClient(new RestTransport("127.0.0.1", 1), Dev);

        var error = await Assert.ThrowsAsync<AskConnectionException>(() => client.ConnectAsync(Token));

        Assert.Contains("REST", error.Message);
    }

    // ------------------------------------------------------------------ Wi-Fi / Ethernet

    [Fact]
    public async Task Refused_port_points_to_lan_access_not_the_network()
    {
        // Ulaşılan ama dinlenmeyen port: cihazda ASK yerel ağa kapalıyken (SocketLanEnabled) görülen durum.
        using var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        var closedPort = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var error = await Assert.ThrowsAsync<AskConnectionException>(() => new TcpTransport("127.0.0.1", closedPort).OpenAsync(Token));

        Assert.Contains("SocketLanEnabled", error.Message);
        Assert.Contains("USB", error.Message);
    }

    [Fact]
    public async Task Silent_port_says_the_device_did_not_answer_authentication()
    {
        // Bağlantıyı kabul eden ama hiç yanıt vermeyen port (ASK'ya ait olmayan bir hizmet ya da takılmış bir ASK).
        using var silent = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        silent.Start();
        var port = ((System.Net.IPEndPoint)silent.LocalEndpoint).Port;
        var accept = silent.AcceptTcpClientAsync(Token);
        await using var client = new AskClient(new TcpTransport("127.0.0.1", port), Dev,
            new AskClientOptions { ConnectTimeout = TimeSpan.FromSeconds(1) });

        var error = await Assert.ThrowsAsync<AskConnectionException>(() => client.ConnectAsync(Token));

        Assert.Contains("kimlik doğrulamaya yanıt vermedi", error.Message);
        Assert.Equal(AskConnectionState.Disconnected, client.State);
        (await accept).Dispose();
    }

    // ------------------------------------------------------------------ Bluetooth

    [Fact]
    public async Task Bluetooth_without_a_port_explains_what_to_choose()
    {
        var error = await Assert.ThrowsAsync<AskConnectionException>(() => new BluetoothTransport(" ").OpenAsync(Token));

        Assert.Contains("seri port", error.Message);
    }

    [Fact]
    public async Task Bluetooth_with_a_missing_port_fails_with_a_connection_error()
    {
        var transport = new BluetoothTransport(OperatingSystem.IsWindows() ? "COM249" : "/dev/cu.payera-yok");

        var error = await Assert.ThrowsAsync<AskConnectionException>(() => transport.OpenAsync(Token));

        Assert.Contains("eşleşmiş", error.Message);
        Assert.Equal(transport.Description, "Bluetooth " + (OperatingSystem.IsWindows() ? "COM249" : "/dev/cu.payera-yok"));
    }

    [Fact]
    public void Bluetooth_lists_ports_without_failing()
    {
        var ports = BluetoothTransport.ListPorts();

        Assert.Equal(ports.Distinct(StringComparer.OrdinalIgnoreCase).Count(), ports.Count);
    }

    /// <summary>
    /// Aşamaları geldiği anda, aynı iş parçacığında kaydeder. Progress&lt;T&gt; bildirimi iş parçacığı havuzuna bıraktığı
    /// için sonuç döndüğünde aşamalar henüz kaydedilmemiş olabilir.
    /// </summary>
    private sealed class StageRecorder : IProgress<PaymentStage>
    {
        private readonly List<PaymentStage> _items = [];

        public IReadOnlyList<PaymentStage> Items
        {
            get { lock (_items) return [.. _items]; }
        }

        public void Report(PaymentStage value)
        {
            lock (_items) _items.Add(value);
        }
    }
}
