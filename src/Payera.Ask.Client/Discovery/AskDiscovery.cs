// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Payera.Ask.Client.Discovery;

/// <summary>Yerel ağda bulunan, ASK'sı Wi-Fi/Ethernet bağlantısına açık bir cihaz.</summary>
/// <param name="Address">Cihazın IP adresi (yanıtın geldiği adres). <see cref="Transport.TcpTransport"/>'a verilir.</param>
/// <param name="SocketPort">ASK'nın dinlediği TCP portu (TSM <c>SocketPort</c>).</param>
/// <param name="Serial">Cihazın seri numarası; ASK henüz bilmiyorsa boş.</param>
/// <param name="Model">Cihaz modeli, ör. <c>DAKT-50</c>.</param>
/// <param name="AskVersion">Cihazdaki ASK sürümü.</param>
/// <param name="ProtocolVersion">ASK'nın konuştuğu mesaj protokolü sürümü.</param>
public sealed record DiscoveredDevice(
    IPAddress Address,
    int SocketPort,
    string? Serial,
    string? Model,
    string? AskVersion,
    int ProtocolVersion)
{
    /// <summary>Cihazın IP adresi metin olarak.</summary>
    public string Host => Address.ToString();
}

/// <summary>
/// Aynı yerel ağdaki ASK'lı cihazları IP adresi yazmadan bulur (ASK 1.0.4 ve sonrası).
/// </summary>
/// <remarks>
/// <para>
/// Bilgisayar ağa UDP <see cref="DefaultPort"/> üzerinden <c>{"Type":"DISCOVER"}</c> sorusu gönderir: her ağ
/// kartının alt ağ yayın adresine, genel yayın adresine ve küçük ağlarda (/22 ve daha küçük) alt ağdaki her adrese
/// tek tek. Bazı Wi-Fi erişim noktaları ve cihazlar yayın paketini iletmez; tek tek sormak bu durumda da bulur.
/// Soru birkaç kez tekrarlanır, cihaz başına tek sonuç döner.
/// </para>
/// <para>
/// Yalnızca TSM'de <c>SocketLanEnabled = true</c> olan ve bilgisayarla aynı alt ağdaki cihazlar yanıt verir. Bulmak
/// bağlanma izni değildir: bağlantı yine lisansla <see cref="AskClient.ConnectAsync"/> ile kurulur. Cihaz bulunamazsa
/// IP adresini cihazın servis menüsünden okuyup elle girin (ASK 1.0.4 öncesi sürümler yanıt vermez; ağdaki
/// güvenlik duvarı UDP <see cref="DefaultPort"/>'u engelliyor olabilir).
/// </para>
/// </remarks>
public static class AskDiscovery
{
    /// <summary>ASK'nın bulma sorularını dinlediği UDP portu. TSM parametresiyle değişmez.</summary>
    public const int DefaultPort = 9001;

    /// <summary>Tek tek sorulan en büyük alt ağ: /22 (1022 adres).</summary>
    internal const int MinSweepPrefix = 22;

    private static readonly byte[] Request = Encoding.UTF8.GetBytes("""{"Type":"DISCOVER"}""");

    /// <summary>Yanıtların beklendiği süre içinde soru bu anlarda yeniden gönderilir (ms).</summary>
    private static readonly int[] Rounds = [0, 400, 1000];

    private const int MaxDevices = 256;

    /// <summary>
    /// Yerel ağdaki cihazları arar. <paramref name="timeout"/> boyunca (varsayılan 2,5 saniye) gelen yanıtları toplar.
    /// Hiç cihaz yoksa boş liste döner; hata fırlatmaz (ağ kartı yoksa da boş döner).
    /// </summary>
    public static Task<IReadOnlyList<DiscoveredDevice>> DiscoverAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        DiscoverAsync(LocalTargets(DefaultPort), timeout ?? TimeSpan.FromSeconds(2.5), cancellationToken);

