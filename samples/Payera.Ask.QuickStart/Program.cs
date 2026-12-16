// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using Payera.Ask.Client;
using Payera.Ask.Client.Transport;

// En kısa doğru entegrasyon (ASK 0.2.3, protokol 2). .NET 8 ve .NET Framework 4.8 için derlenir; ikisinde de aynı kod.
//
// Önce simülatörü açın (cihaz yerine geçer):
//   dotnet run --project tools/Payera.Ask.Simulator -- --rest-port 9200
// Sonra bağlantı yolunu seçerek çalıştırın:
//   dotnet run --project samples/Payera.Ask.QuickStart -f net8.0 -- tcp 127.0.0.1 9000 125,50    Wi-Fi / Ethernet
//   dotnet run --project samples/Payera.Ask.QuickStart -f net8.0 -- usb                           USB kablo (adb)
//   dotnet run --project samples/Payera.Ask.QuickStart -f net8.0 -- usb PAX123456                 USB, birden çok cihazdan biri (seri no)
//   dotnet run --project samples/Payera.Ask.QuickStart -f net8.0 -- bt COM5                       Bluetooth (eşleşmiş cihazın portu)
//   dotnet run --project samples/Payera.Ask.QuickStart -f net8.0 -- rest 127.0.0.1 9200           Yerel REST (HTTP)
//   (.NET Framework için -f net48)

// Türkçe karakterler konsolda bozulmasın (.NET Framework konsolu varsayılan olarak UTF-8 değildir).
Console.OutputEncoding = System.Text.Encoding.UTF8;

var kind = args.ElementAtOrDefault(0) ?? "tcp";
var target = args.ElementAtOrDefault(1);
// Tutar "125,50" ya da "125.50" yazılabilir. Kültürsüz okuma en-US makinede "125,50"yi 12550 sayar: tutarı her zaman
// açık bir kültürle okuyun.
var amountText = args.ElementAtOrDefault(kind == "tcp" || kind == "rest" ? 3 : 2)?.Replace(',', '.');
// Okunamayan tutar varsayılana düşmez: ödeme yanlış tutarla gitmesin diye durulur.
decimal amount = 125.50m;
if (amountText is not null && !(decimal.TryParse(amountText, System.Globalization.NumberStyles.AllowDecimalPoint,
        System.Globalization.CultureInfo.InvariantCulture, out amount) && amount > 0))
{
    Console.WriteLine($"Tutar okunamadı: {amountText}. Binlik ayırıcı kullanmadan yazın, ör. 1250,50");
    return;
}
int Port(int fallback) => int.TryParse(args.ElementAtOrDefault(2), out var p) ? p : fallback;

// 1. Bağlantı yolu. Yalnızca bu satır değişir; kodun geri kalanı her yolda aynıdır.
IAskTransport transport = kind switch
{
    "usb" => new AdbUsbTransport(deviceSerial: target),                         // adb forward otomatik
    "bt" => new BluetoothTransport(target ?? "COM5"),                            // BluetoothTransport.ListPorts()
    "rest" => new RestTransport(target ?? "127.0.0.1", Port(RestTransport.DefaultPort)),
    _ => new TcpTransport(target ?? "127.0.0.1", Port(TcpTransport.DefaultPort)),
};

