// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Payera.Ask.Simulator;

/// <summary>Simülatör ayarları. Değerler ASK 1.0.9'un ve TSM parametrelerinin varsayılanlarıdır.</summary>
public sealed record SimulatorOptions
{
    /// <summary>Dinlenecek port. 0: sistem boş bir port seçer (testler için).</summary>
    public int Port { get; init; } = 9000;

    /// <summary>Kabul edilen lisanslar: istemci kimliği → lisans anahtarı. Cihazdaki geliştirme yapısıyla aynı varsayılan.</summary>
    public IReadOnlyDictionary<string, string> Licenses { get; init; } = new Dictionary<string, string> { ["dev"] = "dev-license" };

    /// <summary>"Kart bekleniyor" aşamasının süresi (müşterinin kartı okutması).</summary>
    public TimeSpan CardDelay { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>"Provizyon bekleniyor" aşamasının süresi (bankanın yanıtı).</summary>
    public TimeSpan HostDelay { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Bu süre boyunca veri gelmeyen bağlantı kapatılır. ASK'da 15 dakika.</summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Bu süre içinde geçerli <c>HELLO</c> göndermeyen bağlantı kapatılır. ASK'da 10 saniye.</summary>
    public TimeSpan HelloTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Lisansın işlem listesi. Verilmezse geliştirme lisansı gibi katalogdaki 28 işlemin hepsi; boş liste hiçbir işleme izin vermez. HELLO_OK'ta katalogla
    /// kesişimi döner; listede olmayan işlem <c>OPERATION_NOT_ALLOWED</c> alır. <c>RESULT</c> ve <c>STATUS</c> lisans işlemi
    /// değildir, her zaman yanıtlanır. Kısıtlı bir lisansı taklit etmek için, ör. <c>["SALE", "VOID", "REFUND"]</c>.
    /// </summary>
    public IReadOnlyList<string>? Operations { get; init; }

    /// <summary>
    /// Yerel REST kanalının portu (<c>POST /v1/messages</c>, <c>GET /v1/health</c>). null: kapalı, 0: sistem boş port
    /// seçer (testler için). ASK'da varsayılan 9200.
    /// </summary>
    public int? RestPort { get; init; }

    /// <summary>
    /// Cihaz bulma sorularının UDP portu (<c>{"Type":"DISCOVER"}</c>, ASK 1.0.4). null: kapalı, 0: sistem boş port seçer
    /// (testler için). ASK'da 9001.
    /// </summary>
    public int? DiscoveryPort { get; init; }

    /// <summary>
    /// TSM <c>PrintOwner</c>: 1 fişi cihaz basar, 2 harici uygulama basar (müşteri fişi <c>RESULT.SlipText</c>, gün sonu
    /// fişi <c>END_OF_DAY_RESULT.SlipData</c> ile döner), 3 kimse basmaz.
    /// </summary>
    public int PrintOwner { get; init; } = 1;

    /// <summary>TSM <c>EndOfDayRemoteEnabled</c>: kapalıysa <c>END_OF_DAY</c> <c>OPERATION_NOT_ALLOWED</c> alır.</summary>
    public bool EndOfDayRemoteEnabled { get; init; } = true;

    /// <summary>TSM <c>CardWaitTimeoutSec</c>: istekteki <c>Timeout</c>'un üst sınırı.</summary>
    public int CardWaitTimeoutSec { get; init; } = 60;

    /// <summary>Lisansın bitiş günü (günün sonuna kadar geçerli). Boşsa süresiz.</summary>
    public DateOnly? LicenseValidTo { get; init; }

    /// <summary>Bitiş gününden sonra isteklerin kabul edildiği tolerans günü.</summary>
    public int LicenseGraceDays { get; init; }

    /// <summary><c>STATUS.AppVersion</c>: taklit edilen ASK sürümü.</summary>
    public string AppVersion { get; init; } = "1.0.9";

    /// <summary>Konsola yazılan olaylar.</summary>
    public Action<string> Log { get; init; } = _ => { };
}

/// <summary>
/// Ara Satış Katmanı'nın (ASK 1.0.9, protokol sürümü 2) davranışını taklit eden TCP ve yerel REST sunucusu. Mesajların biçimi,
/// kontrol sırası ve hata kodları ASK'daki <c>MessageSession</c>, <c>SaleService</c> ve <c>TerminalService</c> ile aynıdır.
/// </summary>
/// <remarks>
/// Sonuç, tutarın kuruş hanesine göre belirlenir; böylece her sonucu cihaz olmadan deneyebilirsiniz:
/// <code>
///   ,51 → DECLINED (banka reddi, kod 51)
///   ,52 → TIMEOUT  (kart okutulmadı)
///   ,53 → CANCELLED (müşteri vazgeçti)
///   ,54 → UNKNOWN  (sonuç belirsiz)
///   diğer → APPROVED
/// </code>
/// Cihazın durumu (hizmet dışı, kilit, TechPOS, lisans) çalışırken <see cref="OutOfService"/>, <see cref="SecurityLock"/>,
/// <see cref="PosConnected"/>, <see cref="PosSetupComplete"/> ve <see cref="LicenseRefusal"/> ile değiştirilebilir.
/// </remarks>
public sealed class AskSimulator(SimulatorOptions options)
{
    /// <summary>Yanıtların biçimi. Sürüm 1 isteyen istemci de kabul edilir ama yanıtlar sürüm 2 biçimindedir.</summary>
    private const int ProtocolVersion = 2;
    private const int MaxFrameBytes = 64 * 1024;
    private const int MaxMessageId = 64;
    private const int MaxReference = 100;
    private const int MaxPosReference = 20;
    private const int MaxInstallment = 99;
    private const int MaxDescription = 120;
    private const int MaxMetadataBytes = 2048;
    private const int MaxErrorMessage = 200;
    private const int MaxResultWaitSec = 30;
    private const int MaxNesting = 32;
    private const int MinCardWaitSec = 10;

    /// <summary>Bir bağlantıda bu kadar lisans reddinden sonra bağlantı kapatılır (ASK LicenseAttempts).</summary>
    private const int MaxFailedHellos = 5;
    private const string PaymentSerialNo = "PMRSIM000001";
    private const string DeviceSerial = "SIM00000001";
    private const string TerminalNo = "SIM10001";
    private const string MerchantNo = "000000000777";
    private static readonly Regex Currency = new("^[0-9]{3,4}$", RegexOptions.Compiled);
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private static readonly string[] PaymentTypes = ["SALE", "VOID", "REFUND", "PRE_AUTH_CANCEL"];

    /// <summary>
    /// ASK'daki işlem kataloğu, aynı sırayla (HELLO_OK.Operations). Hangisinin açık olduğuna lisans karar verir.
    /// RESULT ve STATUS protokol mesajıdır (HELLO, PING gibi): katalogda yoktur, lisanstan bağımsız yanıtlanır.
    /// </summary>
    private static readonly string[] Catalog =
    [
        "SALE", "VOID", "PRE_AUTH", "PRE_AUTH_CLOSE", "PRE_AUTH_VOID", "PRE_AUTH_CANCEL", "REFUND", "REFUND_WITH_RRN",
        "INSTALLMENT", "POINTS_SALE", "POINTS_INQUIRY", "VAR_INSTALLMENT", "VAR_INSTALLMENT_INQUIRY", "ONLINE_IMPRINTER",
        "NON_INSTALLABLE_SALE", "FARMER_CARD_SALE", "FARMER_CARD_CAMPAIGN_SALE", "FARMER_CARD_INQUIRY",
        "END_OF_DAY", "PRINT_LAST_RECEIPT", "POWER_CUT_RECOVERY", "OPEN_POS_MENU",
        "CHECK_TRANSACTION", "PROPERTIES_INFO", "ACQUIRER_LIST",
        "KEY_EXCHANGE", "PARAM_DOWNLOAD", "INSTALL_TERMINAL",
    ];

    /// <summary>
    /// TechPOS'un henüz istemeye açmadığı işlemler: katalogda ve lisansta bulunur, HELLO_OK'ta listelenmez, istenirse
    /// lisansa bakılmadan NOT_SUPPORTED alır (ASK 1.0.7).
    /// </summary>
    private static readonly string[] Unsupported =
    [
        "POINTS_INQUIRY", "VAR_INSTALLMENT_INQUIRY", "ONLINE_IMPRINTER", "NON_INSTALLABLE_SALE", "FARMER_CARD_SALE",
        "FARMER_CARD_CAMPAIGN_SALE", "FARMER_CARD_INQUIRY",
    ];

    /// <summary>Kurulum ve bakım komutları (TerminalCommand): COMMAND_RESULT döner.</summary>
    private static readonly string[] Maintenance =
    [
        "KEY_EXCHANGE", "PARAM_DOWNLOAD", "INSTALL_TERMINAL",
    ];

    /// <summary>İşlem türüne göre asıl işlem olabilecek türler (ASK'daki kuralla aynı).</summary>
    private static readonly Dictionary<string, string[]> Originals = new()
    {
        ["VOID"] = ["SALE", "REFUND", "PRE_AUTH", "PRE_AUTH_CLOSE"],
        ["REFUND"] = ["SALE", "PRE_AUTH_CLOSE"],
        ["PRE_AUTH_CLOSE"] = ["PRE_AUTH"],
        ["PRE_AUTH_CANCEL"] = ["PRE_AUTH"],
    };

    // Cihaz (org.json) "+03:00" ve Türkçe karakterleri kaçışlamadan yazar; simülatör de öyle yazsın.
    private static readonly JsonSerializerOptions Wire = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>İşlem kayıtları: "istemci|referans" → kayıt. Cihazdaki veritabanının yerini tutar.</summary>
    private readonly ConcurrentDictionary<string, Transaction> _transactions = new();

    /// <summary>Yürüyen ödemeler: "istemci|referans" → bitince tamamlanan iş. Beklemeli sonuç sorgusu buna bağlanır.</summary>
    private readonly ConcurrentDictionary<string, TaskCompletionSource<Transaction>> _running = new();

    /// <summary>TechPOS'a tek komut şeridi: ödemeler ve ekran açan terminal komutları paylaşır.</summary>
    private readonly SemaphoreSlim _lane = new(1, 1);
    private readonly TaskCompletionSource<int> _listening = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<int> _restListening = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<int> _discoveryListening = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Socket? _client;
    private int _processNumber;
    private int _batchNo = 1;
    private long _restCounter;
    private Transaction? _last;

    /// <summary>Açık batch: gün sonuna kadar onaylanan işlemler ve iptal edilen işlemlerin kimlikleri.</summary>
    private readonly List<Transaction> _batch = [];
    private readonly HashSet<string> _voided = [];
    private readonly Lock _batchLock = new();

    /// <summary>Dinlemeye başlayınca gerçek portu verir.</summary>
    public Task<int> Listening => _listening.Task;

    /// <summary>
    /// Launcher cihazı hizmet dışı bildirdi (kip 2); değer nedendir: <c>STATUS</c>, <c>MERCHANT</c>, <c>COMMAND</c>,
    /// <c>NTP</c>, <c>SAFE_MODE</c>, <c>SERVICE_MODE</c>, <c>NOT_ENROLLED</c>... Boş: hizmette.
    /// </summary>
    public string? OutOfService { get; set; }

    /// <summary>Launcher güvenlik kilidi bildirdi (kip 4).</summary>
    public bool SecurityLock { get; set; }

    /// <summary>TechPOS'a bağlı mı. Değilse kip 2, neden <c>POS_DOWN</c>.</summary>
    public bool PosConnected { get; set; } = true;

    /// <summary>TechPOS'un kurulumu (anahtar, parametre) tamam mı. Değilse kip 2, neden <c>POS_DOWN</c>.</summary>
    public bool PosSetupComplete { get; set; } = true;

    /// <summary>
    /// Doluysa lisans TSM'de değişmiş gibi davranılır: HELLO ve açık oturumdaki her istek bu kodla reddedilir
    /// (<c>LICENSE_INVALID</c>, <c>LICENSE_EXPIRED</c>, <c>CHANNEL_DISABLED</c>). Oturum kapanmaz.
    /// </summary>
    public string? LicenseRefusal { get; set; }

    /// <summary>Bağlı istemciyi koparır. Testlerde "kablo çekildi" durumunu canlandırmak için.</summary>
    public void DropClient() => Interlocked.Exchange(ref _client, null)?.Close();

    /// <summary>REST kanalı dinlemeye başlayınca gerçek portu verir (<see cref="SimulatorOptions.RestPort"/> 0 ise sistemin seçtiği).</summary>
    public Task<int> RestListening => _restListening.Task;

    /// <summary>Cihaz bulma soruları dinlenmeye başlayınca gerçek UDP portunu verir.</summary>
    public Task<int> DiscoveryListening => _discoveryListening.Task;

    /// <summary>İptal edilene kadar dinler. Aynı anda tek istemci: yeni bağlantı geçerli HELLO gönderince eskisinin yerini alır (ASK ile aynı).</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        // İki port da açılışta bağlanır: dolu port arka planda sessizce kaybolmaz, hemen ve adıyla bildirilir.
        var rest = options.RestPort is { } restPort ? Listen(restPort, "REST", "--rest-port") : null;
        TcpListener listener;
        try
        {
            listener = Listen(options.Port, "Soket", "--port");
        }
        catch
        {
            rest?.Stop();
            throw;
        }
        if (rest is not null)
        {
            _ = Task.Run(() => RunRestAsync(rest, cancellationToken), cancellationToken);
        }

        using var owned = listener;
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _listening.TrySetResult(port);
        options.Log($"Dinleniyor: 0.0.0.0:{port}");
        if (options.DiscoveryPort is { } discoveryPort)
        {
            _ = Task.Run(() => RunDiscoveryAsync(discoveryPort, port, cancellationToken), cancellationToken);
        }

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var socket = await listener.AcceptSocketAsync(cancellationToken);
                socket.NoDelay = true;
                options.Log($"İstemci bağlandı: {socket.RemoteEndPoint}");
                _ = Task.Run(() => ServeAsync(socket, cancellationToken), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Kapatılıyor.
        }
        finally
        {
            DropClient();
        }
    }

    private async Task ServeAsync(Socket socket, CancellationToken cancellationToken)
    {
        var stream = new NetworkStream(socket, ownsSocket: true);
        var writeLock = new SemaphoreSlim(1, 1);
        var session = new Session
        {
            // Lisansı geçen bağlantı istemci olur; önceki istemci ancak o zaman kapatılır.
            OnAuthenticated = () =>
            {
                var previous = Interlocked.Exchange(ref _client, socket);
                if (previous != socket) previous?.Close();
            },
        };
        var connected = System.Diagnostics.Stopwatch.StartNew();

        async Task Send(JsonObject message)
        {
            var body = Encoding.UTF8.GetBytes(message.ToJsonString(Wire));
            if (body.Length > MaxFrameBytes)
            {
                options.Log($"Giden mesaj 64 KB'tan büyük, gönderilmedi: {Text(message, "Type")}");
                return;
            }
            var frame = new byte[4 + body.Length];
            BinaryPrimitives.WriteInt32BigEndian(frame, body.Length);
            body.CopyTo(frame, 4);
            await writeLock.WaitAsync(CancellationToken.None);
            try
            {
                await stream.WriteAsync(frame, CancellationToken.None);
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                // İstemci gitti. Ödeme yine de tamamlanıp kaydedilir (ASK kuralı K3).
            }
            finally
            {
                writeLock.Release();
            }
        }

        try
        {
            while (true)
            {
                using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                // Doğrulanmamış bağlantının ömrü bağlandığı andan sayılır; gönderdiği mesajlar süreyi uzatmaz.
                var helloLeft = options.HelloTimeout - connected.Elapsed;
                var limit = session.ClientId is null && helloLeft < options.IdleTimeout ? helloLeft : options.IdleTimeout;
                idle.CancelAfter(limit > TimeSpan.Zero ? limit : TimeSpan.Zero);
                var frame = await ReadFrameAsync(stream, idle.Token);
                if (frame is null)
                {
                    break;
                }
                Handle(frame, session, Send);
                if (session.FailedHellos >= MaxFailedHellos)
                {
                    // Son ret yanıtının yazılması beklenir, sonra bağlantı kapatılır.
                    await writeLock.WaitAsync(cancellationToken);
                    options.Log("Çok sayıda lisans reddi, bağlantı kapatılıyor");
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            options.Log(session.ClientId is null ? "HELLO süresinde gelmedi, bağlantı kapatılıyor" : "Bağlantı uzun süre sessiz kaldı, kapatılıyor");
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidDataException or SocketException)
        {
            // İstemci kapattı ya da bozuk çerçeve gönderdi.
        }
        finally
        {
            await stream.DisposeAsync();
            options.Log("İstemci bağlantısı kapandı");
        }
    }

    // ------------------------------------------------------------------ Cihaz bulma (UDP)

    /// <summary>
    /// ASK'nın cihaz bulma yanıtlayıcısı: <c>{"Type":"DISCOVER"}</c> sorusuna <c>ASK_HERE</c> ile yanıt verir. Port açılamazsa
    /// yalnızca bulma çalışmaz (ASK ile aynı); soket kanalı sürer.
    /// </summary>
    private async Task RunDiscoveryAsync(int discoveryPort, int socketPort, CancellationToken cancellationToken)
    {
        UdpClient udp;
        try
        {
            udp = new UdpClient(new IPEndPoint(IPAddress.Any, discoveryPort));
        }
        catch (SocketException error)
        {
            _discoveryListening.TrySetException(error);
            options.Log($"Cihaz bulma portu UDP {discoveryPort} açılamadı ({error.SocketErrorCode}); bulma çalışmaz, IP ile bağlanılabilir.");
            return;
        }
        using var owned = udp;
        using var closeOnStop = cancellationToken.Register(udp.Close);
        _discoveryListening.TrySetResult(((IPEndPoint)udp.Client.LocalEndPoint!).Port);
        var reply = Encoding.UTF8.GetBytes(new JsonObject
        {
            ["Type"] = "ASK_HERE",
            ["ProtocolVersion"] = 2,
            ["Serial"] = DeviceSerial,
            ["Model"] = "Simülatör",
            ["AskVersion"] = options.AppVersion,
            ["SocketPort"] = socketPort,
        }.ToJsonString(Wire));
        while (!cancellationToken.IsCancellationRequested)
        {
            UdpReceiveResult received;
            try
            {
                received = await udp.ReceiveAsync(cancellationToken);
            }
            catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }
            try
            {
                using var request = JsonDocument.Parse(received.Buffer);
                if (request.RootElement.ValueKind != JsonValueKind.Object
                    || !request.RootElement.TryGetProperty("Type", out var type) || type.ValueKind != JsonValueKind.String
                    || type.GetString() != "DISCOVER")
                {
                    continue;
                }
            }
            catch (JsonException)
            {
                continue;
            }
            options.Log($"Cihaz bulma sorusu: {received.RemoteEndPoint}");
            try
            {
                await udp.SendAsync(reply, received.RemoteEndPoint, cancellationToken);
            }
            catch (Exception error) when (error is SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // Gönderilemedi; sonraki soruya geçilir.
            }
        }
    }

    // ------------------------------------------------------------------ Yerel REST (kanal 6)

    /// <summary>Portu bağlar; doluysa nedenini ve çözümünü söyleyen hata verir.</summary>
    private TcpListener Listen(int port, string name, string option)
    {
        var listener = new TcpListener(IPAddress.Any, port);
        try
        {
            listener.Start();
            return listener;
        }
        catch (SocketException error)
        {
            listener.Stop();
            if (name == "REST")
            {
                _restListening.TrySetException(error);
            }
            else
            {
                _listening.TrySetException(error);
            }
            throw new IOException(
                $"{name} portu {port} açılamadı ({error.SocketErrorCode}). Port başka bir program tarafından tutuluyor olabilir " +
                $"(açık kalmış bir simülatör ya da 'adb forward'). Başka bir port seçin: {option} <port>.", error);
        }
    }

    /// <summary>
    /// ASK'nın yerel REST kanalı: her istek kendi oturumudur. Lisans başlıkla gelir, örtük HELLO yapılır, gövdedeki mesaj
    /// işlenir; yanıt <c>{"Reply": {...}, "Events": [...]}</c>. Bağlantı başına tek istek (<c>Connection: close</c>).
    /// </summary>
    private async Task RunRestAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        using var owned = listener;
        var bound = ((IPEndPoint)listener.LocalEndpoint).Port;
        _restListening.TrySetResult(bound);
        options.Log($"REST dinleniyor: http://0.0.0.0:{bound}/v1/messages");
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var socket = await listener.AcceptSocketAsync(cancellationToken);
                _ = Task.Run(() => ServeHttpAsync(socket, cancellationToken), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Kapatılıyor.
        }
    }

    private async Task ServeHttpAsync(Socket socket, CancellationToken cancellationToken)
    {
        await using var stream = new NetworkStream(socket, ownsSocket: true);
        try
        {
            var (method, path, headers, body) = await ReadHttpAsync(stream, cancellationToken);
            var (status, json) = RefuseHttp(method, path, headers, ((IPEndPoint)socket.LocalEndPoint!).Address) ?? (method, path) switch
            {
                ("GET", "/v1/health") => (200, "{\"Status\":\"UP\"}"),
                ("POST", "/v1/messages") => await ExchangeAsync(headers, body, cancellationToken),
                (_, "/v1/health" or "/v1/messages") => (405, HttpError("METHOD_NOT_ALLOWED", "Yanlış yöntem")),
                _ => (404, HttpError("NOT_FOUND", "Bilinmeyen adres")),
            };
            var payload = Encoding.UTF8.GetBytes(json);
            var head = $"HTTP/1.1 {status} {(status == 200 ? "OK" : "Error")}\r\nContent-Type: application/json; charset=utf-8\r\n" +
                       $"Content-Length: {payload.Length}\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken);
            await stream.WriteAsync(payload, cancellationToken);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or SocketException or OperationCanceledException)
        {
            // İstemci gitti ya da istek bozuk.
        }
    }

    /// <summary>
    /// ASK'nın HTTP katmanındaki retleri: tarayıcıdan gelen istek (<c>Origin</c>) ve ad taşıyan <c>Host</c> 403; mesajda
    /// JSON olmayan gövde 415, uzunluğu bildirilmeyen 411, 64 KB'tan büyük 413. Kabul ediliyorsa null.
    /// </summary>
    private static (int Status, string Json)? RefuseHttp(string method, string path, Dictionary<string, string> headers, IPAddress local)
    {
        if (headers.ContainsKey("origin"))
        {
            return (403, HttpError("FORBIDDEN", "Tarayıcıdan gelen istek kabul edilmez"));
        }
        if (!HostAllowed(headers.GetValueOrDefault("host"), local))
        {
            return (403, HttpError("FORBIDDEN", "Host yalnızca localhost, 127.0.0.1 ya da [::1] olabilir"));
        }
        if ((method, path) != ("POST", "/v1/messages"))
        {
            return null;
        }
        var type = headers.GetValueOrDefault("content-type", "").Split(';', StringSplitOptions.TrimEntries);
        var charset = type.Skip(1).FirstOrDefault(p => p.StartsWith("charset=", StringComparison.OrdinalIgnoreCase));
        if (!type[0].Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || (charset is not null && !charset["charset=".Length..].Trim('"', ' ').Equals("utf-8", StringComparison.OrdinalIgnoreCase)))
        {
            return (415, HttpError("UNSUPPORTED_MEDIA_TYPE", "Content-Type application/json olmalı"));
        }
        if (!int.TryParse(headers.GetValueOrDefault("content-length"), out var length) || length < 0 || headers.ContainsKey("transfer-encoding"))
        {
            return (411, HttpError("LENGTH_REQUIRED", "Content-Length gerekli"));
        }
        return length > MaxFrameBytes ? (413, HttpError("PAYLOAD_TOO_LARGE", "Gövde en fazla 64 KB olabilir")) : null;
    }

    /// <summary>Host başlığı yoksa, geri döngüyse ya da bağlantının geldiği cihaz adresiyse kabul edilir.</summary>
    private static bool HostAllowed(string? host, IPAddress local)
    {
        if (host is null)
        {
            return true;
        }
        if (!Uri.TryCreate($"http://{host}", UriKind.Absolute, out var uri) || uri.PathAndQuery != "/")
        {
            return false;
        }
        return uri.Host == "localhost"
            || (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var address) && (IPAddress.IsLoopback(address) || address.Equals(local)));
    }