    /// <summary>Verilen adreslere sorar. Testler geri döngü adresiyle çağırır.</summary>
    internal static async Task<IReadOnlyList<DiscoveredDevice>> DiscoverAsync(
        IReadOnlyList<IPEndPoint> targets, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, DiscoveredDevice>(StringComparer.Ordinal);
        if (targets.Count == 0)
        {
            return [];
        }

        UdpClient socket;
        try
        {
            socket = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        }
        catch (SocketException)
        {
            return []; // Ağ yok ya da soket açılamıyor.
        }
        using var udp = socket;
        IgnoreUnreachableReplies(udp.Client);

        using var window = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        window.CancelAfter(timeout);
        // ReceiveAsync eski çerçevede iptal almaz; süre dolunca soket kapatılır ve bekleyen okuma biter.
        using var closeOnEnd = window.Token.Register(udp.Close);

        var sender = SendRoundsAsync(udp, targets, window.Token);
        try
        {
            while (!window.IsCancellationRequested)
            {
                UdpReceiveResult received;
                try
                {
                    received = await udp.ReceiveAsync().ConfigureAwait(false);
                }
                catch (SocketException) when (!window.IsCancellationRequested)
                {
                    // Windows bir önceki gönderime gelen "port kapalı" ICMP'sini okuma hatası olarak bildirebilir.
                    continue;
                }
                catch (Exception error) when (error is ObjectDisposedException or SocketException)
                {
                    break;
                }
                if (Parse(received.Buffer, received.RemoteEndPoint.Address) is { } device)
                {
                    // Aynı adresten gelen tekrar tek satırdır. Aynı seri numarası başka adresten gelirse ayrı satır kalır:
                    // seri numarası herkese açıktır, başka bir bilgisayar kendini o cihaz gibi tanıtabilir.
                    var key = KeyOf(device);
                    if (found.Count < MaxDevices && !found.ContainsKey(key))
                    {
                        found[key] = device;
                    }
                }
            }
        }
        finally
        {
            await sender.ConfigureAwait(false);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return found.Values.OrderBy(d => d.Address.GetAddressBytes(), AddressOrder.Instance).ToList();
    }

    private static async Task SendRoundsAsync(UdpClient udp, IReadOnlyList<IPEndPoint> targets, CancellationToken cancellationToken)
    {
        var started = Environment.TickCount;
        foreach (var at in Rounds)
        {
            var wait = at - unchecked(Environment.TickCount - started);
            try
            {
                if (wait > 0)
                {
                    await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            foreach (var target in targets)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                try
                {
                    await udp.SendAsync(Request, Request.Length, target).ConfigureAwait(false);
                }
                catch (Exception error) when (error is SocketException or ObjectDisposedException or InvalidOperationException)
                {
                    // Ulaşılamayan ağ, kapanmış soket: diğer adreslerle sürer.
                }
            }
        }
    }

    /// <summary>
    /// Yanıtı okur. Biçim: <c>{"Type":"ASK_HERE","ProtocolVersion":2,"Serial":...,"Model":...,"AskVersion":...,"SocketPort":9000}</c>.
    /// Adres pakete değil, paketin geldiği yere göre alınır.
    /// </summary>
    internal static DiscoveredDevice? Parse(byte[] payload, IPAddress from)
    {
        if (payload.Length is 0 or > 2048)
        {
            return null;
        }
        try
        {
            using var json = JsonDocument.Parse(payload);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("Type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != "ASK_HERE"
                || !root.TryGetProperty("SocketPort", out var portElement) || !portElement.TryGetInt32(out var port) || port is < 1 or > 65535)
            {
                return null;
            }
            var protocol = root.TryGetProperty("ProtocolVersion", out var version) && version.TryGetInt32(out var v) ? v : 0;
            var address = from.IsIPv4MappedToIPv6 ? from.MapToIPv4() : from;
            return new DiscoveredDevice(address, port, Text(root, "Serial"), Text(root, "Model"), Text(root, "AskVersion"), protocol);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Bir yanıtı tanıyan anahtar: adres ve port. Seri numarası doğrulanmadığı için anahtar değildir.</summary>
    internal static string KeyOf(DiscoveredDevice device) => $"{device.Host}:{device.SocketPort}";

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= 64 } text
            ? text
            : null;

    /// <summary>
    /// Bu bilgisayarın ağ kartlarına göre sorulacak adresler: genel yayın, her IPv4 alt ağının yayın adresi ve küçük
    /// alt ağlarda (/22 ve daha küçük) her adres. Kapalı, geri döngü, tünel ve PPP (VPN) arayüzleri atlanır.
    /// </summary>
    internal static IReadOnlyList<IPEndPoint> LocalTargets(int port)
    {
        var targets = new List<IPEndPoint> { new(IPAddress.Broadcast, port) };
        var seen = new HashSet<string>(StringComparer.Ordinal) { IPAddress.Broadcast.ToString() };
        NetworkInterface[] interfaces;
        try
        {
            interfaces = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch (NetworkInformationException)
        {
            return targets;
        }
        foreach (var network in interfaces)
        {
            if (network.OperationalStatus != OperationalStatus.Up
                || network.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp)
            {
                continue;
            }
            IPInterfaceProperties properties;
            try
            {
                properties = network.GetIPProperties();
            }
            catch (NetworkInformationException)
            {
                continue;
            }
            foreach (var unicast in properties.UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || unicast.IPv4Mask is null)
                {
                    continue;
                }
                foreach (var address in SubnetTargets(unicast.Address, unicast.IPv4Mask))
                {
                    if (seen.Add(address.ToString()))
                    {
                        targets.Add(new IPEndPoint(address, port));
                    }
                }
            }
        }
        return targets;
    }

    /// <summary>
    /// Bir IPv4 adresinin alt ağında sorulacak adresler: önce yayın adresi, alt ağ /22 ya da daha küçükse ağ ve yayın
    /// adresi dışındaki her adres (bilgisayarın kendisi hariç). Geçersiz maskede boş.
    /// </summary>
    internal static IEnumerable<IPAddress> SubnetTargets(IPAddress local, IPAddress mask)
    {
        var self = ToUInt(local);
        var bits = ToUInt(mask);
        var prefix = PrefixLength(bits);
        if (prefix is < 8 or > 30)
        {
            yield break;
        }
        var network = self & bits;
        var broadcast = network | ~bits;
        yield return FromUInt(broadcast);
        if (prefix < MinSweepPrefix)
        {
            yield break;
        }
        for (var host = network + 1; host < broadcast; host++)
        {
            if (host != self)
            {
                yield return FromUInt(host);
            }
        }
    }

    /// <summary>Maskenin önek uzunluğu; maske ardışık birlerden oluşmuyorsa -1.</summary>
    private static int PrefixLength(uint mask)
    {
        var prefix = 0;
        while (prefix < 32 && (mask & (0x8000_0000u >> prefix)) != 0)
        {
            prefix++;
        }
        return prefix < 32 && (mask << prefix) != 0 ? -1 : prefix;
    }

    private static uint ToUInt(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
    }

    private static IPAddress FromUInt(uint value) =>
        new(new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value });

    /// <summary>
    /// Windows'ta UDP soketi, gönderilen bir pakete gelen "port kapalı" ICMP yanıtıyla sonraki okumada hata verir
    /// (WSAECONNRESET) ve okuma döngüsü bozulur. Alt ağdaki her adrese sorulduğunda bu çok olur; kapatılır.
    /// </summary>
    private static void IgnoreUnreachableReplies(Socket socket)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }
        const int SioUdpConnReset = unchecked((int)0x9800000C);
        try
        {
            socket.IOControl(SioUdpConnReset, [0, 0, 0, 0], null);
        }
        catch (SocketException)
        {
            // Desteklenmiyorsa okuma döngüsü hatayı yine atlar.
        }
    }

    private sealed class AddressOrder : IComparer<byte[]>
    {
        public static readonly AddressOrder Instance = new();

        public int Compare(byte[]? x, byte[]? y)
        {
            if (x is null || y is null)
            {
                return Comparer<byte[]?>.Default.Compare(x, y);
            }
            for (var i = 0; i < Math.Min(x.Length, y.Length); i++)
            {
                if (x[i] != y[i])
                {
                    return x[i].CompareTo(y[i]);
                }
            }
            return x.Length.CompareTo(y.Length);
        }
    }
}
