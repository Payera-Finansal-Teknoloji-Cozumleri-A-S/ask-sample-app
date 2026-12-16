# Payera ASK — Örnek Harici Satış Uygulaması

> **Sürüm 1.0.3** · [Değişiklikler](CHANGELOG.md)  
> **PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş.** ürünüdür. Bu bir örnek uygulamadır.  

| İndir (Windows 64 bit) | Kimler için | İçinde ne var |
|---|---|---|
| **[⬇ Uygulamayı indir](https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases/download/v1.0.3/AskSampleApp-1.0.3-win-x64-uygulama.zip)** | Saha testi, deneme | Yalnızca uygulama (`AskSampleApp.exe`); kaynak kod yok. Zip'i açın, çift tıklayın. |
| **[⬇ Tam paketi indir](https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases/download/v1.0.3/AskSampleApp-1.0.3-win-x64.zip)** | Yazılım evleri | Uygulama, simülatör, kaynak kod, entegrasyon kütüphanesi ve örnekler. |

Bağlantılar Sürüm 1.0.3 paketlerini indirir; kurulum gerekmez. [Paketlerin ayrıntısı](#hazır-paket-kurulum-gerektirmeyen-exe) · [Bütün sürümler ve sürüm notları](https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases)

Kendi satış/kasa yazılımınızı Payera Android cihazındaki **Ara Satış Katmanı (ASK)** ile entegre etmeniz için hazırlanmış örnek. Cihaza **Wi-Fi / yerel ağ**, **USB kablo**, **Bluetooth** ya da **yerel REST (HTTP)** üzerinden bağlanır; satış, ön provizyon, iptal, iade, sorgu, gün sonu ve TechPOS'un diğer bütün komutlarını yapar, TechPOS'un yanıtını tam olarak döner.

Cihazda **ASK 0.2.3 veya üstü** (protokol sürümü 2) gerekir.

```
 Sizin uygulamanız (HSU)                      Payera Android cihazı
┌───────────────────────┐   TCP (Wi-Fi/LAN)   ┌──────────────┐  AIDL  ┌─────────┐
│  Payera.Ask.Client    │ ──────────────────► │  Ara Satış   │ ─────► │ TechPOS │ ─► Banka
│  (bu depodaki kütüph.)│   ya da USB (adb)   │  Katmanı ASK │ ◄───── │         │
└───────────────────────┘ ◄────────────────── └──────────────┘        └─────────┘
```

| Parça | Ne işe yarar |
|---|---|
| [`src/Payera.Ask.Client`](src/Payera.Ask.Client) | **Entegrasyon kütüphanesi.** Kendi projenize ekleyeceğiniz tek şey. Arayüzden bağımsız (WinForms, WPF, Avalonia, MAUI, konsol, servis); tek bağımlılığı Microsoft'un `System.IO.Ports` paketi (Bluetooth). |
| [`samples/Payera.Ask.QuickStart`](samples/Payera.Ask.QuickStart) | **En kısa entegrasyon örneği.** Arayüzsüz, tek dosya: bağlan, satış, hatalar, kurtarma, gün sonu. Buradan başlayın. |
| [`src/Payera.Ask.SampleApp`](src/Payera.Ask.SampleApp) | Windows ve macOS'ta çalışan örnek masaüstü uygulaması (Avalonia). Kütüphanenin nasıl kullanılacağını gösterir. |
| [`tools/Payera.Ask.Simulator`](tools/Payera.Ask.Simulator) | **Cihazsız geliştirme** için ASK simülatörü. ASK 0.2.3 ile aynı protokolü konuşur; `--rest-port` ile REST ucu da açar. |
| [`tests/`](tests) | Kütüphanenin testleri (gerçek TCP üzerinden simülatöre karşı) ve örnek uygulamanın güncelleme denetimi testleri. |
| [`docs/PROTOKOL.md`](docs/PROTOKOL.md) | .NET dışı dillerde (Java, Delphi, Python...) entegrasyon için protokol belgesi. |

---

## Hazır paket: kurulum gerektirmeyen .exe

Her sürüm **[GitHub'daki sürümler sayfasında](https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases/latest)** iki paketle yayımlanır. İkisi de kod derlemeden çalışır: zip'i açın, `AskSampleApp.exe`'ye çift tıklayın; .NET kurulumu gerekmez. Her sürümün notu aynı sayfadadır; paketin doğru sürüm olduğundan emin olmak için e-postayla gelen ek yerine bu sayfayı kullanın.

| Paket | Kimler için | İçinde ne var |
|---|---|---|
| **Uygulama**<br>`AskSampleApp-<sürüm>-win-x64-uygulama.zip`<br>[İndir · Sürüm 1.0.3](https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases/download/v1.0.3/AskSampleApp-1.0.3-win-x64-uygulama.zip) | Uygulamayı yalnızca kullanacaklar: saha testi, deneme | `AskSampleApp.exe`, `BENIOKU.txt` ve USB kablo için `platform-tools/` (adb). Kaynak kod, simülatör ve entegrasyon dosyaları yoktur. |
| **Tam paket**<br>`AskSampleApp-<sürüm>-win-x64.zip`<br>[İndir · Sürüm 1.0.3](https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases/download/v1.0.3/AskSampleApp-1.0.3-win-x64.zip) | Yazılım evleri | Aşağıdaki tablonun tamamı. |

İki paketteki `AskSampleApp.exe` aynı dosyadır. Örnek uygulama yeni sürümü kendisi haber verir: açılışta yayımlanmış son sürüme bakar, yenisi varsa değişiklikleri gösterip güncellemeyi sorar ([Güncelleme denetimi](#güncelleme-denetimi)).

Tam paketin içindekiler:

| Dosya | Ne işe yarar |
|---|---|
| `AskSampleApp.exe` | Örnek uygulama |
| `AskSimulator.exe` | Cihaz olmadan denemek için ASK simülatörü |
| `BENIOKU.txt` | Kısa kullanım |
| `platform-tools/` | USB kablo için adb; uygulamanın yanında kalmalı |
| `Entegrasyon/Payera.Ask.Client.<sürüm>.nupkg` | .NET kütüphanesi (.NET 8+ ve .NET Framework 4.6.2+). Visual Studio'da bu klasörü NuGet paket kaynağı olarak ekleyip `Payera.Ask.Client`'ı kurun. |
| `Entegrasyon/Ornekler/` | QuickStart (C#), Node.js, Java, Android (Kotlin + AIDL) |
| `Kaynak/` | Çözümün kaynak kodu: kütüphane, örnek uygulama, simülatör, testler, örnekler (`AskSampleApp.slnx`) |

Cihazsız deneme: önce `AskSimulator.exe`, sonra `AskSampleApp.exe`'yi açın; **Yerel ağ · 127.0.0.1 · 9000 · `dev` · `dev-license`** ile bağlanın.

> İmzasız exe ilk açılışta "Windows kişisel bilgisayarınızı korudu" uyarısı verebilir: **Ek bilgi → Yine de çalıştır**.

Paketi kaynak koddan yeniden üretmek için:

```bash
pwsh scripts/Publish.ps1                       # dist/AskSampleApp-<sürüm>-win-x64.zip ve ...-win-x64-uygulama.zip
pwsh scripts/Publish.ps1 win-x64, osx-arm64    # Windows + Apple Silicon Mac
```

Sürüm numarası paket adına `Directory.Build.props`'tan otomatik girer.

---

## 5 dakikada deneyin (kaynak koddan)

Gerekenler: [.NET 10 SDK](https://dotnet.microsoft.com/download) (Windows, macOS ya da Linux).

```bash
# 1. Simülatörü başlatın (cihaz yerine geçer)
dotnet run --project tools/Payera.Ask.Simulator

# 2. Başka bir terminalde örnek uygulamayı açın
dotnet run --project src/Payera.Ask.SampleApp
```

Uygulamada **Wi-Fi / Ethernet**, adres `127.0.0.1`, port `9000`, istemci `dev`, lisans `dev-license` ile **Bağlan**'a, sonra **Satışı başlat**'a basın.

Kısıtlı bir lisansı taklit etmek için simülatöre izinli işlemleri verin; uygulama izin verilmeyen komutları soluk gösterir:

```bash
dotnet run --project tools/Payera.Ask.Simulator -- --operations SALE,VOID,REFUND
```

Cihazın ve TSM'nin diğer durumlarını da taklit edebilirsiniz:

| Seçenek | Ne olur |
|---|---|
| `--print-owner 2` | Fişi harici uygulama basar: müşteri fişi `SlipText`, gün sonu fişi `SlipData` ile gelir, cihaz basmaz |
| `--print-owner 3` | Fişi kimse basmaz |
| `--eod-remote-off` | TSM'de uzaktan gün sonu kapalı: `END_OF_DAY` → `OPERATION_NOT_ALLOWED` |
| `--card-wait 30` | TSM `CardWaitTimeoutSec`: istekteki `Timeout`'un üst sınırı |
| `--license-valid-to 2026-12-31 --grace-days 7` | Süreli lisans; `STATUS.License` ve süresi dolunca `LICENSE_EXPIRED` |
| `--out-of-service NTP` | Launcher cihazı hizmet dışı bildirdi (kip 2): ödeme ve terminal komutları `DEVICE_UNAVAILABLE` |
| `--locked` | Güvenlik kilidi (kip 4) |
| `--pos-down`, `--pos-setup-incomplete` | TechPOS bağlı değil ya da kurulumu eksik (kip 2, `POS_DOWN`) |

Simülatörde sonuç tutarın kuruşuna göre belirlenir; her durumu cihaz olmadan deneyebilirsiniz:

| Tutar | Sonuç |
|---|---|
| `…,51` | Reddedildi (banka kodu 51) |
| `…,52` | Zaman aşımı |
| `…,53` | Müşteri vazgeçti |
| `…,54` | Sonuç belirsiz |
| diğer | Onaylandı |

---

## Başlarken: lisans, cihaz ayarları, IP

Kod yazmadan önce dört şey hazır olmalı. Cihazsız başlamak için 1 ve 2'yi beklemeden [simülatörle](#5-dakikada-deneyin-kaynak-koddan) çalışabilirsiniz (`dev` / `dev-license`).

1. **Lisans.** Payera her entegratöre bir **istemci kodu** (`ClientId`) ve **lisans anahtarı** (`LicenseKey`) verir ve lisansı TSM'de tanımlar. Lisansta şunlar belirlenir:
   - `Operations`: izin verilen işlemler. Riskli komutlar (`AskOperations.Risky`) ayrıca açıkça listelenir. İşlem sonucu (`RESULT`) ve cihaz durumu (`STATUS`) lisans işlemi değildir, her zaman açıktır.
   - `Channels`: hangi bağlantı yollarından gelinebileceği (aşağıdaki kanal numaraları).
   - Geçerlilik tarihleri ve tolerans günleri.

   Anahtarı kodun içine yazmayın; ayar dosyasında ya da işletim sisteminin gizli deposunda tutun.
2. **Cihaz parametreleri (TSM).** Payera cihazın parametre paketinde şunları açar:

   | Parametre | Biçim, varsayılan | Ne zaman gerekir |
   |---|---|---|
   | `EnabledChannels` | Sayı listesi, ör. `[2]` ya da `[2, 6]`. Varsayılan `[2]` | Her zaman. **2** soket (Wi-Fi / Ethernet ve USB), **5** AIDL, **6** yerel REST, **8** Bluetooth |
   | `SocketLanEnabled` | `true` / `false`. Varsayılan `false` | Wi-Fi / Ethernet. Kapalıyken ASK yalnızca cihazın kendisini dinler; USB çalışır, ağ çalışmaz |
   | `SocketPort` | Varsayılan `9000` | Değiştirildiyse `TcpTransport` / `AdbUsbTransport` aynı portu kullanmalı |
   | `RestPort`, `RestLanEnabled` | `9200`, `false` | Yalnızca yerel REST |

   `EnabledChannels` cihazda hangi kanalların **açık** olduğunu, lisanstaki `Channels` ise **sizin** hangi kanaldan gelebileceğinizi söyler. İkisi de kanalınızı içermelidir. Parametre değişikliği cihaza saatlik denetimde ya da TSM'de **cihazlara gönder** ile hemen ulaşır.
3. **Cihazın IP adresi (Wi-Fi / Ethernet).** Cihazda Ayarlar → Wi-Fi → bağlı ağın ayrıntıları. IP değişirse kasa bağlanamaz: modemde cihaza **DHCP rezervasyonu** (sabit IP) tanımlayın. Bilgisayar ve cihaz aynı ağda olmalıdır; misafir ağları çoğunlukla cihazları birbirinden yalıtır.
4. **USB için** cihazda **USB hata ayıklama** açık olmalı (Payera Launcher'lı cihazda yetkili servis menüsünden açılır, servis modundan sonra da açık kalır). Bilgisayara bir şey kurulmaz: adb, NuGet paketiyle uygulamanızın çıktısına (`platform-tools` klasörü) kendiliğinden kopyalanır.

### Sözlük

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

---

## Kendi uygulamanıza entegrasyon

### 1. Kütüphaneyi ekleyin

Hazır paketteki `Entegrasyon/Payera.Ask.Client.<sürüm>.nupkg`'yi kurun (Visual Studio: Araçlar → NuGet Paket Yöneticisi → Paket kaynakları → klasörü ekleyin; ya da `dotnet add package Payera.Ask.Client --source <klasör>`). Kaynak koddan çalışıyorsanız `src/Payera.Ask.Client` projesine referans verin. Kütüphane iki hedef için derlenir:

| Projeniz | Kullanılan derleme | Not |
|---|---|---|
| .NET 8, 9, 10 (WinForms, WPF, MAUI, Avalonia, konsol, servis) | `net8.0` | |
| .NET Framework 4.6.2 – 4.8.1 (WinForms, WPF, Windows servisi) | `netstandard2.0` | Projenizde **`<LangVersion>9.0</LangVersion>`** ya da üstü gerekir (Visual Studio 2019 16.8+ / 2022): .NET Framework'ün varsayılanı C# 7.3'tür ve kütüphanenin `init` özelliklerini (`new SaleRequest(...) { Installment = 3 }`) derleyemez (`CS8370`). Microsoft'un uyumluluk paketleri (System.Text.Json, Channels, Bcl.AsyncInterfaces) kendiliğinden gelir. `LicenseTerm.ValidTo` burada `DateTime`'dır. |

.NET dışı diller (Java, Kotlin, Node.js, Delphi, Python...) kütüphaneyi kullanmaz, protokolü doğrudan konuşur: [Diğer diller](#diğer-diller).

### Hangi bağlantıyı seçmeliyim?

Kod her yolda aynıdır; yalnızca `AskClient`'a verilen taşıma (`IAskTransport`) değişir. Hangi kanalların açık olduğuna cihazın TSM parametreleri karar verir.

| Durum | Taşıma | Cihazda gereken (TSM parametresi) |
|---|---|---|
| Kasa bilgisayarı cihazla aynı ağda | `new TcpTransport("192.168.1.50")` (port 9000) | `EnabledChannels` 2 ve `SocketLanEnabled = true` |
| Cihaz bilgisayara kabloyla bağlı | `new AdbUsbTransport()` | `EnabledChannels` 2; cihazda USB hata ayıklama açık (adb paketle gelir) |
| Ağ yok, kablosuz (otomat, mobil kasa) | `new BluetoothTransport("COM5")` | `EnabledChannels` 8; cihazla bir kez eşleşme |
| Bağlantı tutamayan ortam (web sunucusu, betik) | `new RestTransport("192.168.1.50")` (port 9200) | `EnabledChannels` 6; başka bilgisayardan erişim için `RestLanEnabled = true` |
| Satış uygulaması cihazın kendisinde (Android) | AIDL: `samples/android` | `EnabledChannels` 5; lisansta uygulamanın imza özeti (`AppSignatures`) |

Lisansınızın `Channels` listesi seçtiğiniz kanalı da kapsamalı; kapsamıyorsa `CHANNEL_DISABLED`. Ayrıntılar: [Bağlantı yolları](#bağlantı-yolları).

> **Şimdilik kapalı:** Bluetooth ve yerel REST cihazda doğrulanana kadar örnek uygulamada sunulmuyor. Kütüphanedeki `BluetoothTransport` ve `RestTransport` önizlemedir; üretimde Wi-Fi / Ethernet ya da USB kullanın.

### 2. Bağlanın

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

### 3. Satış yapın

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

### TechPOS metotları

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

### 4. Hataları doğru ele alın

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

### Altın kurallar

1. **Referans tekildir ve tekrar denemede değişmez.** Cihaz aynı referansla gelen ikinci isteği karttan tekrar çekmez; ilk sonucu döner. Bu, çift çekime karşı asıl korumanızdır. Referansı ödemeyi göndermeden **önce** kalıcı olarak kaydedin: uygulama ödeme sırasında kapanırsa açılışta o referansla `RecoverPaymentAsync` çağırırsınız. Aynı referans farklı tutar, taksit ya da türle gelirse `DUPLICATE_REFERENCE` alır.
2. **Kesinti = sorgu, yeni ödeme değil.** `PaymentInterruptedException` aldığınızda `RecoverPaymentAsync` çağırın.
3. **`PaymentStatus.Unknown` bir sonuçtur.** Para çekilmiş olabilir; kasiyere mutabakat gerektiğini gösterin, otomatik tekrar denemeyin. `PaymentStatus.Pending` ise sonuç değildir: işlem sürüyor.
4. **Cihazda aynı anda tek komut.** Ödeme ya da gün sonu sürerken ikinci komut `DEVICE_BUSY` alır. `GetStatusAsync`, `GetResultAsync`, `CheckTransactionAsync`, `GetAcquirersAsync` ve `PingAsync` her zaman çağrılabilir.
5. **İptal düğmesi yalnızca beklemeyi bırakır.** `CancellationToken` cihazdaki işlemi durdurmaz; müşteri cihaz ekranından vazgeçebilir.

### Diğer çağrılar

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

### Fiş

Fişi kimin basacağına TSM'deki `PrintOwner` parametresi karar verir; kodunuz üç durumu da karşılamalı:

| `PrintOwner` | Kim basar | Size gelen |
|---|---|---|
| 1 (varsayılan) | Cihaz (TechPOS) | `result.Printed = true`. Fiş içeriği yine `Pos.CustomerSlip` / `Pos.MerchantSlip`'tedir; ekranda göstermek ya da arşivlemek için. |
| 2 | Siz | Müşteri fişi `result.SlipText` ile düz metin satırları (her satırı olduğu gibi basın); gün sonu fişi `EndOfDayResult.SlipData`. Biçimli fiş `Pos.CustomerSlip`: ÖKC serbest fiş servisinin istek gövdesi; uygulamanız cihazdaysa aynen `https://127.0.0.1:9086/api/v3/free-receipt`'e gönderin. |
| 3 | Kimse | `Printed = false`, `SlipText` boş. |

Son fişi yeniden basmak: `PrintLastReceiptAsync(ReceiptCopy.Customer)`.

### Bağlantı koparsa, uygulama kapanırsa

- `AskClient` kopan bağlantıyı kendiliğinden yeniden kurmaz. `StateChanged` `Disconnected` bildirince ya da bir çağrı `AskConnectionException` fırlatınca aynı örnekle `ConnectAsync`'i yeniden çağırın (örneğin birkaç saniye arayla).
- Ödeme sırasında kopma `PaymentInterruptedException`'dır: `RecoverPaymentAsync(ex.Reference)` kendisi yeniden bağlanır ve kesin sonucu getirir. Cihazın ödeme sürerken döndüğü `INTERNAL_ERROR` ve REST'in 504 `TIMEOUT`'u da bu türle gelir (`AskErrorCodes.IsOutcomeUncertain`): istek cihazda işlenmiş olabilir, "çekim yok" demeyin.
- Uygulamanız ödeme sürerken kapanabilir (elektrik, çökme). Bunun için referansı **istek göndermeden önce** kendi veritabanınıza "gönderildi" diye yazın; açılışta sonucu olmayan referanslar için `RecoverPaymentAsync` çağırın. `NOT_FOUND` dönerse komut cihaza hiç ulaşmamıştır, aynı referansla güvenle yeniden deneyebilirsiniz.
- Lisans kodları (`LICENSE_INVALID`, `LICENSE_EXPIRED`, `CHANNEL_DISABLED`) bağlıyken de her istekte gelebilir; bağlantı kapanmaz, lisans TSM'de düzelince aynı bağlantı çalışır.

### Ayarlar

`new AskClient(transport, credentials, new AskClientOptions { ... })`. Varsayılanlar ASK'nın sürelerine göre seçildi; çoğu entegrasyonda değiştirmeyin.

| Ayar | Varsayılan | Anlamı |
|---|---|---|
| `ConnectTimeout` | 10 sn | Bağlanma ve lisans doğrulama |
| `RequestTimeout` | 15 sn | Durum, sonuç sorgusu, ping, banka listesi |
| `PaymentTimeout` | 13 dk | Ödemenin en uzun süresi (kart bekleme en çok 10 dk + banka payı); dolarsa `PaymentInterruptedException` |
| `TerminalCommandTimeout` | 11 dk | Gün sonu, son fiş, bakım komutları |
| `HeartbeatInterval` | 30 sn | Kopan hattı erken fark etmek için `PING`; `TimeSpan.Zero` kapatır |
| `RecoveryWait`, `RecoveryPollInterval` | 20 sn, 2 sn | `RecoverPaymentAsync`'in cihazda bekleme ve yeniden deneme aralığı |

### .NET Framework / WinForms örneği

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

### Diğer diller

Kütüphane yalnızca .NET içindir; diğer diller protokolü doğrudan konuşur ([docs/PROTOKOL.md](docs/PROTOKOL.md)). Çalışan, bağımlılıksız örnekler (simülatöre karşı denendi):

| Dil | Dosya | Kanallar |
|---|---|---|
| Node.js 18+ | [`samples/nodejs/ask-client.mjs`](samples/nodejs/ask-client.mjs) | Soket, REST |
| Java 11+ | [`samples/java/AskClientExample.java`](samples/java/AskClientExample.java) | Soket, REST |
| Kotlin (Android, cihazdaki uygulama) | [`samples/android/SaleLayerClient.kt`](samples/android/SaleLayerClient.kt) + `aidl/` | AIDL (ASK arayüzüne karşı derlenir; yeniden bağlanma ve yeniden HELLO dahil) |
| Her dil | `curl` ile REST: PROTOKOL.md §7 | REST |

```bash
node samples/nodejs/ask-client.mjs socket 127.0.0.1 9000
java samples/java/AskClientExample.java rest 127.0.0.1 9200
```

Kendi dilinizde yazarken üç noktaya dikkat: uzunluk ön eki **bayt** sayısıdır (karakter değil), okuma döngüyle tamamlanır (tek okuma yarım çerçeve dönebilir), yanıtlar `MessageId` ile eşlenir (sıraya güvenmeyin).

---

## Bağlantı yolları

### Wi-Fi / yerel ağ

```csharp
new TcpTransport("192.168.1.50", 9000)
```

- Bilgisayar ve cihaz aynı ağda olmalı.
- ASK varsayılan olarak yalnızca cihazın kendisinden bağlantı kabul eder. Yerel ağdan erişim için cihazın TSM parametresinde **`SocketLanEnabled = true`** olmalı.

**IP yazmadan bulma (ASK 1.0.4+).** `AskDiscovery` aynı ağdaki ASK'lı cihazları bulur; örnek uygulamada "Ağda bul" düğmesidir:

```csharp
using Payera.Ask.Client.Discovery;

var devices = await AskDiscovery.DiscoverAsync();          // yaklaşık 2,5 saniye
foreach (var d in devices)
    Console.WriteLine($"{d.Model} {d.Serial}  {d.Host}:{d.SocketPort}  ASK {d.AskVersion}");

var device = devices.Single(d => d.Serial == "845000210");
await using var client = new AskClient(new TcpTransport(device.Host, device.SocketPort), credentials);
```

- Bilgisayar UDP 9001'e `{"Type":"DISCOVER"}` sorusunu yayınlar; küçük ağlarda (/22 ve daha küçük) her adrese tek tek de sorar, çünkü bazı Wi-Fi erişim noktaları yayın paketini iletmez. Yalnızca `SocketLanEnabled = true` olan ve aynı alt ağdaki cihazlar yanıt verir.
- Bulmak bağlanma izni değildir; bağlantı yine lisansla kurulur. Yanıtta lisans ya da işyeri bilgisi yoktur.
- Yanıt doğrulanmaz: aynı seri numarası iki adresten gelirse (Wi-Fi ve kablo, ya da taklit eden bir bilgisayar) ikisi de listelenir; cihazın servis menüsündeki IP adresiyle aynı olanı seçin.
- Bulunamazsa IP'yi cihazın servis menüsünden okuyup elle girin. ASK 1.0.4 öncesi sürümler yanıt vermez. Ağdaki güvenlik duvarı UDP 9001'i engelliyor olabilir.
- Simülatör de yanıt verir (`--no-discovery` ile kapatılır).

### USB kablo

```csharp
new AdbUsbTransport()     // cihaz portu 9000; bilgisayardaki port otomatik
```

- Cihazda **USB hata ayıklama** açık olmalı. Payera Launcher'lı cihazda yetkili servis menüsündeki "USB hata ayıklama (adb)" ile açılır ve servis modundan sonra da açık kalır ("USB kasa bağlantısı"). Kasa bilgisayarını ilk kez bağlarken cihaz servis modunda olmalı: "Bu bilgisayara her zaman izin ver" onayı yalnızca servis modunda çıkar.
- Bilgisayara Android SDK ya da adb kurulmaz: NuGet paketi Windows adb'sini (`adb.exe`, `AdbWinApi.dll`, `AdbWinUsbApi.dll`) uygulamanızın derleme ve yayın çıktısına `platform-tools` klasörüyle kopyalar; uygulamanızı bu klasörle birlikte dağıtın. .NET dışı dillerde bu dört dosyayı kendi uygulamanızın yanında dağıtın.
- Kütüphane `adb forward tcp:0 tcp:9000` ile bilgisayarda boş bir port açtırır ve oraya bağlanır; aynı cihaz için açık bir yönlendirme varsa onu kullanır. Bilgisayarın 9000 portu boş kalır. Sabit port isterseniz `localPort` verin. adb kendiliğinden bulunur: sırayla `ANDROID_HOME`, `ANDROID_SDK_ROOT`, Android Studio'nun varsayılan SDK klasörü, uygulamanın kendi klasörü (NuGet paketinin kopyaladığı `platform-tools`) ve `PATH`. Başka bir yerdeyse kütüphanede yolunu `adbPath` ile verin; örnek uygulamada bunun için alan yoktur.
- Ağ ve `SocketLanEnabled` gerekmez.
- **Birden fazla cihaz takılıysa** hangisine bağlanılacağını seri no ile verin; takılı cihazları kütüphane listeler:

```csharp
var devices = await AdbUsbTransport.ListDevicesAsync();          // adb devices -l
var target = devices.First(d => d.IsReady);                      // seri no ve model
var client = new AskClient(new AdbUsbTransport(deviceSerial: target.Serial), credentials);
```

Örnek uygulamada **USB kablo** seçilince takılı cihazlar **Cihaz** listesinde görünür; tek cihaz varsa kendiliğinden seçilir.

### Bluetooth

> **Şimdilik kapalı:** Bluetooth ve yerel REST cihazda doğrulanana kadar örnek uygulamada sunulmuyor. Kütüphanedeki `BluetoothTransport` ve `RestTransport` önizlemedir; üretimde Wi-Fi / Ethernet ya da USB kullanın.

ASK cihazda Bluetooth seri port profili (SPP) sunucusu açar; mesajlar soketteki ile aynıdır. Cihazı bir kez eşleştirin (cihazda Ayarlar → Bluetooth → görünür yapın, bilgisayardan eşleşin). İşletim sistemi eşleşmiş cihaza bir seri port açar:

- Windows: Bluetooth ayarları → Diğer Bluetooth seçenekleri → COM bağlantı noktaları → cihazın **Giden** portu (ör. `COM5`).
- macOS: `/dev/cu.<cihaz adı>`. Linux: `rfcomm bind` ile `/dev/rfcomm0`.

```csharp
var ports = BluetoothTransport.ListPorts();                         // COM3, COM5, ...
var client = new AskClient(new BluetoothTransport("COM5"), credentials);
```

Cihazda TSM parametresi `EnabledChannels` 8'i içermeli. ASK aynı anda tek Bluetooth istemcisi kabul eder. Bluetooth için kütüphane Microsoft'un `System.IO.Ports` paketini kullanır (tek bağımlılık).

### Yerel REST (HTTP)

> **Şimdilik kapalı:** Bluetooth ve yerel REST cihazda doğrulanana kadar örnek uygulamada sunulmuyor. Kütüphanedeki `BluetoothTransport` ve `RestTransport` önizlemedir; üretimde Wi-Fi / Ethernet ya da USB kullanın.

Bağlantı tutamayan ortamlar (web sunucusu, betik, başka dil) için: her istek ayrı bir `POST /v1/messages`, lisans başlıkta. `RestTransport` bunu `AskClient`'ın akışına çevirir; kod soketteki ile aynıdır:

```csharp
var client = new AskClient(new RestTransport("192.168.1.50", 9200), credentials);
```

Farklar: ara aşamalar (`EVENT`) canlı gelmez, son yanıtla birlikte gelir; ödeme yanıtı en çok 15 dakika beklenir. Cihazda `EnabledChannels` 6'yı, başka bilgisayardan erişim için `RestLanEnabled`'ı içermeli. Doğrudan HTTP ile kullanım: `docs/PROTOKOL.md` §7.

### Kendi yolunuz

Protokol yalnızca çift yönlü bir bayt akışı ister. Yeni bir yol eklemek için `IAskTransport` arayüzünü uygulayıp bir `Stream` döndürmeniz yeterlidir; kütüphanenin geri kalanı değişmez. Cihazdaki bir Android uygulaması için AIDL kanalı vardır (`docs/PROTOKOL.md` §7).

---

## Örnek uygulamayı çalıştırma ve dağıtma

```bash
dotnet run --project src/Payera.Ask.SampleApp                    # geliştirme

# Tek dosya, .NET kurulumu gerektirmeyen paket:
dotnet publish src/Payera.Ask.SampleApp -c Release -r win-x64   --self-contained -p:PublishSingleFile=true
dotnet publish src/Payera.Ask.SampleApp -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true
dotnet publish src/Payera.Ask.SampleApp -c Release -r osx-x64   --self-contained -p:PublishSingleFile=true
```

Ekran:

- **Sol:** Cihaza bağlanma (Wi-Fi/Ethernet, USB kablo; Bluetooth ve REST şimdilik kapalı, `ConnectionViewModel.BluetoothOffered` / `RestOffered`). Bağlanınca cihazın seri no'su, ödeme alıp alamayacağı, kipi ve hizmet dışı nedeni, lisans süresi, ASK sürümü ve gecikmesi. Altında terminal işlemleri (gün sonu, son fiş, banka listesi, terminal bilgisi, kesinti kurtarma, POS menüsü) ve kurulum-bakım komutları; lisansın izin vermediği soluk.
- **Bağlantı ayarları** (yol, IP, port, istemci kodu, USB cihazı) kullanıcı klasörüne kaydedilir (Windows: `%AppData%\Payera\AskSampleApp\settings.json`). İstemci kodu yazıldığı anda kaydedilir. **Lisans anahtarı diske yazılmaz**; alandaki göz düğmesi anahtarı görmeyi sağlar, bağlanınca yeniden gizlenir. Kendi uygulamanızda anahtarı işletim sisteminin gizli deposunda (Windows: DPAPI / Credential Manager, macOS: Keychain) tutun.
- **Orta:** Satış, ön provizyon, iptal, iade ve sorgu (ASK'daki sonuç ya da TechPOS'taki işlem). Enter işlemi başlatır.
- **Sağ:** Cihazın o anki durumu (kart bekleniyor, provizyon bekleniyor) ve işlem bitince TechPOS'un fişi ile kart, RRN, işlem no, batch, banka, terminal ve işyeri bilgisi. Fiş kopyalanıp kaydedilebilir. Esc beklemeyi bırakır.
- **Alt:** Son işlemler (onaylı satış buradan iptal ya da iade edilir) ve mesaj trafiği: cihazla aradaki ham JSON, oluş sırasıyla; arama, kopyalama, `.txt` / `.jsonl` kaydetme.
- **Güncelleme:** Yeni sürüm yayımlandıysa açılışta güncelleme penceresi çıkar; "Daha sonra" denirse üst çubukta "yeni sürüm yayımlandı" düğmesi kalır ([Güncelleme denetimi](#güncelleme-denetimi)).

Tema işletim sistemini izler. Zorlamak için `ASK_THEME=Light` ya da `ASK_THEME=Dark`.

## Kod düzeni

Okuma sırası önerisi: `samples/Payera.Ask.QuickStart` (en kısa entegrasyon) → `AskClient.cs` (genel API) → `PaymentViewModel.RunAsync` (bir kasa uygulamasında hata akışı).

```
samples/Payera.Ask.QuickStart/  Arayüzsüz en kısa entegrasyon (.NET 8 ve .NET Framework 4.8): bağlantı yolu seçimi,
                                satış, üç sonuç, TechPOS yanıtı, kurtarma, gün sonu
samples/nodejs/, samples/java/  .NET dışı diller: soket ve REST, bağımlılıksız
samples/android/                Cihazdaki Android uygulaması için AIDL dosyaları ve Kotlin istemci

src/Payera.Ask.Client/          ENTEGRASYON KÜTÜPHANESİ (projenize eklenen tek parça)
  AskClient.cs                  Genel API: ödeme, sonuç sorgusu (Wait), TechPOS'un açık metotları, kurtarma, durum
  AskClientOptions.cs           Süre ayarları
  Models/Requests.cs            SaleRequest (SaleType), VoidRequest, RefundRequest, PreAuthCancelRequest
  Models/Results.cs             PaymentResult (sabit 17 alan, SlipText, Pos), PosResponse, DeviceStatus, PaymentStage (EcrStatus)
  Models/Terminal.cs            EndOfDayResult, Acquirer, CommandResult, TerminalInfo, TerminalCommand
  Errors/                       AskErrorException, PaymentInterruptedException, AskErrorCodes
  Transport/                    IAskTransport, TcpTransport (Wi-Fi/LAN), AdbUsbTransport (USB), BluetoothTransport (SPP),
                                RestTransport (yerel REST), FrameCodec
  Discovery/                    AskDiscovery: aynı ağdaki ASK'lı cihazları bulma (UDP 9001)
  Protocol/                     Tel mesajları, JSON (source generator), bağlantı ve istek eşleme

src/Payera.Ask.SampleApp/       Örnek masaüstü uygulaması: Avalonia 12 + CommunityToolkit.Mvvm
  Services/DeviceSession.cs     AskClient'ın ömrü; olayların arayüz iş parçacığına taşınması
  Services/UpdateChecker.cs     Yeni sürüm denetimi: GitHub'daki yayımlanmış sürümler (ReleaseNotes.cs: sürüm notu)
  Services/UpdateInstaller.cs   Yeni paketi indirme, doğrulama ve yan klasöre kurma
  ViewModels/UpdateViewModel    Güncelleme penceresinin akışı (Views/UpdateWindow.axaml)
  ViewModels/PaymentViewModel   İşlem formu; RunAsync üç sonucun kasada nasıl ele alınacağını gösterir
  ViewModels/TerminalOps...     Terminal işlemleri ve bakım; lisansa göre açma
  ViewModels/ScreenViewModel    Sağdaki terminal ekranı: aşama, fiş, rapor
  ViewModels/Display.cs         Ekrandaki bütün Türkçe metinler ve TechPOS fiş verisinin okunması
  Views/                        XAML görünümler (derlenmiş bağlamalar)
  App.axaml                     Tasarım sistemi: renkler (açık/koyu), yazı ölçeği, kart, düğme ve menü stilleri
  Themes/Icons.axaml            Menü ve düğme ikonları

tools/Payera.Ask.Simulator/     Cihaz yerine geçen ASK simülatörü (protokolü kütüphaneden bağımsız uygular)
tests/Payera.Ask.Client.Tests/  Kütüphanenin testleri, gerçek TCP üzerinden simülatöre karşı
tests/Payera.Ask.SampleApp.Tests/  Örnek uygulamanın güncelleme denetimi ve kurulumu (ağa çıkmadan)
```

## Testler

```bash
dotnet test
```

Testler gerçek TCP üzerinden simülatöre karşı çalışır: kimlik doğrulama, ara aşamalar, her sonuç türü, yinelenen referans, meşgul ve hizmet dışı cihaz, lisansın her istekte denetlenmesi, beklemeli sonuç sorgusu, fiş metni, iptal/iade, heartbeat ve **ödeme sırasında kopan bağlantıdan kurtarma**. `ProtocolTests` tel biçimini ham JSON ile sınar (17 alanlı `RESULT` ve `Pos`, lisansla açılan riskli mesajlar, sürüm denetimi). `TransportTests` yerel REST'i simülatörün gerçek HTTP ucuna karşı uçtan uca, Bluetooth'u donanımsız sınanabilen kısmıyla sınar.

## Sorun giderme

| Belirti | Neden / çözüm |
|---|---|
| "Ağda bul" cihazı bulmuyor | Cihazda ASK 1.0.4 ya da üstü, TSM'de `SocketLanEnabled = true` olmalı ve bilgisayar cihazla aynı alt ağda olmalı (misafir Wi-Fi'ı ve farklı VLAN'lar ayrı ağdır). Ağ yöneticisi UDP 9001'i engellemiş olabilir. IP'yi servis menüsünden okuyup elle girin. |
| Wi-Fi'de "cihaz yanıt verdi ama … portu bağlantı kabul etmiyor" | Ağ doğru, cihaza ulaşılıyor. Port yanlış (TSM `SocketPort`, varsayılan 9000) ya da ASK yerel ağa kapalı. ASK varsayılan olarak yalnızca cihazın kendisini dinler: cihazın TSM parametresinde `SocketLanEnabled = true` olmalı (port `SocketPort` ile aynı). O zamana kadar USB kablo kullanın. |
| Wi-Fi'de "adresine ulaşılamadı" | IP yanlış ya da bilgisayar ve cihaz farklı ağda (cihazın IP'si: Ayarlar → Wi-Fi). |
| "sn içinde ulaşılamadı" | Cihaz kapalı ya da uykuda, IP yanlış, bilgisayar ve cihaz farklı ağda; USB'de kablo çıkmış. |
| "bağlantıyı açtı ama hemen kapattı" | TCP açıldı ama cihaz hemen kapattı: ASK çalışmıyor, `EnabledChannels` 2'yi içermiyor, port `SocketPort` ile aynı değil ya da (USB'de) yönlendirme boşa düşüyor. |
| "kimlik doğrulamaya yanıt vermedi" | Port açık ama karşıdaki ASK değil (yanlış port) ya da ASK takılmış. |
| "Cihaz bağlantıyı kapattı … tek istemciye hizmet verir" | Bağlıyken koptu. ASK aynı anda tek istemciye hizmet verir: aynı cihaza başka bir kasa ya da uygulama bağlandıysa eski bağlantı kapanır. ASK yeniden başlamış ya da cihaz uykuya geçmiş de olabilir. `AskClient.DisconnectReason` nedeni verir. |
| `IN_PROGRESS` ödeme başlatırken | Aynı referanslı önceki deneme cihazda sürüyor. Çekim olabilir: `RecoverPaymentAsync` ile sonucu bekleyin, yeni ödeme açmayın. |
| `DUPLICATE_REFERENCE` | Aynı referansla farklı tutar, taksit ya da türde bir işlem yapılmış. Önce o referansın sonucunu getirin; ayrı bir işlemse yeni referans üretin. |
| `CS8370` (.NET Framework projesinde) | Projenin C# sürümü 7.3. `.csproj`'a `<LangVersion>9.0</LangVersion>` (ya da `latest`) ekleyin. |
| "adb … sn içinde yanıt vermedi", "offline" | adb takıldı ya da cihaz USB'de yanıt vermiyor: kabloyu çıkarıp takın; düzelmezse `adb kill-server`. |
| `LICENSE_INVALID` | İstemci kimliği ya da lisans anahtarı yanlış ya da lisans TSM'de kaldırıldı. `dev` / `dev-license` yalnızca TSM'den henüz lisans almamış geliştirme yapısında geçer; cihaz TSM'den lisans aldıysa orada tanımlı değerleri kullanın. Bağlıyken de gelebilir. |
| `LICENSE_EXPIRED`, `CHANNEL_DISABLED` | Lisansın süresi (tolerans dahil) doldu ya da lisans bu kanalı kapsamıyor. Bağlıyken de, herhangi bir istekte gelebilir; lisans TSM'de düzelince aynı bağlantı çalışır. |
| `PROTOCOL_UNSUPPORTED` | Cihazdaki ASK protokol 2'yi tanımıyor. Cihazdaki ASK'yı 0.2.3 ya da üstüne güncelleyin. |
| `OPERATION_NOT_ALLOWED` | Lisans bu işleme izin vermiyor (`Message` işlemin adını söyler) ya da (gün sonunda) TSM'de uzaktan gün sonu kapalı. İzinli işlemler `ConnectAsync`'in döndürdüğü `DeviceInfo.Operations` listesindedir; adlar `AskOperations` sabitleridir (ör. `device.Supports(AskOperations.EndOfDay)`). Katalog 28 işlemdir (18'i TechPOS'un ödeme işlem türleri); satış türleri ayrı izindir (`Sale` tek çekim, `Installment`, `VariableInstallment`, `PointsSale`); asıl işlemle ya da TechPOS numarasıyla iade `RefundWithRrn`, bu uygulamadan açılmış ön provizyonun iptali `PreAuthVoid` ister; riskli olanlar (`AskOperations.Risky`) lisansta açıkça listelenmelidir. `AskOperations.Unsupported` işlemleri TechPOS henüz istemeye açmadı: lisansta olsa da `Supports` false döner. |
| `CHANNEL_DISABLED` | Lisansınız bu kanalı (soket, Bluetooth, REST, AIDL) kapsamıyor ya da AIDL'de imza listesi boş. TSM'de lisansın `Channels` listesine ekletin. |
| Bluetooth portu açılmıyor | Cihaz eşleşmiş ve yakında mı, **Giden** COM portu mu seçili, portu başka program tutuyor mu, cihazda `EnabledChannels` 8 var mı. |
| REST'e bağlanılamıyor | Cihazda `EnabledChannels` 6, başka bilgisayardan erişim için `RestLanEnabled` açık mı; port 9200 mü. |
| `Birden fazla cihaz takılı` | USB'de hedef cihazı seçin (`AdbUsbTransport(deviceSerial: ...)`). |
| `DEVICE_UNAVAILABLE` ya da durum "ödeme alamıyor" | `GetStatusAsync` ile `Mode` ve `OutOfServiceReason`'a bakın: `POS_DOWN` ise TechPOS'un açık ve terminalin kurulu olduğunu, `NTP` ise **cihaz saatinin doğru** olduğunu kontrol edin. Saati yanlış cihaz TSM ile eşitlenemez. |
| `USB ile bağlı cihaz bulunamadı` | Kablo, USB hata ayıklama ya da cihaz ekranındaki izin onayı. |
| Simülatöre bağlanınca başka bir cihaz yanıt veriyor | Bilgisayarda elle açılmış (ya da eski sürümden kalma) bir `adb forward tcp:9000` var: 127.0.0.1:9000'i adb tutuyor. `adb forward --list` ile görün, `adb forward --remove tcp:9000` ile kaldırın ya da simülatörü `-- --port 9100` ile başlatın. |

---

## Sürümler

Sürüm numarası `BÜYÜK.KÜÇÜK.YAMA` biçimindedir ve her güncellemede artırılır:

| Değişiklik | Örnek | Anlamı |
|---|---|---|
| YAMA | 1.0.0 → 1.0.1 | Hata düzeltmesi, metin değişikliği |
| KÜÇÜK | 1.0.x → 1.1.0 | Yeni özellik; mevcut entegrasyonlar bozulmaz |
| BÜYÜK | 1.x.x → 2.0.0 | Entegratörün kodunu değiştirmesini gerektiren değişiklik |

Sürüm tek yerde tutulur (`Directory.Build.props`). Uygulama ekranı, simülatör ve `ProductInfo.Version` oradan okur. Sürümü artırmak için:

```bash
pwsh scripts/Set-Version.ps1 1.0.1      # Windows PowerShell'de: powershell -File scripts/Set-Version.ps1 1.0.1
```

Betik `Directory.Build.props`'u, bu belgeyi ve kod dosyalarının başlıklarını birlikte günceller. Ardından [CHANGELOG.md](CHANGELOG.md)'ye yeni sürümün notunu ekleyin.

Kendi uygulamanızda kullandığınız kütüphane sürümünü kodda okuyabilirsiniz:

```csharp
Console.WriteLine($"{ProductInfo.Product} {ProductInfo.Version}");
Console.WriteLine(ProductInfo.RepositoryUrl);   // sürümlerin yayımlandığı depo
```

### Yayımlama

Sürümler GitHub'da yayımlanır: https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases. Depo adresi de tek yerdedir (`Directory.Build.props` içinde `RepositoryUrl`). Bir sürümü yayımlamak için:

1. `scripts/Set-Version.ps1` ile sürümü artırın.
2. [CHANGELOG.md](CHANGELOG.md)'de sürümün başlığına tarihi yazın (`## <sürüm> — yyyy-AA-gg`) ve notunu tamamlayın. **Bu bölüm sürüm notudur:** GitHub'daki sürüm sayfasında ve uygulamanın güncelleme penceresinde aynen görünür.
3. Değişikliği `main`'e birleştirin.
4. Yayımlayın:

```bash
pwsh scripts/Release.ps1 -DryRun        # denetler ve paketi üretir; GitHub'a hiçbir şey göndermez
pwsh scripts/Release.ps1                # yayımlar (önce özeti gösterip onay ister)
pwsh scripts/Release.ps1 -Update        # yayımlanmış sürümü günceller: belgeler, eksik paket, sürüm notu
```

Betik çalışma kopyasının temiz ve `main`'in `origin/main` ile aynı olduğunu, CHANGELOG bölümünün tarihli olduğunu ve sürümün daha önce yayımlanmadığını denetler; testleri çalıştırır, iki paketi üretir (`scripts/Publish.ps1`: tam paket ve yalnızca uygulama), `v<sürüm>` etiketini oluşturur, kodu ve etiketi GitHub'a gönderir ve sürümü paketlerle birlikte açar. README'nin başındaki indirme bağlantılarını `scripts/Set-Version.ps1` yeni sürüme çevirir.

Yayımlanmış bir sürümde belgeyi düzeltmek ya da sonradan paket eklemek için `-Update` kullanın: GitHub'daki `main`'i bu içeriğe getirir, sürümde olmayan paketleri ekler ve sürüm notunu CHANGELOG'la eşitler. Yayımlanmış paketleri değiştirmez, etiketlere dokunmaz; uygulamanın kodu değiştiyse sürümü artırıp yeni sürüm yayımlayın.

GitHub deposu yayın içindir, geliştirme geçmişi GitLab'da kalır:

- **Her sürüm GitHub'a tek commit olarak gider** (`Sürüm <sürüm>`; içeriği `main`'in o anki hali). Commit'in yazarı geliştiricinin kendi adresi değil, yayın kimliğidir (`-PublisherName`, `-PublisherEmail`; varsayılan `community@payera.com.tr`). GitHub'da doğrudan değişiklik yapmayın: bir sonraki yayım onu ezer.
- **Yayımı yayın hesabı yapar.** GitHub CLI (`gh`) kurulu olmalı ve depoya yazabilen hesapla bir kez oturum açılmalıdır: `gh auth login --hostname github.com --git-protocol https --web`. Ardından `gh auth switch` ile kendi hesabınıza dönün. Betik yayın hesabını (`-Account`, varsayılan `payeradeveloper`) yalnızca çalıştığı sürece kullanır; `gh`'deki etkin hesap değişmez, başka depolardaki çalışmanız kendi hesabınızla sürer.

### Güncelleme denetimi

Örnek uygulama açılışta ve açık kaldıkça 6 saatte bir GitHub'daki yayımlanmış sürümlere bakar (`UpdateChecker`). Çalışan sürümden yenisi varsa güncelleme penceresi açılır: aradaki her sürümün notu gösterilir ve güncelleme sorulur. Soru her açılışta yinelenir.

- **Güncelle:** `AskSampleApp-<sürüm>-<platform>.zip` paketi (tam paket; yalnızca uygulama paketini kullanan kopyada da) indirilir, boyutu ve GitHub'ın bildirdiği SHA-256 özeti doğrulanır, çalışan kopyanın **yanına** aynı adlı klasöre açılır ve yeni sürüm başlatılır (`UpdateInstaller`). Eski klasöre dokunulmaz: içindeki `Kaynak` ve `Entegrasyon` değiştirilmiş olabilir. Bağlantı ayarları ve kayıtlı lisans anahtarı kullanıcı klasöründe durduğu için yeni sürüme taşınır. Kısayolunuz varsa yeni klasöre yönlendirin.
- **Kaynak koddan çalışan kopya** (`dotnet run`, IDE) kendini güncellemez; düğme sürüm sayfasını açar.
- İnternet yoksa, GitHub yanıt vermezse ya da saatlik sorgu sınırı dolduysa denetim sessizce atlanır; uygulamanın çalışması etkilenmez. Cihazda işlem sürerken pencere açılmaz, işlem bitince sorulur.
- Uygulama GitHub'a yalnızca sürüm listesini sorar (`api.github.com`); cihaz, lisans ya da bilgisayarla ilgili bilgi göndermez. Paket yalnızca bu deponun sürüm dosyalarından indirilir.

Kendi uygulamanıza aynı denetimi eklemek isterseniz `Services/UpdateChecker.cs` ve `Services/UpdateInstaller.cs` arayüzden bağımsızdır.

## Üçüncü taraf varlıklar

| Varlık | Lisans |
| --- | --- |
| IBM Plex Sans / Mono yazı tipleri (`Assets/Fonts`) | SIL Open Font License 1.1 (`OFL.txt`) |
| Microsoft Fluent UI System Icons (`Themes/Icons.axaml`) | MIT |
| System.IO.Ports (kütüphane, Bluetooth seri portu; Microsoft .NET paketi) | MIT |

## Sorun bildirirken

Bu örnek uygulama **PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş.** ürünüdür.

Bir sorunu Payera'ya iletirken uygulamanın sürümünü ve **Mesaj trafiği** sekmesinden **Kaydet** ile aldığınız dosyayı (`.txt` ya da `.jsonl`) ekleyin; ilgili mesajları aramayla süzüp **Kopyala** ile de yapıştırabilirsiniz. Lisans anahtarı günlükte zaten maskelidir.