    /// <summary>İstek satırı, başlıklar (küçük harf) ve Content-Length kadar gövde.</summary>
    private static async Task<(string Method, string Path, Dictionary<string, string> Headers, byte[] Body)> ReadHttpAsync(
        Stream stream, CancellationToken cancellationToken)
    {
        var head = new List<byte>();
        var one = new byte[1];
        while (!(head.Count >= 4 && head[^4] == '\r' && head[^3] == '\n' && head[^2] == '\r' && head[^1] == '\n'))
        {
            if (await stream.ReadAsync(one, cancellationToken) == 0 || head.Count > 8192)
            {
                throw new InvalidDataException("HTTP başlığı eksik");
            }
            head.Add(one[0]);
        }
        var lines = Encoding.ASCII.GetString(head.ToArray()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var request = lines[0].Split(' ');
        var headers = lines.Skip(1)
            .Select(l => l.Split(':', 2))
            .Where(p => p.Length == 2)
            .GroupBy(p => p[0].Trim().ToLowerInvariant())
            .ToDictionary(g => g.Key, g => g.First()[1].Trim());
        var length = headers.TryGetValue("content-length", out var value) && int.TryParse(value, out var n) ? Math.Clamp(n, 0, 1024 * 1024) : 0;
        var body = new byte[length];
        await stream.ReadExactlyAsync(body, cancellationToken);
        return (request[0], request.Length > 1 ? request[1] : "/", headers, body);
    }

    /// <summary>Tek alışveriş: örtük HELLO, mesaj, ara olaylar ve son yanıt.</summary>
    private async Task<(int Status, string Json)> ExchangeAsync(Dictionary<string, string> headers, byte[] body, CancellationToken cancellationToken)
    {
        JsonObject message;
        try
        {
            message = JsonNode.Parse(body) as JsonObject ?? throw new JsonException();
        }
        catch (JsonException)
        {
            return (400, HttpError("INVALID_MESSAGE", "Gövde tek bir JSON nesnesi olmalı"));
        }
        var id = Text(message, "MessageId") ?? $"rest-{Interlocked.Increment(ref _restCounter)}";
        message["MessageId"] = id;

        var inbox = System.Threading.Channels.Channel.CreateUnbounded<JsonObject>();
        Task Collect(JsonObject reply)
        {
            inbox.Writer.TryWrite(reply);
            return Task.CompletedTask;
        }

        var session = new Session();
        var hello = new JsonObject
        {
            ["Type"] = "HELLO",
            ["MessageId"] = "hello",
            ["ProtocolVersion"] = ProtocolVersion,
            ["ClientId"] = headers.GetValueOrDefault("x-client-id", ""),
            ["LicenseKey"] = headers.GetValueOrDefault("x-license-key", ""),
        };
        Handle(Encoding.UTF8.GetBytes(hello.ToJsonString()), session, Collect);
        var helloReply = await inbox.Reader.ReadAsync(cancellationToken);
        if (Text(helloReply, "Type") != "HELLO_OK")
        {
            return (401, $"{{\"Reply\":{helloReply.ToJsonString(Wire)},\"Events\":[]}}");
        }

        Handle(Encoding.UTF8.GetBytes(message.ToJsonString()), session, Collect);
        var events = new List<string>();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.IdleTimeout);
        try
        {
            while (true)
            {
                var reply = await inbox.Reader.ReadAsync(timeout.Token);
                if (Text(reply, "MessageId") != id)
                {
                    continue;
                }
                if (Text(reply, "Type") == "EVENT")
                {
                    events.Add(reply.ToJsonString(Wire));
                    continue;
                }
                return (200, $"{{\"Reply\":{reply.ToJsonString(Wire)},\"Events\":[{string.Join(',', events)}]}}");
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (504, HttpError("TIMEOUT", "Son yanıt süresinde gelmedi; sonucu RESULT ile sorun"));
        }
    }

    private static string HttpError(string code, string message) =>
        new JsonObject { ["Code"] = code, ["Message"] = message }.ToJsonString(Wire);

    private static async Task<byte[]?> ReadFrameAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[4];
        if (await stream.ReadAtLeastAsync(header, 4, throwOnEndOfStream: false, cancellationToken) < 4)
        {
            return null;
        }
        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length is < 0 or > MaxFrameBytes)
        {
            throw new InvalidDataException($"Geçersiz çerçeve uzunluğu: {length}");
        }
        var body = new byte[length];
        await stream.ReadExactlyAsync(body, cancellationToken);
        return body;
    }

    // ------------------------------------------------------------------ Mesajlar

    private void Handle(byte[] frame, Session session, Func<JsonObject, Task> send)
    {
        var text = Encoding.UTF8.GetString(frame);
        if (TooDeep(text))
        {
            _ = send(Error(null, "INVALID_MESSAGE", "Mesaj çok derin iç içe"));
            return;
        }
        JsonObject message;
        try
        {
            message = JsonNode.Parse(text) as JsonObject ?? throw new JsonException();
        }
        catch (JsonException)
        {
            _ = send(Error(null, "INVALID_MESSAGE", "Mesaj geçerli bir JSON nesnesi değil"));
            return;
        }

        var id = Text(message, "MessageId") is { } raw ? raw[..Math.Min(raw.Length, MaxMessageId)] : null;
        var type = Text(message, "Type");
        options.Log($"← {type} {Text(message, "SaleType")} {Text(message, "Reference")}".TrimEnd());

        if (type is null)
        {
            _ = send(Error(id, "INVALID_MESSAGE", "Type alanı gerekli"));
            return;
        }
        if (type == "PING")
        {
            _ = send(Envelope("PONG", id));
            return;
        }
        if (type == "HELLO")
        {
            _ = send(Hello(id, message, session));
            return;
        }
        if (session.ClientId is not { } client)
        {
            _ = send(Error(id, "NOT_AUTHENTICATED", "Önce HELLO gönderilmeli"));
            return;
        }
        // Lisans her istekte yeniden denetlenir; oturum kapatılmaz.
        if (LicenseProblem() is { } code)
        {
            _ = send(Error(id, code, "Lisans artık geçerli değil"));
            return;
        }

        if (Unsupported.Contains(type))
        {
            _ = send(Error(id, "NOT_SUPPORTED", "TechPOS bu işlemi henüz desteklemiyor"));
            return;
        }
        // Ödeme dışındaki katalog mesajının türü lisansın işlem listesinde olmalı; ödemede işlem adı denetlenir.
        // RESULT ve STATUS katalogda olmadığından denetlenmez (ASK 1.0.7: protokol mesajı).
        if (!PaymentTypes.Contains(type) && Catalog.Contains(type) && !Allows(type))
        {
            _ = send(NotAllowed(id, type));
            return;
        }

        _ = type switch
        {
            "RESULT" => Task.Run(() => ResultQueryAsync(id, client, message, send)),
            "STATUS" => send(Status(id)),
            _ when PaymentTypes.Contains(type) => Task.Run(() => PayAsync(id, type, message, client, send)),
            "CHECK_TRANSACTION" => send(CheckTransaction(id, client, message)),
            "ACQUIRER_LIST" => send(AcquirerList(id)),
            "PROPERTIES_INFO" => send(PropertiesInfo(id)),
            "END_OF_DAY" => Task.Run(() => EndOfDayAsync(id, message, send)),
            "PRINT_LAST_RECEIPT" => Task.Run(() => PrintLastReceiptAsync(id, message, send)),
            "POWER_CUT_RECOVERY" => Task.Run(() => ExclusiveAsync(id, type, needsSetup: false, send, () => PowerCutRecovery(id))),
            "OPEN_POS_MENU" => Task.Run(() => ExclusiveAsync(id, type, needsSetup: false, send, () => Command(id, type, "Menü kapatıldı"))),
            _ when Maintenance.Contains(type) => Task.Run(() => ExclusiveAsync(id, type, needsSetup: false, send, () => Command(id, type, "İşlem tamamlandı"))),
            // PRE_AUTH ve PRE_AUTH_CLOSE işlem adıdır, mesaj türü değil: onlar da buraya düşer.
            _ => send(Error(id, "UNKNOWN_TYPE", "Bilinmeyen mesaj türü")),
        };
    }

    /// <summary>Lisansın işlem listesi verilmediyse geliştirme lisansı gibi her işlem açıktır.</summary>
    private bool Allows(string operation) => options.Operations is not { } list || list.Contains(operation);

    private static JsonObject NotAllowed(string? id, string operation) =>
        Error(id, "OPERATION_NOT_ALLOWED", $"Bu lisansla izin verilmeyen işlem: {operation}");

    private JsonObject Hello(string? id, JsonObject message, Session session)
    {
        if (Int(message, "ProtocolVersion", 0) is not (1 or 2))
        {
            return Error(id, "PROTOCOL_UNSUPPORTED", $"Desteklenen protokol sürümü: {ProtocolVersion}");
        }
        var clientId = Text(message, "ClientId") ?? "";
        if (!options.Licenses.TryGetValue(clientId, out var key) || key != Text(message, "LicenseKey"))
        {
            session.FailedHellos++;
            return Error(id, "LICENSE_INVALID", "Lisans doğrulanamadı");
        }
        if (LicenseProblem() is { } code)
        {
            session.FailedHellos++;
            return Error(id, code, "Lisans doğrulanamadı");
        }

        session.ClientId = clientId;
        session.OnAuthenticated?.Invoke();
        var reply = Envelope("HELLO_OK", id);
        reply["DeviceSerial"] = DeviceSerial;
        reply["ProtocolVersion"] = ProtocolVersion;
        reply["Operations"] = new JsonArray(Catalog.Where(o => !Unsupported.Contains(o) && Allows(o))
            .Select(o => (JsonNode?)JsonValue.Create(o)).ToArray());
        return reply;
    }

    // ------------------------------------------------------------------ Lisans ve cihaz durumu

    /// <summary>Lisansın şu anki reddi; geçerliyse null. Süre tolerans günleriyle birlikte Türkiye günü sonuna kadar sayılır.</summary>
    private string? LicenseProblem()
    {
        if (LicenseRefusal is { Length: > 0 } refusal)
        {
            return refusal;
        }
        return options.LicenseValidTo is { } validTo && DateTime.Now > EndOf(validTo).AddDays(Math.Clamp(options.LicenseGraceDays, 0, 365))
            ? "LICENSE_EXPIRED"
            : null;
    }

    /// <summary><c>STATUS.License</c>: bitiş günü, kalan tam gün, tolerans süresinde mi.</summary>
    private JsonObject LicenseTerm()
    {
        if (options.LicenseValidTo is not { } validTo)
        {
            return new JsonObject { ["ValidTo"] = null, ["DaysLeft"] = null, ["InGrace"] = false };
        }
        var until = EndOf(validTo);
        var now = DateTime.Now;
        var inGrace = now > until;
        return new JsonObject
        {
            ["ValidTo"] = validTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["DaysLeft"] = inGrace ? 0 : (int)Math.Floor((until - now).TotalDays),
            ["InGrace"] = inGrace,
        };
    }

    private static DateTime EndOf(DateOnly day) => day.ToDateTime(TimeOnly.MaxValue);

    /// <summary>İşin başlamama nedeni (ASK'daki DeviceGate); kabul ediliyorsa null.</summary>
    private string? Unavailable(bool needsService = true, bool needsSetup = true) => this switch
    {
        { OutOfService: "SERVICE_MODE", SecurityLock: false } when needsService => "Cihaz servis modunda",
        _ when needsService && (OutOfService is not null || SecurityLock) => "Cihaz hizmet dışı",
        { PosConnected: false } => "Ödeme uygulaması hazır değil",
        { PosSetupComplete: false } when needsSetup => "Ödeme uygulamasının kurulumu tamamlanmadı",
        _ => null,
    };

    private JsonObject Status(string? id)
    {
        var busy = _lane.CurrentCount == 0;
        (int Mode, string? Reason) state = this switch
        {
            { SecurityLock: true } => (4, null),
            { OutOfService: { } why } => (2, why.Length > 0 ? why : "STATUS"),
            { PosConnected: false } or { PosSetupComplete: false } => (2, "POS_DOWN"),
            _ when busy => (3, null),
            _ => (1, null),
        };
        var (mode, reason) = state;
        var reply = Envelope("STATUS", id);
        // ASK'nın kendi yürüttüğü iş Available'ı düşürmez; yeni ödeme Available && !Busy ile anlaşılır.
        reply["Available"] = mode is 1 or 3;
        reply["Busy"] = busy;
        reply["PosConnected"] = PosConnected;
        reply["Mode"] = mode;
        reply["OutOfServiceReason"] = reason;
        reply["License"] = LicenseTerm();
        reply["AppVersion"] = options.AppVersion;
        reply["PaymentSerialNo"] = PaymentSerialNo;
        return reply;
    }

    // ------------------------------------------------------------------ Ödeme ailesi

    /// <summary>ASK'daki SaleService boru hattının sadeleştirilmiş kopyası; kontrol sırası aynıdır.</summary>
    private async Task PayAsync(string? id, string type, JsonObject message, string clientId, Func<JsonObject, Task> send)
    {
        var installment = Int(message, "Installment", 0);
        var saleType = Text(message, "SaleType");
        (string Operation, string Kind)? parsed = type switch
        {
            "SALE" => saleType switch
            {
                null or "SALE" or "INSTALLMENT" => ("SALE", "STANDARD"),
                "VAR_INSTALLMENT" => ("SALE", "VARIABLE"),
                "POINTS_SALE" => ("SALE", "POINTS"),
                "OPEN_PRE_AUTH" => ("PRE_AUTH", "STANDARD"),
                "CLOSE_PRE_AUTH" => ("PRE_AUTH_CLOSE", "STANDARD"),
                _ => null,
            },
            _ => (type, "STANDARD"),
        };
        if (parsed is not { } kind)
        {
            await send(Error(id, "INVALID_REQUEST", $"Bilinmeyen SaleType: {saleType}"));
            return;
        }
        var command = new Transaction(
            Id: Guid.CreateVersion7().ToString(),
            Operation: kind.Operation,
            Kind: kind.Kind,
            Reference: Text(message, "Reference") ?? "",
            Amount: Long(message, "Amount") ?? 0,
            CurrencyCode: Text(message, "CurrencyCode") ?? "949",
            Installment: installment,
            OriginalReference: Text(message, "OriginalReference"),
            ReferenceNumber: Text(message, "ReferenceNumber") is { Length: > 0 } number && !string.IsNullOrWhiteSpace(number) ? number : null,
            AcquirerId: Text(message, "AcquirerId"),
            ZNo: Text(message, "ZNo"),
            RNo: Text(message, "RNo"),
            InvoiceNo: Text(message, "InvoiceNo"),
            Description: Text(message, "Description"),
            // Nesne olmayan Metadata (dizi, metin, sayı) yok sayılır.
            Metadata: (message["Metadata"] as JsonObject)?.ToJsonString(Wire));
        // Sayı olmayan Timeout sıfır sayılır ve geçersiz istek olarak reddedilir.
        long? timeout = message["Timeout"] is null ? null : Long(message, "Timeout") ?? 0;

        // Lisans izni alanlardan önce denetlenir: izni olmayan istemci alan hatasıyla oyalanmaz.
        // Satış türleri ayrı izindir (ASK PaymentCommand.licensedOperation): taksit, vade farkı ve puan kendi adını ister.
        // Asıl işlemle ya da TechPOS numarasıyla iade RRN ile iadedir. İptalde ön provizyon iptali izni de ilk denetimi
        // geçirir; izin asıl işlem bulununca kesinleşir.
        var matched = !string.IsNullOrWhiteSpace(command.OriginalReference) || command.ReferenceNumber is not null;
        var licensed = command switch
        {
            { Operation: "REFUND" } when matched => "REFUND_WITH_RRN",
            { Operation: not "SALE" } => command.Operation,
            { Kind: "POINTS" } => "POINTS_SALE",
            { Kind: "VARIABLE" } => "VAR_INSTALLMENT",
            _ when saleType == "INSTALLMENT" || command.Installment > 1 => "INSTALLMENT",
            _ => "SALE",
        };
        if (!Allows(licensed) && !(command.Operation == "VOID" && Allows("PRE_AUTH_VOID")))
        {
            await send(NotAllowed(id, licensed));
            return;
        }
        if (type == "SALE" && saleType == "INSTALLMENT" && installment < 2)
        {
            await send(Error(id, "INVALID_REQUEST", "Taksitli satışta Installment en az 2 olmalı"));
            return;
        }
        if (Invalid(command, timeout) is { } problem)
        {
            await send(Error(id, "INVALID_REQUEST", problem));
            return;
        }

        // Aynı referans: yinelenmiş istek. İkinci kez çekim yok, ilk sonuç döner.
        if (_transactions.TryGetValue(Key(clientId, command.Reference), out var existing))
        {
            await send(Repeated(id, existing, command));
            return;
        }

        if (OriginalProblem(clientId, command) is { } refusal)
        {
            await send(Error(id, refusal.Code, refusal.Message));
            return;
        }
        // Açık batch'teki ön provizyonun iptali kendi iznini ister; asıl işlem yalnız TechPOS numarasıyla verildiyse türü
        // bilinmez, iptal izni gerekir.
        if (command.Operation == "VOID")
        {
            var voidOf = !string.IsNullOrWhiteSpace(command.OriginalReference)
                && _transactions.TryGetValue(Key(clientId, command.OriginalReference), out var target)
                && target.Operation == "PRE_AUTH"
                    ? "PRE_AUTH_VOID"
                    : "VOID";
            if (!Allows(voidOf))
            {
                await send(NotAllowed(id, voidOf));
                return;
            }
        }
        if (Unavailable() is { } reason)
        {
            await send(Error(id, "DEVICE_UNAVAILABLE", reason));
            return;
        }
        if (!_lane.Wait(0))
        {
            await send(Error(id, "DEVICE_BUSY", "Cihazda başka bir işlem yürüyor"));
            return;
        }

        var key = Key(clientId, command.Reference);
        var done = new TaskCompletionSource<Transaction>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (!_transactions.TryAdd(key, command))
            {
                await send(Error(id, "IN_PROGRESS", "Bu referansla bir işlem yürüyor"));
                return;
            }
            _running[key] = done;

            // İstekteki süre yalnızca kısaltır; ASK sonucu bu süre artı 120 sn bekler.
            if (timeout is { } requested)
            {
                var cardWait = Math.Clamp(requested, MinCardWaitSec, Math.Max(options.CardWaitTimeoutSec, MinCardWaitSec));
                options.Log($"  kart bekleme süresi {cardWait} sn");
            }

            // TechPOS'un IPosCallback.onStatus ile bildirdiği aşamalar (EcrStatus).
            await send(Event(id, 1, "PRESENT_CARD", "CARD_WAITING", "Kartı okutun"));
            await Task.Delay(options.CardDelay);
            await send(Event(id, 21, "CARD_READ_SUCCESS", null, "Kart okundu"));
            await send(Event(id, 3, "ONLINE", "PROCESSING", "Bankaya bağlanılıyor"));
            await Task.Delay(options.HostDelay);

            var completed = Complete(command) with
            {
                VoidsPreAuth = command.Operation == "VOID" && FindOriginal(clientId, command)?.Operation is "PRE_AUTH" or "PRE_AUTH_CLOSE",
            };
            _transactions[key] = completed;
            _last = completed;
            AddToBatch(clientId, completed);
            options.Log($"→ {command.Operation} {command.Reference}: {completed.Outcome}");
            done.TrySetResult(completed);
            await send(ResultOf(id, completed));
        }
        finally
        {
            _running.TryRemove(key, out _);
            done.TrySetCanceled();
            _lane.Release();
        }
    }

    /// <summary>Ödeme isteğinin alan kuralları; ASK'daki sırayla.</summary>
    private static string? Invalid(Transaction command, long? timeout) => command switch
    {
        { Reference.Length: 0 or > MaxReference } => $"Reference 1 ile {MaxReference} karakter arasında olmalı",
        _ when string.IsNullOrWhiteSpace(command.Reference) => $"Reference 1 ile {MaxReference} karakter arasında olmalı",
        { Operation: not "VOID", Amount: <= 0 } => "Amount sıfırdan büyük olmalı",
        { Amount: < 0 } => "Amount negatif olamaz",
        _ when !Currency.IsMatch(command.CurrencyCode) => "CurrencyCode ISO 4217 sayısal kod olmalı",
        { Installment: < 0 or > MaxInstallment } => $"Installment 0 ile {MaxInstallment} arasında olmalı",
        { Kind: "VARIABLE", Installment: < 2 } => "Değişken taksitte Installment en az 2 olmalı",
        { ReferenceNumber.Length: > MaxPosReference } => $"ReferenceNumber en fazla {MaxPosReference} karakter olabilir",
        { Description.Length: > MaxDescription } => $"Description en fazla {MaxDescription} karakter olabilir",
        { Metadata: { } metadata } when Encoding.UTF8.GetByteCount(metadata) > MaxMetadataBytes => $"Metadata en fazla {MaxMetadataBytes} bayt olabilir",
        _ when timeout is <= 0 => "Timeout sıfırdan büyük olmalı",
        _ => null,
    };

    private (string Code, string Message)? OriginalProblem(string clientId, Transaction command)
    {
        if (!Originals.TryGetValue(command.Operation, out var allowed))
        {
            return null;
        }
        if (string.IsNullOrWhiteSpace(command.OriginalReference))
        {
            return command.Operation == "REFUND" || command.ReferenceNumber is not null
                ? null
                : ("INVALID_REQUEST", "Asıl işlemin referansı (OriginalReference) ya da TechPOS numarası (ReferenceNumber) gerekli");
        }
        if (!_transactions.TryGetValue(Key(clientId, command.OriginalReference), out var original) || !allowed.Contains(original.Operation))
        {
            return ("ORIGINAL_NOT_FOUND", "Asıl işlem bulunamadı");
        }
        return original.Outcome == "APPROVED" ? null : ("ORIGINAL_NOT_APPROVED", "Asıl işlem onaylanmamış");
    }

    /// <summary>
    /// Aynı referans: işlem türü, tutar, para birimi (dört haneye tamamlanarak), taksit ve satış çeşidi aynıysa ilk sonuç
    /// (sürüyorsa IN_PROGRESS); biri farklıysa DUPLICATE_REFERENCE. Description ve Metadata karşılaştırılmaz.
    /// </summary>
    private JsonObject Repeated(string? id, Transaction existing, Transaction command) =>
        existing.Operation != command.Operation
        || existing.Amount != command.Amount
        || Normalized(existing.CurrencyCode) != Normalized(command.CurrencyCode)
        || existing.Installment != command.Installment
        || existing.Kind != command.Kind
            ? Error(id, "DUPLICATE_REFERENCE", "Bu referans başka bir işlemde kullanıldı")
            : existing.Outcome is null
                ? Error(id, "IN_PROGRESS", "Bu referansla bir işlem yürüyor")
                : ResultOf(id, existing);

    private static string Normalized(string currency) => currency.Trim().PadLeft(4, '0');

    /// <summary>Onaylanan işlemi açık batch'e ekler; iptalse asıl işlemi batch toplamından düşürür.</summary>
    private void AddToBatch(string clientId, Transaction completed)
    {
        if (completed.Outcome != "APPROVED") return;
        lock (_batchLock)
        {
            _batch.Add(completed);
            if (completed.Operation == "VOID" && FindOriginal(clientId, completed) is { } original)
            {
                _voided.Add(original.Id);
            }
        }
    }

    private Transaction? FindOriginal(string clientId, Transaction command) =>
        !string.IsNullOrWhiteSpace(command.OriginalReference)
            ? _transactions.GetValueOrDefault(Key(clientId, command.OriginalReference))
            : _transactions.Values.FirstOrDefault(t =>
                t.ProcessNumber == command.ReferenceNumber || t.Rrn == command.ReferenceNumber);

    /// <summary>Sonucu kuruş hanesinden belirler (sınıf açıklamasındaki tablo).</summary>
    private Transaction Complete(Transaction command)
    {
        // (sonuç, ErrorCode, TechPOS'un iletisi). Belirsiz sonuçta TechPOS yanıt vermedi: kod ve açıklama ASK'nındır.
        (string Outcome, string? Error, string? PosMessage) result = (command.Amount % 100) switch
        {
            51 => ("DECLINED", "51", "YETERSİZ BAKİYE"),
            52 => ("TIMEOUT", "TIMEOUT", "KART OKUTULMADI"),
            53 => ("CANCELLED", "CANCELLED", "İŞLEM İPTAL EDİLDİ"),
            54 => ("UNKNOWN", "RESULT_UNKNOWN", null),
            _ => ("APPROVED", null, null),
        };
        var (outcome, error, posMessage) = result;
        var approved = outcome == "APPROVED";
        var reachedHost = outcome is "APPROVED" or "DECLINED";
        var processNumber = reachedHost ? Interlocked.Increment(ref _processNumber).ToString("D6", CultureInfo.InvariantCulture) : null;
        var completed = command with
        {
            Outcome = outcome,
            ErrorCode = error,
            ErrorMessage = approved ? null : (posMessage ?? "Sonuç alınamadı; çekim yapılmış olabilir"),
            AuthCode = approved ? Random.Shared.Next(100000, 999999).ToString(CultureInfo.InvariantCulture) : null,
            Rrn = reachedHost ? Random.Shared.NextInt64(100000000000, 999999999999).ToString(CultureInfo.InvariantCulture) : null,
            ProcessNumber = processNumber,
            CompletedAt = DateTimeOffset.Now,
            // PrintOwner 1: TechPOS'a "bas" denir. 2 ve 3: cihaz basmaz.
            Printed = reachedHost && options.PrintOwner == 1,
        };
        return reachedHost
            ? completed with { CustomerSlip = Slip(completed, "MÜŞTERİ NÜSHASI"), MerchantSlip = Slip(completed, "İŞYERİ NÜSHASI") }
            : completed;
    }

    /// <summary>
    /// <c>RESULT</c>: sabit 17 alan, TechPOS'un yanıtı <c>Pos</c>'ta. [pending]: beklemeli sorguda süre doldu, işlem sürüyor;
    /// müşteri fişi yalnızca fişi harici uygulama basıyorsa (PrintOwner 2) <c>SlipText</c> ile döner.
    /// </summary>
    private JsonObject ResultOf(string? id, Transaction t, bool pending = false)
    {
        var finished = !pending && t.Outcome is not null;
        var notApproved = finished && t.Outcome != "APPROVED";
        var reply = Envelope("RESULT", id);
        reply["Reference"] = t.Reference;
        reply["TransactionId"] = t.Id;
        reply["Operation"] = t.Operation;
        reply["SaleType"] = SaleTypeOf(t);
        reply["Status"] = pending ? "PENDING" : t.Outcome ?? "UNKNOWN";
        reply["Amount"] = t.Amount;
        reply["CurrencyCode"] = t.CurrencyCode;
        reply["Installment"] = t.Installment;
        reply["AuthCode"] = finished ? t.AuthCode : null;
        reply["CompletedAt"] = finished ? t.CompletedAt?.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture) : null;
        reply["ErrorCode"] = notApproved ? t.ErrorCode : null;
        reply["ErrorMessage"] = notApproved ? Truncate(t.ErrorMessage, MaxErrorMessage) : null;
        reply["Printed"] = finished && t.Printed;
        reply["SlipText"] = finished ? SlipText(t.CustomerSlip) : null;
        // TechPOS yanıt vermediyse (belirsiz sonuç) ya da işlem sürüyorsa Pos yoktur.
        reply["Pos"] = finished && t.Outcome != "UNKNOWN" ? PosOf(t) : null;
        return reply;
    }

    /// <summary>TechPOS'un PosResponse'u, ASK'nın gönderdiği haliyle.</summary>
    private JsonObject PosOf(Transaction t, bool printed = false)
    {
        var approved = t.Outcome == "APPROVED";
        var reachedHost = t.Outcome is "APPROVED" or "DECLINED";
        return new JsonObject
        {
            ["Approved"] = approved,
            ["Status"] = reachedHost ? "STATUS_SUCCESS" : "STATUS_ERROR",
            ["ResponseCode"] = t.Outcome switch { "APPROVED" => "00", "DECLINED" => "51", "CANCELLED" => "MC", "TIMEOUT" => "TM", _ => "FF" },
            ["ErrorCode"] = approved ? null : t.ErrorCode,
            ["Message"] = approved ? "ONAYLANDI" : t.ErrorMessage,
            ["Amount"] = approved ? t.Amount : 0,
            ["Installment"] = t.Installment,
            ["AuthCode"] = t.AuthCode,
            ["Rrn"] = t.Rrn,
            ["Stan"] = t.ProcessNumber,
            ["ProcessNumber"] = t.ProcessNumber,
            ["BatchNo"] = reachedHost ? _batchNo.ToString("D6", CultureInfo.InvariantCulture) : null,
            ["BankReferenceNo"] = t.Rrn is { } rrn ? $"0001{rrn}" : null,
            ["RefundBankReferenceNo"] = null,
            ["TransDateTime"] = t.CompletedAt?.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture),
            ["MaskedPan"] = reachedHost ? "000000******1234" : null,
            ["CardType"] = reachedHost ? "C" : null,
            ["OnusType"] = reachedHost ? "O" : null,
            ["IssuerId"] = reachedHost ? "0001" : null,
            ["AcquirerId"] = t.AcquirerId ?? "0001",
            ["MerchantNo"] = MerchantNo,
            ["TerminalNo"] = TerminalNo,
            ["PaymentSerialNo"] = PaymentSerialNo,
            ["OperationCode"] = reachedHost ? "L11" : null,
            ["TransactionType"] = TransactionType(t),
            ["LoyaltyPointAmount"] = t.Kind == "POINTS" && approved ? t.Amount : 0,
            ["ZNo"] = t.ZNo,
            ["RNo"] = t.RNo,
            ["InvoiceNo"] = t.InvoiceNo,
            ["TransactionUniqueId"] = t.Id,
            ["SlipType"] = reachedHost ? "BOTH" : "NO_SLIP",
            ["CustomerSlip"] = t.CustomerSlip,
            ["MerchantSlip"] = t.MerchantSlip,
            ["Printed"] = printed || t.Printed,
        };
    }

    /// <summary>TechPOS'un işlem türü adı (EcrTransactionType).</summary>
    private static string? TransactionType(Transaction t) => (t.Operation, t.Kind) switch
    {
        ("SALE", "POINTS") => "loyaltyPointsUsage",
        ("SALE", "VARIABLE") => "lateChargeInstallment",
        ("SALE", _) => t.Installment > 1 ? "loyaltyInstallment" : "sale",
        ("VOID", _) => t.VoidsPreAuth ? "preAuthorizationCancel" : "cancel",
        ("REFUND", _) => t.OriginalReference is null && t.ReferenceNumber is null ? "refund" : "refundWithRRN",
        ("PRE_AUTH", _) => "preAuthorization",
        ("PRE_AUTH_CLOSE", _) => "preAuthorizationClose",
        ("PRE_AUTH_CANCEL", _) => "offBatchPreAuthorizationCancel",
        _ => null,
    };

    /// <summary>Kesinti kurtarma: TechPOS son işlemin yanıtını döner.</summary>
    private JsonObject PowerCutRecovery(string? id)
    {
        var reply = Command(id, "POWER_CUT_RECOVERY", _last is null ? "Kurtarılacak işlem yok" : null);
        reply["Pos"] = _last is null
            ? new JsonObject { ["Approved"] = false, ["Status"] = "STATUS_SUCCESS", ["Message"] = "Kurtarılacak işlem yok", ["SlipType"] = "NO_SLIP", ["Printed"] = false }
            : PosOf(_last);
        return reply;
    }

    /// <summary>Ekran açan komutun sonucu (COMMAND_RESULT).</summary>
    private static JsonObject Command(string? id, string command, string? message)
    {
        var reply = Envelope("COMMAND_RESULT", id);
        reply["Command"] = command;
        reply["ResultCode"] = "APPROVED";
        reply["ResultCodeValue"] = 0;
        reply["Message"] = message;
        return reply;
    }

    /// <summary>Terminal bilgisi (lisans açıkça listelemeli).</summary>
    private JsonObject PropertiesInfo(string? id)
    {
        if (Unavailable(needsService: false, needsSetup: false) is { } reason)
        {
            return Error(id, "DEVICE_UNAVAILABLE", reason);
        }
        var reply = Envelope("PROPERTIES_INFO", id);
        reply["PaymentSerialNo"] = PaymentSerialNo;
        reply["MerchantNo"] = MerchantNo;
        reply["TerminalNo"] = TerminalNo;
        reply["BatchNo"] = _batchNo.ToString("D6", CultureInfo.InvariantCulture);
        reply["AppVersion"] = "SIM-10.0";
        reply["ContractVersion"] = 10;
        reply["PaymentSerialNoAvailable"] = true;
        reply["KeysLoaded"] = PosSetupComplete;
        reply["ParamsLoaded"] = PosSetupComplete;
        reply["SetupComplete"] = PosSetupComplete;
        reply["LastEndOfDayDate"] = null;
        reply["LastParamDownloadDate"] = null;
        reply["Mode"] = "ECR";
        return reply;
    }

    /// <summary>İşlemin TechPOS'taki satış türü; satış ailesi dışında null.</summary>
    private static string? SaleTypeOf(Transaction t) => (t.Operation, t.Kind) switch
    {
        ("PRE_AUTH", _) => "OPEN_PRE_AUTH",
        ("PRE_AUTH_CLOSE", _) => "CLOSE_PRE_AUTH",
        ("SALE", "POINTS") => "POINTS_SALE",
        ("SALE", "VARIABLE") => "VAR_INSTALLMENT",
        ("SALE", _) => t.Installment > 1 ? "INSTALLMENT" : "SALE",
        _ => null,
    };

    /// <summary>
    /// Müşteri fişinin düz metin satırları; yalnızca PrintOwner 2 ise. ASK gibi: satır metni alınır, sağdaki boşluk
    /// kırpılır, biçim bilgisi atılır, görsel satırları atlanır; biçime uymayan veri tek elemanlı dizi olarak döner.
    /// </summary>
    private JsonArray? SlipText(string? raw)
    {
        if (options.PrintOwner != 2 || raw is null)
        {
            return null;
        }
        return new JsonArray(SlipLines(raw).Select(line => (JsonNode?)JsonValue.Create(line)).ToArray());
    }

    private static List<string> SlipLines(string raw)
    {
        try
        {
            if (JsonNode.Parse(raw) is not JsonObject { } root || root["lines"] is not JsonArray lines)
            {
                return [raw];
            }
            var result = new List<string>(lines.Count);
            foreach (var item in lines)
            {
                if (item is not JsonObject line)
                {
                    return [raw];
                }
                if (line["format"] is JsonArray format && format.Any(f => f?.ToString() == "BITMAPFILE"))
                {
                    continue;
                }
                if (line["line"] is not JsonValue value || !value.TryGetValue<string>(out var text))
                {
                    return [raw];
                }
                result.Add(text.TrimEnd());
            }
            return result;
        }
        catch (JsonException)
        {
            return [raw];
        }
    }

    /// <summary>TechPOS'un fiş verisi: cihaz serbest fiş isteğinin gövdesi (FONT1 32, FONT2 48 sütun, boşluklarla hizalı).</summary>
    private string Slip(Transaction t, string copy)
    {
        var lines = new List<(string Format, string Text)>();
        void Big(string text) => lines.Add(("FONT1", Center(text, 32)));
        void Line(string text) => lines.Add(("FONT2", text));
        void Pair(string left, string right) => Line(left + right.PadLeft(Math.Max(0, 48 - left.Length)));
        void Center2(string text) => Line(Center(text, 48));

        var at = t.CompletedAt ?? DateTimeOffset.Now;
        lines.Add(("BITMAPFILE", "logo.bmp"));
        Big("PAYERA SİMÜLATÖR");
        Center2("ATAŞEHİR / İSTANBUL");
        Line("");
        Pair(at.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), at.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
        Pair($"İŞYERİ: {MerchantNo}", $"TERMİNAL: {TerminalNo}");
        Pair($"İŞLEM NO: {t.ProcessNumber ?? "-"}", $"BATCH: {_batchNo:D6}");
        Line("");
        Big(Title(t));
        Center2("000000******1234");
        Line("");
        Big((t.Amount / 100m).ToString("N2", Turkish) + " TL");
        if (t.Installment > 1)
        {
            Center2($"{t.Installment} TAKSİT");
        }
        Line("");
        if (t.Outcome == "APPROVED")
        {
            Pair($"ONAY KODU: {t.AuthCode}", $"RRN: {t.Rrn}");
            Center2("İŞLEM ONAYLANMIŞTIR");
        }
        else
        {
            Center2($"İŞLEM ONAYLANMADI ({t.ErrorCode})");
        }
        Line("");
        Center2(copy);
        Center2("MALİ DEĞERİ YOKTUR");
        return SlipJson(lines);
    }

    private static string SlipJson(IEnumerable<(string Format, string Text)> lines) => new JsonObject
    {
        ["lines"] = new JsonArray(lines.Select(l => (JsonNode)new JsonObject
        {
            ["format"] = l.Format == "BITMAPFILE" ? new JsonArray("BITMAPFILE") : new JsonArray(l.Format, l.Format == "FONT1" ? "BOLD" : "NORMAL"),
            ["line"] = l.Text,
        }).ToArray()),
    }.ToJsonString(Wire);

    private static string Title(Transaction t) => (t.Operation, t.Kind) switch
    {
        ("PRE_AUTH", _) => "ÖN PROVİZYON",
        ("PRE_AUTH_CLOSE", _) => "ÖN PROV. KAPAMA",
        ("PRE_AUTH_CANCEL", _) => "ÖN PROV. İPTAL",
        ("VOID", _) => "İPTAL",
        ("REFUND", _) => "İADE",
        (_, "POINTS") => "PUANLI SATIŞ",
        (_, "VARIABLE") => "TAKSİTLİ SATIŞ",
        _ when t.Installment > 1 => "TAKSİTLİ SATIŞ",
        _ => "SATIŞ",
    };

    private static string Center(string text, int width) =>
        text.Length >= width ? text : new string(' ', (width - text.Length) / 2) + text;

    // ------------------------------------------------------------------ Sonuç sorgusu

    /// <summary>
    /// <c>RESULT { Reference, Wait }</c>: <c>Wait</c> (0 ile 30 sn) verilirse yürüyen işin bitişi o kadar beklenir; süre
    /// dolarsa aynı alanlarla <c>PENDING</c> döner. <c>Wait</c> verilmezse süren işlem <c>IN_PROGRESS</c> alır.
    /// </summary>
    private async Task ResultQueryAsync(string? id, string clientId, JsonObject message, Func<JsonObject, Task> send)
    {
        TimeSpan? wait = null;
        if (message["Wait"] is { } node)
        {
            // Sayı ya da sayı metni olmalı (org.json optDouble gibi).
            var seconds = node is JsonValue value
                ? value.TryGetValue<double>(out var number) ? number
                : value.TryGetValue<string>(out var text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed
                : double.NaN
                : double.NaN;
            if (double.IsNaN(seconds) || seconds is < 0 or > MaxResultWaitSec)
            {
                await send(Error(id, "INVALID_REQUEST", $"Wait 0 ile {MaxResultWaitSec} saniye arasında olmalı"));
                return;
            }
            wait = TimeSpan.FromSeconds(seconds);
        }

        var key = Key(clientId, Text(message, "Reference") ?? "");
        if (!_transactions.TryGetValue(key, out var transaction))
        {
            await send(Error(id, "NOT_FOUND", "Bu referansla işlem yok"));
            return;
        }
        if (transaction.Outcome is not null)
        {
            await send(ResultOf(id, transaction));
            return;
        }
        if (wait is not { } limit)
        {
            await send(Error(id, "IN_PROGRESS", "İşlem sürüyor"));
            return;
        }
        if (limit > TimeSpan.Zero && _running.TryGetValue(key, out var running))
        {
            try
            {
                await running.Task.WaitAsync(limit);
            }
            catch (Exception error) when (error is TimeoutException or TaskCanceledException)
            {
                // Süre doldu: işlem sürüyor.
            }
        }
        // İş bu arada bittiyse saklanan sonuç dönülür.
        var latest = _transactions.GetValueOrDefault(key) ?? transaction;
        await send(ResultOf(id, latest, pending: latest.Outcome is null));
    }

    // ------------------------------------------------------------------ Terminal komutları

    private async Task EndOfDayAsync(string? id, JsonObject message, Func<JsonObject, Task> send)
    {
        var reference = Truncate(Text(message, "Reference"), MaxReference);
        if (!options.EndOfDayRemoteEnabled)
        {
            await send(Error(id, "OPERATION_NOT_ALLOWED", "Gün sonu harici uygulamaya kapalı"));
            return;
        }
        await ExclusiveAsync(id, "END_OF_DAY", needsSetup: true, send, () => EndOfDay(id, message, reference));
    }

    private async Task PrintLastReceiptAsync(string? id, JsonObject message, Func<JsonObject, Task> send)
    {
        var copyType = Int(message, "CopyType", 0);
        if (copyType is < 0 or > 2)
        {
            await send(Error(id, "INVALID_REQUEST", "CopyType 0, 1 ya da 2 olmalı"));
            return;
        }
        await ExclusiveAsync(id, "PRINT_LAST_RECEIPT", needsSetup: true, send, () =>
        {
            var reply = Envelope("COMMAND_RESULT", id);
            reply["Command"] = "PRINT_LAST_RECEIPT";
            reply["ResultCode"] = _last is null ? "ERROR" : "APPROVED";
            reply["ResultCodeValue"] = _last is null ? 8 : 0;
            reply["Message"] = _last is null ? "Basılacak fiş yok" : null;
            reply["Printed"] = _last is not null;
            reply["Pos"] = _last is null ? null : PosOf(_last, printed: true);
            return reply;
        });
    }

    /// <summary>Ekran açan komut: lisans izni, cihaz durumu, tek şerit; sonra TechPOS'un yanıtı.</summary>
    private async Task ExclusiveAsync(string? id, string name, bool needsSetup, Func<JsonObject, Task> send, Func<JsonObject> run)
    {
        if (!Allows(name))
        {
            await send(NotAllowed(id, name));
            return;
        }
        if (Unavailable(needsSetup: needsSetup) is { } reason)
        {
            await send(Error(id, "DEVICE_UNAVAILABLE", reason));
            return;
        }
        if (!_lane.Wait(0))
        {
            await send(Error(id, "DEVICE_BUSY", "Cihazda başka bir işlem yürüyor"));
            return;
        }
        try
        {
            await Task.Delay(options.HostDelay);
            await send(run());
            options.Log($"→ {name}");
        }
        finally
        {
            _lane.Release();
        }
    }

    private JsonObject EndOfDay(string? id, JsonObject message, string? reference)
    {
        // Açık batch'in toplamları: iptal edilen işlem hiç sayılmaz, iade eksi tarafa yazılır.
        // Ön provizyon açma tutar çekmediği için toplama girmez. Gün sonundan sonra batch boşalır.
        List<Transaction> positive, negative;
        lock (_batchLock)
        {
            var counted = _batch.Where(t => !_voided.Contains(t.Id)).ToList();
            positive = counted.Where(t => t.Operation is "SALE" or "PRE_AUTH_CLOSE").ToList();
            negative = counted.Where(t => t.Operation is "REFUND").ToList();
            _batch.Clear();
            _voided.Clear();
        }
        var batchNo = _batchNo.ToString("D6", CultureInfo.InvariantCulture);
        var zNo = Text(message, "ZNo") ?? "0001";
        var reply = Envelope("END_OF_DAY_RESULT", id);
        reply["Reference"] = reference;
        reply["Approved"] = true;
        reply["Status"] = "STATUS_SUCCESS";
        reply["Message"] = "GÜN SONU BAŞARILI";
        reply["ResponseCode"] = "00";
        reply["BatchNo"] = batchNo;
        reply["ZNo"] = zNo;
        reply["TransDateTime"] = DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        reply["Totals"] = new JsonArray(new JsonObject
        {
            ["CurrencyCode"] = "0949",
            ["PositiveAmount"] = positive.Sum(t => t.Amount),
            ["PositiveCount"] = positive.Count,
            ["NegativeAmount"] = negative.Sum(t => t.Amount),
            ["NegativeCount"] = negative.Count,
        });
        // Gün sonu fişi yalnızca fişi harici uygulama basıyorsa döner, TechPOS'un verdiği haliyle.
        reply["SlipData"] = options.PrintOwner == 2 ? EndOfDaySlip(batchNo, zNo, positive, negative) : null;
        _batchNo++;
        return reply;
    }

    private static string EndOfDaySlip(string batchNo, string zNo, List<Transaction> positive, List<Transaction> negative)
    {
        static string Money(long kurus) => (kurus / 100m).ToString("N2", Turkish) + " TL";
        static (string, string) Pair(string left, string right) => ("FONT2", left + right.PadLeft(Math.Max(0, 48 - left.Length)));
        var now = DateTime.Now;
        return SlipJson(
        [
            ("FONT1", Center("GÜN SONU RAPORU", 32)),
            ("FONT2", Center("PAYERA SİMÜLATÖR", 48)),
            ("FONT2", ""),
            Pair(now.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)),
            Pair($"BATCH: {batchNo}", $"Z NO: {zNo}"),
            ("FONT2", ""),
            Pair($"SATIŞ ({positive.Count})", Money(positive.Sum(t => t.Amount))),
            Pair($"İADE ({negative.Count})", Money(negative.Sum(t => t.Amount))),
            ("FONT2", ""),
            ("FONT2", Center("GÜN SONU BAŞARILI", 48)),
        ]);
    }

    /// <summary>
    /// TechPOS'ta işlem sorgusu. ASK'dan geçen işlem <c>Reference</c> ile gösterilir (TechPOS numarası kayıttan bulunur);
    /// fişten okunan numara <c>ProcessOrReferenceNumber</c> ile verilir. Yanıt <c>RESULT</c> ile aynı alanlardır.
    /// </summary>
    private JsonObject CheckTransaction(string? id, string clientId, JsonObject message)
    {
        var reference = Text(message, "Reference");
        var stored = reference is null ? null : _transactions.GetValueOrDefault(Key(clientId, reference));
        if (reference is not null && stored is null)
        {
            return Error(id, "NOT_FOUND", "Bu referansla işlem yok");
        }
        var number = Text(message, "ProcessOrReferenceNumber") ?? stored?.ProcessNumber ?? stored?.Rrn;
        if (number is null)
        {
            return stored is not null
                ? Error(id, "NOT_FOUND", "İşlemin ödeme uygulamasında numarası yok")
                : Error(id, "INVALID_REQUEST", "Reference ya da ProcessOrReferenceNumber gerekli");
        }
        number = number.Trim();
        if (number.Length is 0 or > MaxPosReference)
        {
            return Error(id, "INVALID_REQUEST", $"ProcessOrReferenceNumber 1 ile {MaxPosReference} karakter arasında olmalı");
        }
        if (!Allows("CHECK_TRANSACTION"))
        {
            return NotAllowed(id, "CHECK_TRANSACTION");
        }
        // Yalnızca okuyan sorgu: kurulum eksikken de yanıtlanır.
        if (Unavailable(needsSetup: false) is { } reason)
        {
            return Error(id, "DEVICE_UNAVAILABLE", reason);
        }

        // TechPOS'un sorgu yanıtı.
        var found = _transactions.Values.FirstOrDefault(t => t.Outcome is not null && (t.Rrn == number || t.ProcessNumber == number));
        var status = found?.Outcome ?? "FAILED";
        var approved = status == "APPROVED";
        var reply = Envelope("RESULT", id);
        reply["Reference"] = stored?.Reference;
        reply["TransactionId"] = stored?.Id;
        reply["Operation"] = stored?.Operation;
        reply["SaleType"] = stored is null ? null : SaleTypeOf(stored);
        reply["Status"] = status;
        reply["Amount"] = approved && found!.Amount > 0 ? found.Amount : stored?.Amount ?? 0;
        reply["CurrencyCode"] = stored?.CurrencyCode;
        reply["Installment"] = found?.Installment ?? 0;
        reply["AuthCode"] = found?.AuthCode;
        reply["CompletedAt"] = stored?.CompletedAt?.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        reply["ErrorCode"] = approved ? null : found?.ErrorCode;
        reply["ErrorMessage"] = approved ? null : Truncate(found?.ErrorMessage ?? "İşlem bulunamadı", MaxErrorMessage);
        reply["Printed"] = false;
        reply["SlipText"] = SlipText(found?.CustomerSlip);
        reply["Pos"] = found is null
            ? new JsonObject { ["Approved"] = false, ["Status"] = "STATUS_ERROR", ["Message"] = "İşlem bulunamadı", ["SlipType"] = "NO_SLIP", ["Printed"] = false }
            : PosOf(found);
        return reply;
    }

    /// <summary>Bankalar: TechPOS'un acquirerList yanıtı olduğu gibi; etkin olmayan banka da listelenir.</summary>
    private JsonObject AcquirerList(string? id)
    {
        if (!Allows("ACQUIRER_LIST"))
        {
            return NotAllowed(id, "ACQUIRER_LIST");
        }
        if (Unavailable(needsSetup: false) is { } reason)
        {
            return Error(id, "DEVICE_UNAVAILABLE", reason);
        }
        (string Id, string Name, bool IsDefault, bool IsActive)[] banks =
        [
            ("0001", "Payera Test Bankası", true, true),
            ("0002", "Örnek Banka A", false, true),
            ("0003", "Örnek Banka B", false, true),
            ("0099", "Kapalı Banka (test)", false, false),
        ];
        var reply = Envelope("ACQUIRER_LIST", id);
        reply["Approved"] = true;
        reply["Status"] = "STATUS_SUCCESS";
        reply["Message"] = null;
        reply["Acquirers"] = new JsonArray(banks.Select(b => (JsonNode)new JsonObject
        {
            ["AcquirerId"] = b.Id,
            ["Name"] = b.Name,
            ["TerminalNo"] = new JsonArray(JsonValue.Create(TerminalNo)),
            ["MerchantNo"] = MerchantNo,
            ["IsDefault"] = b.IsDefault,
            ["IsActive"] = b.IsActive,
        }).ToArray());
        return reply;
    }

    // ------------------------------------------------------------------ Yardımcılar

    private static JsonObject Event(string? id, int code, string status, string? stage, string message)
    {
        var reply = Envelope("EVENT", id);
        reply["Stage"] = stage;
        reply["Status"] = status;
        reply["StatusCode"] = code;
        reply["Message"] = message;
        return reply;
    }

    private static JsonObject Error(string? id, string code, string message)
    {
        var reply = Envelope("ERROR", id);
        reply["Code"] = code;
        reply["Message"] = message;
        return reply;
    }

    private static JsonObject Envelope(string type, string? id) => new() { ["Type"] = type, ["MessageId"] = id };

    private static string Key(string clientId, string reference) => $"{clientId}|{reference}";

    private static string? Truncate(string? text, int max) => text is { } t && t.Length > max ? t[..max] : text;

    /// <summary>Alan yoksa ya da JSON null ise null; sayı ve mantıksal değer metne çevrilir (org.json gibi).</summary>
    private static string? Text(JsonObject message, string name) =>
        message[name] is JsonValue value ? value.ToString() : null;

    /// <summary>Tam sayı; sayı olmayan ya da kesirli değer en yakın alt tam sayıya (org.json optLong gibi).</summary>
    private static long? Long(JsonObject message, string name) => message[name] switch
    {
        JsonValue value when value.TryGetValue<long>(out var number) => number,
        JsonValue value when value.TryGetValue<double>(out var real) && !double.IsNaN(real) => (long)real,
        JsonValue value when value.TryGetValue<string>(out var text) && long.TryParse(text, CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => null,
    };

    private static int Int(JsonObject message, string name, int fallback) =>
        Long(message, name) is { } value && value is >= int.MinValue and <= int.MaxValue ? (int)value : fallback;

    /// <summary>Dize dışındaki açılan parantezleri sayar; 32 düzeyi aşan metin ayrıştırılmadan reddedilir (ASK gibi).</summary>
    private static bool TooDeep(string text)
    {
        var depth = 0;
        var inString = false;
        var escaped = false;
        foreach (var c in text)
        {
            if (escaped) { escaped = false; continue; }
            if (inString)
            {
                if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"')
            {
                inString = true;
            }
            else if (c is '{' or '[')
            {
                if (++depth > MaxNesting) return true;
            }
            else if (c is '}' or ']')
            {
                depth--;
            }
        }
        return false;
    }

    private sealed class Session
    {
        /// <summary>HELLO ile doğrulanan istemci; doğrulanmadıysa null.</summary>
        public string? ClientId { get; set; }

        /// <summary>Bu oturumda reddedilen lisans denemesi.</summary>
        public int FailedHellos { get; set; }

        /// <summary>Geçerli HELLO geldiğinde çağrılır; REST'te bağlantı tutulmadığı için boştur.</summary>
        public Action? OnAuthenticated { get; init; }
    }

    private sealed record Transaction(
        string Id,
        string Operation,
        string Kind,
        string Reference,
        long Amount,
        string CurrencyCode,
        int Installment,
        string? OriginalReference,
        string? ReferenceNumber,
        string? AcquirerId,
        string? ZNo,
        string? RNo,
        string? InvoiceNo,
        string? Description,
        string? Metadata)
    {
        /// <summary>null: işlem sürüyor.</summary>
        public string? Outcome { get; init; }
        /// <summary>İptalde: asıl işlem ön provizyon ya da kapaması mı.</summary>
        public bool VoidsPreAuth { get; init; }
        public string? ErrorCode { get; init; }
        /// <summary>Onaylanmayan işlemde TechPOS'un iletisi, yoksa ASK'nın açıklaması.</summary>
        public string? ErrorMessage { get; init; }
        public string? AuthCode { get; init; }
        public string? Rrn { get; init; }
        public string? ProcessNumber { get; init; }
        public DateTimeOffset? CompletedAt { get; init; }
        public bool Printed { get; init; }
        /// <summary>TechPOS'un müşteri fişi (serbest fiş gövdesi); TechPOS'a ulaşmayan işlemde yok.</summary>
        public string? CustomerSlip { get; init; }
        /// <summary>TechPOS'un işyeri fişi.</summary>
        public string? MerchantSlip { get; init; }
    }
}
