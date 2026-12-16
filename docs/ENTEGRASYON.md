# Entegrasyon kılavuzu

> Payera ASK Örnek Uygulama · Sürüm 1.0.3 · [Ana sayfa](../README.md)

Kendi satış ya da kasa yazılımınızı Payera cihazındaki **Ara Satış Katmanı (ASK)** ile konuşturmak için gerekenler: kütüphaneyi ekleme, bağlanma, satış, hataları ele alma ve çift çekimi önleyen kurallar. Kod örnekleri C# içindir; başka bir dil kullanıyorsanız [Diğer diller](#diğer-diller) bölümüne bakın.

```
 Sizin uygulamanız (HSU)                      Payera Android cihazı
┌───────────────────────┐   TCP (Wi-Fi/LAN)   ┌──────────────┐  AIDL  ┌─────────┐
│  Payera.Ask.Client    │ ──────────────────► │  Ara Satış   │ ─────► │ TechPOS │ ─► Banka
│  (bu depodaki kütüph.)│   ya da USB (adb)   │  Katmanı ASK │ ◄───── │         │
└───────────────────────┘ ◄────────────────── └──────────────┘        └─────────┘
```

Kütüphane satış, ön provizyon, iptal, iade, sorgu, gün sonu ve TechPOS'un diğer bütün komutlarını yapar, TechPOS'un yanıtını tam olarak döner. Cihazda **ASK 0.2.3 veya üstü** (protokol sürümü 2) gerekir.

Başlamadan önce:

