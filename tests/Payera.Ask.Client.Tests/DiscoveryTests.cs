// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Text;
using Payera.Ask.Client.Discovery;
using Payera.Ask.Client.Transport;
using Payera.Ask.Simulator;

namespace Payera.Ask.Client.Tests;

public sealed class DiscoveryTests
{
    private static readonly AskCredentials Dev = new("dev", "dev-license");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IPEndPoint Loopback(int port) => new(IPAddress.Loopback, port);

    [Fact]
    public async Task Simulator_is_found_and_the_found_address_connects()
    {
        using var stop = new CancellationTokenSource();
        var simulator = new AskSimulator(new SimulatorOptions { Port = 0, DiscoveryPort = 0 });
        var running = simulator.RunAsync(stop.Token);
        try
        {
            var socketPort = await simulator.Listening;
            var discoveryPort = await simulator.DiscoveryListening;

            var devices = await AskDiscovery.DiscoverAsync([Loopback(discoveryPort)], TimeSpan.FromSeconds(1.5), Token);

            var device = Assert.Single(devices);
            Assert.Equal("127.0.0.1", device.Host);
            Assert.Equal(socketPort, device.SocketPort);
            Assert.Equal("SIM00000001", device.Serial);
            Assert.Equal(2, device.ProtocolVersion);

            await using var client = new AskClient(new TcpTransport(device.Host, device.SocketPort), Dev);
            var info = await client.ConnectAsync(Token);
            Assert.NotNull(info);
        }
        finally
        {
            await stop.CancelAsync();
            await running;
        }
    }

    [Fact]
    public async Task Repeated_answers_from_one_device_give_one_result_and_garbage_is_ignored()
    {
        using var responder = new UdpClient(Loopback(0));
        var port = ((IPEndPoint)responder.Client.LocalEndPoint!).Port;
        var answering = Task.Run(async () =>
        {
            var replies = new[]
            {
                "not json",
                """{"Type":"HELLO_OK"}""",
                """{"Type":"ASK_HERE","SocketPort":0}""",
                """{"Type":"ASK_HERE","ProtocolVersion":2,"Serial":"123456789","Model":"DAKT-50","AskVersion":"1.0.4","SocketPort":9000}""",
            };
            // Her soruya (üç tur) bütün yanıtlar gönderilir.
            for (var round = 0; round < 3; round++)
            {
                var request = await responder.ReceiveAsync(Token);
                Assert.Equal("""{"Type":"DISCOVER"}""", Encoding.UTF8.GetString(request.Buffer));
                foreach (var reply in replies)
                {
                    await responder.SendAsync(Encoding.UTF8.GetBytes(reply), request.RemoteEndPoint, Token);
                }
            }
        }, Token);

        var devices = await AskDiscovery.DiscoverAsync([Loopback(port)], TimeSpan.FromSeconds(1.5), Token);
        await answering;

        var device = Assert.Single(devices);
        Assert.Equal(9000, device.SocketPort);
        Assert.Equal("DAKT-50", device.Model);
        Assert.Equal("1.0.4", device.AskVersion);
    }

    [Fact]
    public async Task Nobody_answering_gives_an_empty_list_within_the_timeout()
    {
        // Kimsenin dinlemediği port: Windows'ta "port kapalı" ICMP'si okuma hatasına dönüşmemeli.
        int closedPort;
        using (var probe = new UdpClient(Loopback(0)))
        {
            closedPort = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
        }
        var started = DateTime.UtcNow;

        var devices = await AskDiscovery.DiscoverAsync([Loopback(closedPort)], TimeSpan.FromSeconds(1.2), Token);

        Assert.Empty(devices);
        Assert.InRange(DateTime.UtcNow - started, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Reply_is_read_from_the_sender_address_not_the_payload()
    {
        var reply = Encoding.UTF8.GetBytes("""{"Type":"ASK_HERE","SocketPort":9100,"Serial":"","Model":123}""");

        var device = AskDiscovery.Parse(reply, IPAddress.Parse("192.168.0.141").MapToIPv6());

        Assert.NotNull(device);
        Assert.Equal("192.168.0.141", device.Host);
        Assert.Equal(9100, device.SocketPort);
        Assert.Null(device.Serial);
        Assert.Null(device.Model);
        Assert.Null(AskDiscovery.Parse([], IPAddress.Loopback));
        Assert.Null(AskDiscovery.Parse(Encoding.UTF8.GetBytes("""["ASK_HERE"]"""), IPAddress.Loopback));
    }

    [Fact]
    public void Same_serial_from_another_address_is_a_separate_entry()
    {
        var wifi = new DiscoveredDevice(IPAddress.Parse("192.168.0.141"), 9000, "123456789", "DAKT-50", "1.0.4", 2);
        var cable = wifi with { Address = IPAddress.Parse("192.168.0.142") };

        // Seri numarası doğrulanmaz; ikinci adres gerçek cihazın yerine geçemez, ayrı satır olur.
        Assert.NotEqual(AskDiscovery.KeyOf(wifi), AskDiscovery.KeyOf(cable));
        Assert.Equal(AskDiscovery.KeyOf(wifi), AskDiscovery.KeyOf(wifi with { AskVersion = "1.0.5" }));
    }

    [Fact]
    public void Small_subnet_is_swept_large_subnet_gets_only_the_broadcast()
    {
        var home = AskDiscovery.SubnetTargets(IPAddress.Parse("192.168.0.20"), IPAddress.Parse("255.255.255.0")).Select(a => a.ToString()).ToList();
        Assert.Equal("192.168.0.255", home[0]);
        Assert.Equal(1 + 253, home.Count);
        Assert.DoesNotContain("192.168.0.20", home);
        Assert.DoesNotContain("192.168.0.0", home);
        Assert.Contains("192.168.0.141", home);

        var office = AskDiscovery.SubnetTargets(IPAddress.Parse("10.20.17.5"), IPAddress.Parse("255.255.252.0")).ToList();
        Assert.Equal("10.20.19.255", office[0].ToString());
        Assert.Equal(1 + 1021, office.Count);

        var large = AskDiscovery.SubnetTargets(IPAddress.Parse("172.16.5.5"), IPAddress.Parse("255.255.0.0")).Select(a => a.ToString());
        Assert.Equal(["172.16.255.255"], large);

        Assert.Empty(AskDiscovery.SubnetTargets(IPAddress.Parse("10.0.0.1"), IPAddress.Parse("255.0.255.0")));
        Assert.Empty(AskDiscovery.SubnetTargets(IPAddress.Parse("10.0.0.1"), IPAddress.Parse("255.255.255.255")));
    }

    [Fact]
    public void Local_targets_always_include_the_general_broadcast()
    {
        var targets = AskDiscovery.LocalTargets(AskDiscovery.DefaultPort);

        Assert.Equal(new IPEndPoint(IPAddress.Broadcast, 9001), targets[0]);
        Assert.All(targets, t => Assert.Equal(9001, t.Port));
        Assert.Equal(targets.Count, targets.Select(t => t.Address.ToString()).Distinct().Count());
    }
}
