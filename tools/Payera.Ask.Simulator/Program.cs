// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Globalization;
using System.Reflection;
using System.Text;
using Payera.Ask.Simulator;

// Kullanım:  dotnet run --project tools/Payera.Ask.Simulator [-- seçenekler]
//   --port 9000                     Dinlenecek port (TCP soket)
//   --rest-port 9200                Yerel REST kanalını da aç (POST /v1/messages)
//   --discovery-port 9001           Cihaz bulma sorularının UDP portu (varsayılan 9001)
//   --no-discovery                  Cihaz bulma sorularını yanıtlama (ASK 1.0.4 öncesi gibi)
//   --operations SALE,VOID,REFUND   Kısıtlı lisans: yalnızca bu işlemler
//   --print-owner 2                 TSM PrintOwner: 1 cihaz basar, 2 fişi harici uygulama basar (SlipText), 3 kimse
//   --eod-remote-off                TSM'de uzaktan gün sonu kapalı (END_OF_DAY → OPERATION_NOT_ALLOWED)
//   --card-wait 60                  TSM CardWaitTimeoutSec
//   --license-valid-to 2026-12-31   Lisans bitiş günü (verilmezse süresiz)
//   --grace-days 7                  Bitişten sonra tolerans günü
//   --out-of-service [NEDEN]        Launcher cihazı hizmet dışı bildirdi (kip 2; NEDEN: STATUS, MERCHANT, NTP...)
//   --locked                        Güvenlik kilidi (kip 4)
//   --pos-down                      TechPOS bağlı değil
//   --pos-setup-incomplete          TechPOS kurulumu tamam değil
// Örnek uygulamada "Wi-Fi / Ethernet" seçip 127.0.0.1:9000'e, istemci "dev", lisans "dev-license" ile bağlanın.

// Windows konsolu varsayılan olarak UTF-8 değildir; Türkçe karakterler ve oklar bozulmasın.
Console.OutputEncoding = Encoding.UTF8;

// Seçeneğin hemen ardındaki değer; ardından başka bir seçenek geliyorsa değer yok sayılır.
string? Value(string name) => args.SkipWhile(a => a != name).Skip(1).Take(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
bool Flag(string name) => args.Contains(name);

var port = int.TryParse(Value("--port"), out var p) ? p : 9000;
int? restPort = Flag("--rest-port") ? (int.TryParse(Value("--rest-port"), out var r) ? r : 9200) : null;
int? discoveryPort = Flag("--no-discovery") ? null : int.TryParse(Value("--discovery-port"), out var d) ? d : 9001;
var operations = Value("--operations")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var printOwner = int.TryParse(Value("--print-owner"), out var owner) && owner is >= 1 and <= 3 ? owner : 1;
var cardWait = int.TryParse(Value("--card-wait"), out var wait) ? Math.Clamp(wait, 10, 600) : 60;
DateOnly? validTo = DateOnly.TryParseExact(Value("--license-valid-to"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
    ? date
    : null;
var graceDays = int.TryParse(Value("--grace-days"), out var grace) ? grace : 0;

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Cancel();
};

var options = new SimulatorOptions
{
    Port = port,
    RestPort = restPort,
    DiscoveryPort = discoveryPort,
    Operations = operations is { Length: > 0 } ? operations : null,
    PrintOwner = printOwner,
    EndOfDayRemoteEnabled = !Flag("--eod-remote-off"),
    CardWaitTimeoutSec = cardWait,
    LicenseValidTo = validTo,
    LicenseGraceDays = graceDays,
    Log = line => Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {line}"),
};
var simulator = new AskSimulator(options)
{
    OutOfService = Flag("--out-of-service") ? Value("--out-of-service") ?? "STATUS" : null,
    SecurityLock = Flag("--locked"),
    PosConnected = !Flag("--pos-down"),
    PosSetupComplete = !Flag("--pos-setup-incomplete"),
};

// Ürün kimliği Directory.Build.props'tan derlemeye gömülür.
var assembly = typeof(AskSimulator).Assembly;
var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
var company = assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company;

var device = (simulator.SecurityLock, simulator.OutOfService, simulator.PosConnected, simulator.PosSetupComplete) switch
{
    (true, _, _, _) => "güvenlik kilidi (kip 4)",
    (_, { } reason, _, _) => $"hizmet dışı, neden {reason} (kip 2)",
    (_, _, false, _) => "TechPOS bağlı değil (kip 2, POS_DOWN)",
    (_, _, _, false) => "TechPOS kurulumu eksik (kip 2, POS_DOWN)",
    _ => "hizmette (kip 1)",
};

Console.WriteLine($"""
    Payera ASK Simülatörü · Sürüm {version} · ASK {options.AppVersion} gibi davranır (protokol sürümü 2)
    {company} ürünüdür. Bu bir örnek uygulamadır.
    ------------------------------------------------------------------
    Port:      {port}{(restPort is { } rest ? $" · REST http://127.0.0.1:{rest}/v1/messages" : "")}{(discoveryPort is { } udp ? $" · cihaz bulma UDP {udp}" : "")}
    Lisans:    istemci "dev", anahtar "dev-license", {(validTo is { } end ? $"{end:yyyy-MM-dd} tarihine kadar, tolerans {graceDays} gün" : "süresiz")}
    İşlemler:  {(operations is { Length: > 0 } ? string.Join(", ", operations) : "hepsi")}
    Fiş:       PrintOwner {printOwner} ({printOwner switch { 2 => "fişi harici uygulama basar, SlipText döner", 3 => "kimse basmaz", _ => "cihaz basar" }})
    Gün sonu:  {(options.EndOfDayRemoteEnabled ? "harici uygulamaya açık" : "harici uygulamaya kapalı")}
    Cihaz:     {device}
    Sonuçlar tutarın kuruş hanesine göre:
      ,51 reddedildi   ,52 zaman aşımı   ,53 vazgeçildi   ,54 belirsiz   diğer onaylandı
    Durdurmak için Ctrl+C.

    """);

try
{
    await simulator.RunAsync(stop.Token);
}
catch (IOException error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
return 0;