- Lisansınız ve cihaz ayarları hazır olmalı: [Cihaza bağlanma](BAGLANTI.md).
- Cihazınız yoksa [simülatörle](UYGULAMA.md#simülatör-cihaz-olmadan-deneme) çalışabilirsiniz.
- En kısa çalışan örnek: [`samples/Payera.Ask.QuickStart`](../samples/Payera.Ask.QuickStart) (arayüzsüz, tek dosya: bağlan, satış, hatalar, kurtarma, gün sonu).
- Terimler (HSU, ASK, TechPOS, TSM...): [Sözlük](#sözlük).

**Bu belgede**

1. [Kütüphaneyi ekleyin](#1-kütüphaneyi-ekleyin)
2. [Bağlanın](#2-bağlanın)
3. [Satış yapın](#3-satış-yapın) · [TechPOS metotları](#techpos-metotları)
4. [Hataları doğru ele alın](#4-hataları-doğru-ele-alın) · [Altın kurallar](#altın-kurallar)

Ayrıca: [Diğer çağrılar](#diğer-çağrılar) · [Fiş](#fiş) · [Bağlantı koparsa, uygulama kapanırsa](#bağlantı-koparsa-uygulama-kapanırsa) · [Ayarlar](#ayarlar) · [.NET Framework ve WinForms örneği](#net-framework-ve-winforms-örneği) · [Diğer diller](#diğer-diller) · [Sözlük](#sözlük)

---

## 1. Kütüphaneyi ekleyin

Hazır paketteki `Entegrasyon/Payera.Ask.Client.<sürüm>.nupkg`'yi kurun (Visual Studio: Araçlar → NuGet Paket Yöneticisi → Paket kaynakları → klasörü ekleyin; ya da `dotnet add package Payera.Ask.Client --source <klasör>`). Kaynak koddan çalışıyorsanız `src/Payera.Ask.Client` projesine referans verin. Kütüphane iki hedef için derlenir:

| Projeniz | Kullanılan derleme | Not |
|---|---|---|
| .NET 8, 9, 10 (WinForms, WPF, MAUI, Avalonia, konsol, servis) | `net8.0` | |
| .NET Framework 4.6.2 – 4.8.1 (WinForms, WPF, Windows servisi) | `netstandard2.0` | Projenizde **`<LangVersion>9.0</LangVersion>`** ya da üstü gerekir (Visual Studio 2019 16.8+ / 2022): .NET Framework'ün varsayılanı C# 7.3'tür ve kütüphanenin `init` özelliklerini (`new SaleRequest(...) { Installment = 3 }`) derleyemez (`CS8370`). Microsoft'un uyumluluk paketleri (System.Text.Json, Channels, Bcl.AsyncInterfaces) kendiliğinden gelir. `LicenseTerm.ValidTo` burada `DateTime`'dır. |

.NET dışı diller (Java, Kotlin, Node.js, Delphi, Python...) kütüphaneyi kullanmaz, protokolü doğrudan konuşur: [Diğer diller](#diğer-diller).

## 2. Bağlanın

Kod her bağlantı yolunda aynıdır; yalnızca `AskClient`'a verilen taşıma (`IAskTransport`) değişir. Hangi yolu seçeceğiniz ve cihazda ne gerektiği: [Cihaza bağlanma](BAGLANTI.md#hangi-bağlantıyı-seçmeliyim).

```csharp
using Payera.Ask.Client;
using Payera.Ask.Client.Transport;

// Uygulama boyunca TEK örnek tutun; her ödemede yeniden oluşturmayın.
var client = new AskClient(
    new TcpTransport("192.168.1.50"),                   // Wi-Fi / LAN
    // new AdbUsbTransport(),                           // ya da USB kablo
    // new BluetoothTransport("COM5"),                  // ya da Bluetooth (eşleşmiş cihazın seri portu)
    // new RestTransport("192.168.1.50"),               // ya da yerel REST (HTTP, port 9200)
    new AskCredentials("acme-pos", "<lisans-anahtarınız>"));

DeviceInfo device = await client.ConnectAsync();
Console.WriteLine($"Bağlandı: {device.DeviceSerial}");
```

`ConnectAsync` TCP bağlantısını kurar, protokol sürümü 2 ile lisansı doğrular ve kopan hattı erken fark etmek için arka planda düzenli `PING` başlatır (ASK 15 dakika sessiz kalan bağlantıyı kapatır; `PING` zorunlu değildir).

Cihazın ödeme alıp alamayacağını `GetStatusAsync` söyler:

```csharp
DeviceStatus status = await client.GetStatusAsync();
if (!status.CanSell)                                   // Available && !Busy
    ShowMessage($"{status.Mode} {status.OutOfServiceReason}");   // ör. OutOfService NTP
Console.WriteLine($"ASK {status.AppVersion}, lisans {status.License?.ValidTo} ({status.License?.DaysLeft} gün)");
```

## 3. Satış yapın

```csharp
var request = new SaleRequest(
    Reference: "FIS-2026-000123",          // sizin fiş/sipariş numaranız
    Amount: Money.FromLira(125.50m))       // ya da Money.FromKurus(12550)
{
    Installment = 3,                       // isteğe bağlı
    Description = "Kasa 1",                // isteğe bağlı, en fazla 120 karakter
    Metadata = new JsonObject { ["Kasiyer"] = "K-07" },  // isteğe bağlı, en fazla 2048 bayt, 31 düzey
    Timeout = TimeSpan.FromSeconds(45),    // isteğe bağlı kart bekleme süresi; yalnızca kısaltır
};

// Arayüz uygulamasında Progress<T> bildirimi arayüz iş parçacığına ve sırasıyla getirir.
// Konsol ya da serviste Progress<T> bildirimleri iş parçacığı havuzuna dağıtır, sıra karışabilir:
// orada IProgress<PaymentStage>'i kendiniz uygulayın (samples/Payera.Ask.QuickStart: ConsoleProgress).
var progress = new Progress<PaymentStage>(stage =>
    statusLabel.Text = stage == PaymentStage.CardWaiting ? "Kartı okutun…" : "İşleniyor…");

PaymentResult result = await client.SaleAsync(request, progress);

if (result.IsApproved)
    ShowMessage($"Onaylandı, onay kodu {result.AuthCode}");
else
    ShowMessage($"{result.Status}: {result.ErrorMessage}");   // Declined, Timeout, Cancelled, Failed, Unknown

if (result.Pos is { } pos)                 // TechPOS'un yanıtı: kendi kaydınıza ve mutabakata yazın
    SaveToOrder(result.TransactionId, pos.Rrn, pos.ProcessNumber, pos.BatchNo, pos.MaskedPan, pos.AcquirerId);

if (result.SlipText is { } slip)           // yalnızca fişi siz basıyorsanız (TSM PrintOwner 2)
    PrintLines(slip);                      // her satırı olduğu gibi, düz metin basın
```

`Description` ve `Metadata` cihazdaki ve TSM'deki işlem kaydına yazılır; içlerine kart verisi ya da kişisel veri koymayın. Sınırı aşan istek cihaza gitmez, `ArgumentException` fırlatılır.

İptal ve iade aynı biçimdedir:

```csharp
await client.VoidAsync(new VoidRequest("IPT-000123", OriginalReference: "FIS-2026-000123"));
await client.RefundAsync(new RefundRequest("IAD-000123", Money.FromLira(50)) { OriginalReference = "FIS-2026-000123" });
```

## TechPOS metotları

Kütüphane TechPOS'un ECR sözleşmesindeki (`IECRPos`) metotların hepsini karşılar. Her istek ASK üzerinden AIDL ile TechPOS'a gider; sonuçla birlikte TechPOS'un yanıtının tamamı (`PaymentResult.Pos`: RRN, işlem ve batch no, maskeli kart no, banka, işyeri ve terminal no, fiş verisi) size döner. Hangi işlemin açık olduğuna lisansınız karar verir (`client.Device.Supports(AskOperations.X)`). Riskli işlemler (kurtarma, POS menüsü, terminal bilgisi, kurulum ve bakım) lisansta açıkça listelenmelidir ve her çalışması TSM'de kayıt bırakır.

| TechPOS | Kütüphane |
|---|---|
| `sale` (SALE, INSTALLMENT, VAR_INSTALLMENT, POINTS_SALE, OPEN_PRE_AUTH, CLOSE_PRE_AUTH) | `SaleAsync(new SaleRequest(...) { SaleType = ... })` |
| `voidTxn` | `VoidAsync` |
| `refund` | `RefundAsync` |
| `offBatchPreAuthCancel` | `PreAuthCancelAsync` |
| (ECR'den istenemez) puan ve vade farkı sorgusu, online imprinter, taksitlendirilemeyen satış, çiftçi kartı | Yok: `AskOperations.Unsupported`; cihaz listelemez, istenirse `NOT_SUPPORTED` |
| `endOfDay` | `EndOfDayAsync(detailed, zNo, reference)` |
| `printLastReceipt` | `PrintLastReceiptAsync(ReceiptCopy)` → `CommandResult` (`Pos`: yeniden basılan işlemin yanıtı ve fişi) |
| `checkTransaction` | `CheckTransactionByReferenceAsync(referans)` (ASK'tan geçen işlem) ya da `CheckTransactionAsync(rrnYaDaIslemNo)` → `PaymentResult` |
| `acquirerList` | `GetAcquirersAsync` (etkin olmayan banka da gelir: `Acquirer.IsActive`) |
| `powerCutRecovery` (riskli) | `PowerCutRecoveryAsync` → `CommandResult` (`Pos` ile) |
| `openPosMenu` (riskli) | `OpenPosMenuAsync` |
| `propertiesInfo` (riskli) | `GetTerminalInfoAsync` → `TerminalInfo` |
| `keyExchange`, `paramDownload`, `installTerminal` (riskli) | `RunCommandAsync(TerminalCommand.X)` |

Anahtarları, parametreleri, bekleyen iptalleri, batch'i ve bekleyen bildirimleri silme komutları (`DELETE_*`) harici protokolde yoktur: yalnızca TSM'den cihaza gönderilen uzak komut (TSM komutu) olarak çalışır. ASK bunlara bilinmeyen mesaj türü yanıtı verir.

Ön provizyon (otel, araç kiralama):

```csharp
// Aç: tutar bloke edilir
await client.SaleAsync(new SaleRequest("OTEL-501", Money.FromLira(5000)) { SaleType = SaleType.OpenPreAuth });

// Kapat: bloke tutar ya da azı çekilir
await client.SaleAsync(new SaleRequest("OTEL-501-K", Money.FromLira(4200))
{
    SaleType = SaleType.ClosePreAuth,
    OriginalReference = "OTEL-501",
});

// Gün sonu alınmış ön provizyonu iptal et (açık batch'tekini VoidAsync ile)
await client.PreAuthCancelAsync(new PreAuthCancelRequest("OTEL-499-I", Money.FromLira(3000)) { ReferenceNumber = "620906167424" });
```

ASK'tan geçmemiş bir işlemi (ör. cihaz menüsünden yapılan) iptal etmek, iade etmek ya da kapatmak için `OriginalReference` yerine TechPOS'taki numarasını `ReferenceNumber` ile verin. İşlemi belirli bir bankadan geçirmek için `AcquirerId` (boşsa TSM'nin varsayılan kuralı, o da yoksa TechPOS seçer), adisyon için `GuestCheck` (Z no, fiş no, fatura no) kullanın; adisyon TechPOS'a gider ve `result.Pos.GuestCheck` ile geri döner.

**Sonucun içeriği.** `PaymentResult` iki katmandır:

| Katman | Alanlar | Ne için |
|---|---|---|
| Özet | `Reference`, `TransactionId`, `Operation`, `SaleType`, `Status`, `Amount`, `Installment`, `AuthCode`, `CompletedAt`, `ErrorCode`, `ErrorMessage`, `Printed`, `SlipText` | Kasa akışı: onaylandı mı, kasiyere ne gösterilecek |
| `Pos` (TechPOS yanıtı) | `Rrn`, `ProcessNumber`, `BatchNo`, `Stan`, `BankReferenceNo`, `MaskedPan`, `CardType`, `AcquirerId`, `IssuerId`, `MerchantNo`, `TerminalNo`, `PaymentSerialNo`, `OperationCode`, `TransactionType`, `ResponseCode`, `Amount` (onaylanan), `LoyaltyPointAmount`, `GuestCheck`, `TransactionUniqueId`, `CustomerSlip`, `MerchantSlip`... | Mutabakat, kendi fişiniz, mali belge, iptal/iade için TechPOS numaraları |

Kendi kaydınıza en az `TransactionId` (destek ve TSM'de işlemi bulmak için), `Pos.Rrn`, `Pos.ProcessNumber` ve `Pos.BatchNo`'yu yazın. Kart numarası yalnızca maskeli gelir. `Pos`, komut TechPOS'a ulaşmadıysa ya da sonuç belirsizse (`Unknown`) boştur. İptalin `Amount`'u istekteki tutardır (0); iptal edilen tutar `Pos.Amount`'tadır.

Ödeme sürerken `IProgress<PaymentStage>` TechPOS'un aşamalarını bildirir (`CardWaiting`, `CardRead`, `PinEntry`, `Online`...). Kasiyer ekranında gösterin.

## 4. Hataları doğru ele alın

Bir ödeme çağrısı ya kesin bir sonuçla ya da aşağıdaki hatalardan biriyle biter. Her biri farklı davranış ister:

```csharp
try
{
    PaymentResult result = await client.SaleAsync(request, progress);
    // Kesin sonuç. Onaylı OLMAYABİLİR: result.Status'a bakın.
}
catch (AskErrorException ex) when (ex.Code is AskErrorCodes.InProgress or AskErrorCodes.DuplicateReference)
{
    // Bu istek işlenmedi AMA aynı referanslı önceki işlem sürüyor (IN_PROGRESS) ya da farklı bilgilerle yapılmış
    // (DUPLICATE_REFERENCE). Çekim olabilir: "işlem yapılmadı" demeyin, önce o referansın sonucunu getirin.
    await RecoverAsync(request.Reference);
}
catch (AskErrorException ex)
{
    // Cihaz isteği reddetti, işlem HİÇ BAŞLAMADI, çekim yok.
    // ex.Code: DEVICE_BUSY, DEVICE_UNAVAILABLE, INVALID_REQUEST...  (AskErrorCodes)
    // ex.Message: kullanıcıya gösterilebilir Türkçe metin.
    // Lisans kodları (LICENSE_INVALID, LICENSE_EXPIRED, CHANNEL_DISABLED) HER istekte gelebilir:
    // AskErrorCodes.IsLicenseProblem(ex.Code). Bağlantı kapanmaz; lisans TSM'de düzelince çalışmayı sürdürür.
}
catch (PaymentInterruptedException ex)
{
    // Komut gitti ama sonuç gelmedi (bağlantı koptu, yanıt süresinde gelmedi ya da okunamadı; cihaz ödeme sürerken
    // INTERNAL_ERROR ya da REST 504 TIMEOUT döndü: ex.InnerException bunu söyler).
    // Çekim YAPILMIŞ OLABİLİR. Yeni ödeme AÇMAYIN; sonucu kurtarın:
    await RecoverAsync(ex.Reference);
}
catch (AskConnectionException ex)
{
    // Cihaza bağlı değilsiniz; istek gönderilmedi, çekim yok. Bağlanıp aynı referansla yeniden deneyin.
}
catch (OperationCanceledException)
{
    // Beklemeyi siz bıraktınız (CancellationToken). İşlem cihazda SÜRÜYOR olabilir: sonucu sonra kurtarın.
}

async Task RecoverAsync(string reference)
{
    try
    {
        PaymentResult recovered = await client.RecoverPaymentAsync(reference);
    }
    catch (AskErrorException ex) when (ex.Code == AskErrorCodes.NotFound)
    {
        // Komut cihaza hiç ulaşmamış: çekim yok, aynı referansla güvenle yeniden deneyin.
    }
    catch (AskException ex)
    {
        // Sonuç alınamadı (cihaz hâlâ ulaşılamıyor). Kasiyere "sonuç bilinmiyor, tekrar çekmeyin" deyin, sonra yeniden deneyin.
    }
}
```

`AskException` bütün kütüphane hatalarının tabanıdır: en dışta onu yakalarsanız beklenmedik bir hata uygulamanızı kapatmaz.

`RecoverPaymentAsync` gerekirse yeniden bağlanır, işlem hâlâ sürüyorsa beklemeli sonuç sorgusuyla (`RESULT` + `Wait`) bitmesini bekler ve kesin sonucu döner. `NOT_FOUND` ile biterse komut cihaza hiç ulaşmamıştır; aynı referansla güvenle yeniden deneyebilirsiniz.

Sonucu kendiniz sormak isterseniz:

```csharp
PaymentResult r = await client.GetResultAsync(reference, wait: TimeSpan.FromSeconds(20));
if (r.IsPending) { /* işlem sürüyor: sonuç değildir, birazdan yeniden sorun */ }
```

## Altın kurallar

1. **Referans tekildir ve tekrar denemede değişmez.** Cihaz aynı referansla gelen ikinci isteği karttan tekrar çekmez; ilk sonucu döner. Bu, çift çekime karşı asıl korumanızdır. Referansı ödemeyi göndermeden **önce** kalıcı olarak kaydedin: uygulama ödeme sırasında kapanırsa açılışta o referansla `RecoverPaymentAsync` çağırırsınız. Aynı referans farklı tutar, taksit ya da türle gelirse `DUPLICATE_REFERENCE` alır.
2. **Kesinti = sorgu, yeni ödeme değil.** `PaymentInterruptedException` aldığınızda `RecoverPaymentAsync` çağırın.
3. **`PaymentStatus.Unknown` bir sonuçtur.** Para çekilmiş olabilir; kasiyere mutabakat gerektiğini gösterin, otomatik tekrar denemeyin. `PaymentStatus.Pending` ise sonuç değildir: işlem sürüyor.
4. **Cihazda aynı anda tek komut.** Ödeme ya da gün sonu sürerken ikinci komut `DEVICE_BUSY` alır. `GetStatusAsync`, `GetResultAsync`, `CheckTransactionAsync`, `GetAcquirersAsync` ve `PingAsync` her zaman çağrılabilir.
5. **İptal düğmesi yalnızca beklemeyi bırakır.** `CancellationToken` cihazdaki işlemi durdurmaz; müşteri cihaz ekranından vazgeçebilir.

## Diğer çağrılar

| Metot | Ne yapar |
|---|---|
| `GetResultAsync(reference)` | Referansla sonucu bir kez sorar; işlem sürüyorsa `IN_PROGRESS` |
| `GetResultAsync(reference, wait)` | İşlem sürüyorsa cihazda en çok `wait` (0–30 sn) bekler; süre dolarsa `PaymentStatus.Pending` |
| `RecoverPaymentAsync(reference)` | Kesilen ödemenin kesin sonucunu getirir (yeniden bağlanır, beklemeli sorguyla bekler) |
| `GetStatusAsync()` | `CanSell`, `Available`, `Busy`, `PosConnected`, `Mode`, `OutOfServiceReason`, `License`, `AppVersion` |
| `GetAcquirersAsync()` | Bankalar: `AcquirerId`, `Name`, `IsDefault`, `IsActive`, `TerminalNumbers`, `MerchantNo` (ödeme için yalnızca `IsActive` olanları seçtirin) |
| `Device.Supports(AskOperations.X)` | Lisansınız bu işleme izin veriyor mu; düğmeleri buna göre açın |
| `PingAsync()` | Gidiş-dönüş süresi |
| `DisconnectAsync()` | Bağlantıyı kapatır |
| `StateChanged` olayı | Bağlı / Bağlanıyor / Bağlı değil |
| `MessageLogged` olayı | Giden-gelen her JSON (lisans anahtarı maskeli); destek kaydı için |

> Olaylar arka plan iş parçacığında tetiklenir. Arayüzü güncellerken arayüz iş parçacığına geçin (WinForms: `Control.BeginInvoke`, WPF: `Dispatcher.BeginInvoke`, Avalonia: `Dispatcher.UIThread.Post`).

## Fiş

Fişi kimin basacağına TSM'deki `PrintOwner` parametresi karar verir; kodunuz üç durumu da karşılamalı:

| `PrintOwner` | Kim basar | Size gelen |
|---|---|---|
| 1 (varsayılan) | Cihaz (TechPOS) | `result.Printed = true`. Fiş içeriği yine `Pos.CustomerSlip` / `Pos.MerchantSlip`'tedir; ekranda göstermek ya da arşivlemek için. |
| 2 | Siz | Müşteri fişi `result.SlipText` ile düz metin satırları (her satırı olduğu gibi basın); gün sonu fişi `EndOfDayResult.SlipData`. Biçimli fiş `Pos.CustomerSlip`: ÖKC serbest fiş servisinin istek gövdesi; uygulamanız cihazdaysa aynen `https://127.0.0.1:9086/api/v3/free-receipt`'e gönderin. |
| 3 | Kimse | `Printed = false`, `SlipText` boş. |

Son fişi yeniden basmak: `PrintLastReceiptAsync(ReceiptCopy.Customer)`.

## Bağlantı koparsa, uygulama kapanırsa

- `AskClient` kopan bağlantıyı kendiliğinden yeniden kurmaz. `StateChanged` `Disconnected` bildirince ya da bir çağrı `AskConnectionException` fırlatınca aynı örnekle `ConnectAsync`'i yeniden çağırın (örneğin birkaç saniye arayla).
- Ödeme sırasında kopma `PaymentInterruptedException`'dır: `RecoverPaymentAsync(ex.Reference)` kendisi yeniden bağlanır ve kesin sonucu getirir. Cihazın ödeme sürerken döndüğü `INTERNAL_ERROR` ve REST'in 504 `TIMEOUT`'u da bu türle gelir (`AskErrorCodes.IsOutcomeUncertain`): istek cihazda işlenmiş olabilir, "çekim yok" demeyin.
- Uygulamanız ödeme sürerken kapanabilir (elektrik, çökme). Bunun için referansı **istek göndermeden önce** kendi veritabanınıza "gönderildi" diye yazın; açılışta sonucu olmayan referanslar için `RecoverPaymentAsync` çağırın. `NOT_FOUND` dönerse komut cihaza hiç ulaşmamıştır, aynı referansla güvenle yeniden deneyebilirsiniz.
- Lisans kodları (`LICENSE_INVALID`, `LICENSE_EXPIRED`, `CHANNEL_DISABLED`) bağlıyken de her istekte gelebilir; bağlantı kapanmaz, lisans TSM'de düzelince aynı bağlantı çalışır.

## Ayarlar

`new AskClient(transport, credentials, new AskClientOptions { ... })`. Varsayılanlar ASK'nın sürelerine göre seçildi; çoğu entegrasyonda değiştirmeyin.

| Ayar | Varsayılan | Anlamı |
|---|---|---|
| `ConnectTimeout` | 10 sn | Bağlanma ve lisans doğrulama |
| `RequestTimeout` | 15 sn | Durum, sonuç sorgusu, ping, banka listesi |
| `PaymentTimeout` | 13 dk | Ödemenin en uzun süresi (kart bekleme en çok 10 dk + banka payı); dolarsa `PaymentInterruptedException` |
| `TerminalCommandTimeout` | 11 dk | Gün sonu, son fiş, bakım komutları |
| `HeartbeatInterval` | 30 sn | Kopan hattı erken fark etmek için `PING`; `TimeSpan.Zero` kapatır |
| `RecoveryWait`, `RecoveryPollInterval` | 20 sn, 2 sn | `RecoverPaymentAsync`'in cihazda bekleme ve yeniden deneme aralığı |

## .NET Framework ve WinForms örneği

```csharp
public partial class KasaForm : Form
{
    // Uygulama boyunca tek örnek; form kapanınca DisposeAsync.
    private readonly AskClient _ask = new AskClient(new TcpTransport("192.168.1.50"), new AskCredentials("acme-pos", "<lisans>"));

    private async void KasaForm_Load(object sender, EventArgs e)
    {
        _ask.StateChanged += (_, state) => BeginInvoke(new Action(() => lblBaglanti.Text = state.ToString()));
        try { await _ask.ConnectAsync(); }
        catch (AskException ex) { MessageBox.Show(ex.Message); }
    }

    private async void btnSatis_Click(object sender, EventArgs e)
    {
        btnSatis.Enabled = false;                                   // aynı anda ikinci ödeme açılmasın
        var progress = new Progress<PaymentStage>(s => lblDurum.Text = s.ToString());   // arayüz iş parçacığına gelir
        try
        {
            var result = await _ask.SaleAsync(new SaleRequest(txtFisNo.Text, Money.FromLira(decimal.Parse(txtTutar.Text))), progress);
            lblDurum.Text = result.IsApproved ? $"Onaylandı {result.AuthCode} · RRN {result.Pos?.Rrn}" : $"{result.Status}: {result.ErrorMessage}";
        }
        catch (AskErrorException ex) when (ex.Code == AskErrorCodes.InProgress || ex.Code == AskErrorCodes.DuplicateReference)
        {
            await KurtarAsync(txtFisNo.Text);                       // önceki işlem sürüyor ya da yapılmış: çekim olabilir
        }
        catch (AskErrorException ex) { lblDurum.Text = $"Yapılmadı: {ex.Message}"; }          // çekim yok
        catch (PaymentInterruptedException ex) { await KurtarAsync(ex.Reference); }
        catch (AskException ex) { lblDurum.Text = ex.Message; }    // bağlı değil, zaman aşımı...
        finally { btnSatis.Enabled = true; }
    }

    private async Task KurtarAsync(string referans)
    {
        try { lblDurum.Text = (await _ask.RecoverPaymentAsync(referans)).Status.ToString(); }
        catch (AskException ex) { lblDurum.Text = $"Sonuç bilinmiyor, tekrar çekmeyin: {ex.Message}"; }
    }
}
```

`async void` yalnızca olay işleyicilerinde kullanılır ve içindeki hata uygulamayı kapatır: bu yüzden her `async void` işleyici `AskException`'ı yakalar. Arayüzü kilitlememek için `.Result` / `.Wait()` çağırmayın. Kendi `IProgress<T>` sınıfınızı yazarsanız `Report` arka plan iş parçacığında çağrılır; kontrole `BeginInvoke` ile dokunun (`Progress<T>` bunu kendisi yapar).

## Diğer diller

Kütüphane yalnızca .NET içindir; diğer diller protokolü doğrudan konuşur ([PROTOKOL.md](PROTOKOL.md)). Çalışan, bağımlılıksız örnekler (simülatöre karşı denendi):

| Dil | Dosya | Kanallar |
|---|---|---|
| Node.js 18+ | [`samples/nodejs/ask-client.mjs`](../samples/nodejs/ask-client.mjs) | Soket, REST |
| Java 11+ | [`samples/java/AskClientExample.java`](../samples/java/AskClientExample.java) | Soket, REST |
| Kotlin (Android, cihazdaki uygulama) | [`samples/android/SaleLayerClient.kt`](../samples/android/SaleLayerClient.kt) + `aidl/` | AIDL (ASK arayüzüne karşı derlenir; yeniden bağlanma ve yeniden HELLO dahil) |
| Her dil | `curl` ile REST: PROTOKOL.md §7 | REST |

```bash
node samples/nodejs/ask-client.mjs socket 127.0.0.1 9000
java samples/java/AskClientExample.java rest 127.0.0.1 9200
```

Kendi dilinizde yazarken üç noktaya dikkat: uzunluk ön eki **bayt** sayısıdır (karakter değil), okuma döngüyle tamamlanır (tek okuma yarım çerçeve dönebilir), yanıtlar `MessageId` ile eşlenir (sıraya güvenmeyin).

## Sözlük

| Terim | Anlamı |
|---|---|
| **HSU** | Harici Satış Uygulaması: sizin kasa / satış yazılımınız. |
| **ASK** | Ara Satış Katmanı: cihazdaki Payera uygulaması. HSU yalnızca ASK ile konuşur. |
| **TechPOS** | Cihazdaki ödeme uygulaması; kartı okur, bankaya gider, fişi basar. |
| **TSM** | Payera'nın cihaz yönetim sistemi: lisanslar ve cihaz parametreleri buradan yönetilir. |
| **ÖKC** | Ödeme kaydedici cihaz (yazar kasa POS). |
| **Referans** (`Reference`) | Sizin fiş / sipariş numaranız. Her ödeme için tekildir; tekrar denemede değişmez. Çift çekime karşı koruma buna dayanır. |
| **TechPOS numarası** (`ReferenceNumber`) | TechPOS'un işleme verdiği numara. ASK dışından yapılmış işlemi iptal ya da iade ederken kullanılır. |
| **Batch, gün sonu** | Bankaya henüz gönderilmemiş işlemler topluluğu. Gün sonu batch'i kapatır, toplamları verir. |
| **Kip** (`Mode`) | Cihazın durumu: hizmette (`InService`), işlem sürüyor (`Busy`), hizmet dışı (`OutOfService`; nedeni `OutOfServiceReason`) ya da güvenlik kilidinde (`SecurityLock`). |
| **RRN** | Bankanın işleme verdiği referans numarası; mutabakatta kullanılır. |