// 2. İstemci: uygulama boyunca TEK örnek. Lisans TSM'de entegratöre tanımlıdır; "dev" yalnızca geliştirme cihazında geçer.
var client = new AskClient(transport, new AskCredentials("dev", "dev-license"));
try
{
    // 3. Bağlan: lisans doğrulanır, izinli işlemler gelir. Lisans her istekte yeniden denetlenir.
    var device = await client.ConnectAsync();
    var status = await client.GetStatusAsync();
    Console.WriteLine($"Bağlandı ({transport.Description}): {device.DeviceSerial}, ASK {status.AppVersion}, " +
                      $"ödeme alınabilir: {status.CanSell}, izinli işlem: {device.Operations.Count}");

    // 4. Satış. Reference sizin fiş/sipariş no'nuz olmalı ve tekrar denemede DEĞİŞMEMELİ (çift çekime karşı koruma).
    var request = new SaleRequest($"FIS-{DateTime.Now:yyMMddHHmmss}", Money.FromLira(amount))
    {
        Description = "Kasa 1",                      // en fazla 120 karakter; kart ya da kişisel veri koymayın
    };
    // Aşamalar geldiği sırayla yazılsın: Progress<T> arayüzsüz uygulamada bildirimleri iş parçacığı havuzuna dağıtır ve sıra
    // karışabilir. Arayüzde (WinForms, WPF) Progress<T> sırayı korur; konsolda ve serviste doğrudan IProgress kullanın.
    var progress = new ConsoleProgress();

    try
    {
        var result = await client.SaleAsync(request, progress);

        // Kesin sonuç. Onaylı olmayabilir: Status'a bakın.
        Console.WriteLine(result.IsApproved
            ? $"Onaylandı. Onay kodu {result.AuthCode}, işlem {result.TransactionId}"
            : $"Onaylanmadı: {result.Status} ({result.ErrorCode}) {result.ErrorMessage}");

        // TechPOS'un yanıtının tamamı: mutabakat ve kendi kaydınız için saklayın (kart no maskelidir).
        if (result.Pos is { } pos)
        {
            Console.WriteLine($"  TechPOS: RRN {pos.Rrn}, işlem no {pos.ProcessNumber}, batch {pos.BatchNo}, " +
                              $"kart {pos.MaskedPan}, banka {pos.AcquirerId}, terminal {pos.TerminalNo}");
        }

        // Fişi siz basıyorsanız (TSM PrintOwner 2) müşteri fişi düz metin satırları olarak gelir.
        foreach (var line in result.SlipText ?? [])
        {
            Console.WriteLine($"  | {line}");
        }
    }
    catch (AskErrorException error)
    {
        // Cihaz isteği almadı: çekim yok. Code'a göre davranın (DEVICE_BUSY, DEVICE_UNAVAILABLE, DUPLICATE_REFERENCE,
        // OPERATION_NOT_ALLOWED...). Lisans kodları her istekte gelebilir: AskErrorCodes.IsLicenseProblem(error.Code).
        Console.WriteLine($"İşlem yapılmadı: {error.Code} {error.Message}");
    }
    catch (PaymentInterruptedException interrupted)
    {
        // Komut gitti, sonuç gelmedi: çekim olmuş olabilir. Yeni satış AÇMAYIN, sonucu kurtarın.
        // RecoverPaymentAsync yeniden bağlanır, işlem sürüyorsa bitmesini bekler.
        Console.WriteLine("Bağlantı koptu, sonuç getiriliyor…");
        var recovered = await client.RecoverPaymentAsync(interrupted.Reference);
        Console.WriteLine($"Sonuç: {recovered.Status}");
    }

    // 5. Gün sonu (isteğe bağlı, lisansta END_OF_DAY varsa): batch kapanır, toplamlar gelir.
    if (device.Supports(AskOperations.EndOfDay))
    {
        var endOfDay = await client.EndOfDayAsync(reference: $"GS-{DateTime.Now:yyMMdd}");
        foreach (var total in endOfDay.Totals)
        {
            Console.WriteLine($"Gün sonu {endOfDay.Reference}: {total.PositiveCount} satış, {total.PositiveAmount}");
        }
    }
}
catch (AskConnectionException error)
{
    // Cihaza ulaşılamadı: IP/port, kablo, eşleşme ya da cihazda kanalın açık olması (TSM EnabledChannels).
    Console.WriteLine($"Bağlanılamadı: {error.Message}");
}
catch (AskErrorException error)
{
    // Cihaz reddetti: yanlış lisans (bağlanırken), izin verilmeyen işlem, NOT_FOUND (kurtarmada: komut cihaza ulaşmamış)...
    Console.WriteLine($"Cihaz reddetti: {error.Message} (kod {error.Code})");
}
catch (AskException error)
{
    // Diğer kütüphane hataları: zaman aşımı, okunamayan yanıt.
    Console.WriteLine($"Hata: {error.Message}");
}
finally
{
    await client.DisposeAsync();
}

/// <summary>Aşamayı geldiği anda, aynı iş parçacığında yazar: sıra korunur.</summary>
internal sealed class ConsoleProgress : IProgress<PaymentStage>
{
    public void Report(PaymentStage value) => Console.WriteLine($"  … {value}");
}
