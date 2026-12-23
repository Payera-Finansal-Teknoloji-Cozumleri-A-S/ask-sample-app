# Cihaza bağlanma

> Payera ASK Örnek Uygulama · Sürüm 1.0.4 · [Ana sayfa](../README.md)

Örnek uygulamanın ya da kendi yazılımınızın gerçek bir Payera cihazına bağlanması için gerekenler ve bağlantı yolları: Wi-Fi / Ethernet, USB kablo, Bluetooth ve yerel REST.

## Önce hazır olması gerekenler

Gerçek cihaza bağlanmadan önce dört şey hazır olmalı. Cihazsız başlamak için 1 ve 2'yi beklemeden [simülatörle](UYGULAMA.md#simülatör-cihaz-olmadan-deneme) çalışabilirsiniz (`dev` / `dev-license`).

1. **Lisans.** Payera her entegratöre bir **istemci kodu** (`ClientId`) ve **lisans anahtarı** (`LicenseKey`) verir ve lisansı TSM'de tanımlar. Lisansta şunlar belirlenir:
   - `Operations`: izin verilen işlemler. Terminal bakım komutları (`AskOperations.Risky`) ayrıca açıkça listelenir. İşlem sonucu (`RESULT`) ve cihaz durumu (`STATUS`) lisans işlemi değildir, her zaman açıktır.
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

## Hangi bağlantıyı seçmeliyim?

Kod her yolda aynıdır; yalnızca `AskClient`'a verilen taşıma (`IAskTransport`) değişir. Hangi kanalların açık olduğuna cihazın TSM parametreleri karar verir.

| Durum | Taşıma | Cihazda gereken (TSM parametresi) |
|---|---|---|
| Kasa bilgisayarı cihazla aynı ağda | `new TcpTransport("192.168.1.50")` (port 9000) | `EnabledChannels` 2 ve `SocketLanEnabled = true` |
| Cihaz bilgisayara kabloyla bağlı | `new AdbUsbTransport()` | `EnabledChannels` 2; cihazda USB hata ayıklama açık (adb paketle gelir) |
| Ağ yok, kablosuz (otomat, mobil kasa) | `new BluetoothTransport("COM5")` | `EnabledChannels` 8; cihazla bir kez eşleşme |
| Bağlantı tutamayan ortam (web sunucusu, betik) | `new RestTransport("192.168.1.50")` (port 9200) | `EnabledChannels` 6; başka bilgisayardan erişim için `RestLanEnabled = true` |
| Satış uygulaması cihazın kendisinde (Android) | AIDL: `samples/android` | `EnabledChannels` 5; lisansta uygulamanın imza özeti (`AppSignatures`) |

Lisansınızın `Channels` listesi seçtiğiniz kanalı da kapsamalı; kapsamıyorsa `CHANNEL_DISABLED`. Her yolun ayrıntısı aşağıdadır.

> **Şimdilik kapalı:** Bluetooth ve yerel REST cihazda doğrulanana kadar örnek uygulamada sunulmuyor. Kütüphanedeki `BluetoothTransport` ve `RestTransport` önizlemedir; üretimde Wi-Fi / Ethernet ya da USB kullanın.

## Wi-Fi ve Ethernet (yerel ağ)

```csharp
new TcpTransport("192.168.1.50", 9000)
```

- Bilgisayar ve cihaz aynı ağda olmalı.
- ASK varsayılan olarak yalnızca cihazın kendisinden bağlantı kabul eder. Yerel ağdan erişim için cihazın TSM parametresinde **`SocketLanEnabled = true`** olmalı ve ASK 1.0.4 ya da üstü kurulu olmalı.

**IP yazmadan bulma (ASK 1.0.4+).** `AskDiscovery` aynı ağdaki ASK'lı cihazları bulur; örnek uygulamada "Ağda bul" düğmesidir:

```csharp
using Payera.Ask.Client.Discovery;

var devices = await AskDiscovery.DiscoverAsync();          // yaklaşık 2,5 saniye
foreach (var d in devices)
    Console.WriteLine($"{d.Model} {d.Serial}  {d.Host}:{d.SocketPort}  ASK {d.AskVersion}");

var device = devices.Single(d => d.Serial == "123456789");
await using var client = new AskClient(new TcpTransport(device.Host, device.SocketPort), credentials);
```

- Bilgisayar UDP 9001'e `{"Type":"DISCOVER"}` sorusunu yayınlar; küçük ağlarda (/22 ve daha küçük) her adrese tek tek de sorar, çünkü bazı Wi-Fi erişim noktaları yayın paketini iletmez. Yalnızca `SocketLanEnabled = true` olan ve aynı alt ağdaki cihazlar yanıt verir.
- Bulmak bağlanma izni değildir; bağlantı yine lisansla kurulur. Yanıtta lisans ya da işyeri bilgisi yoktur.
- Yanıt doğrulanmaz: aynı seri numarası iki adresten gelirse (Wi-Fi ve kablo, ya da taklit eden bir bilgisayar) ikisi de listelenir; cihazın servis menüsündeki IP adresiyle aynı olanı seçin.
- Bulunamazsa IP'yi cihazın servis menüsünden okuyup elle girin. ASK 1.0.4 öncesi sürümler yanıt vermez. Ağdaki güvenlik duvarı UDP 9001'i engelliyor olabilir.
- Simülatör de yanıt verir (`--no-discovery` ile kapatılır).

## USB kablo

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

## Bluetooth

> **Şimdilik kapalı:** Bluetooth ve yerel REST cihazda doğrulanana kadar örnek uygulamada sunulmuyor. Kütüphanedeki `BluetoothTransport` ve `RestTransport` önizlemedir; üretimde Wi-Fi / Ethernet ya da USB kullanın.

ASK cihazda Bluetooth seri port profili (SPP) sunucusu açar; mesajlar soketteki ile aynıdır. Cihazı bir kez eşleştirin (cihazda Ayarlar → Bluetooth → görünür yapın, bilgisayardan eşleşin). İşletim sistemi eşleşmiş cihaza bir seri port açar:

- Windows: Bluetooth ayarları → Diğer Bluetooth seçenekleri → COM bağlantı noktaları → cihazın **Giden** portu (ör. `COM5`).
- macOS: `/dev/cu.<cihaz adı>`. Linux: `rfcomm bind` ile `/dev/rfcomm0`.

```csharp
var ports = BluetoothTransport.ListPorts();                         // COM3, COM5, ...
var client = new AskClient(new BluetoothTransport("COM5"), credentials);
```

Cihazda TSM parametresi `EnabledChannels` 8'i içermeli. ASK aynı anda tek Bluetooth istemcisi kabul eder. Bluetooth için kütüphane Microsoft'un `System.IO.Ports` paketini kullanır (tek bağımlılık).

## Yerel REST (HTTP)

> **Şimdilik kapalı:** Bluetooth ve yerel REST cihazda doğrulanana kadar örnek uygulamada sunulmuyor. Kütüphanedeki `BluetoothTransport` ve `RestTransport` önizlemedir; üretimde Wi-Fi / Ethernet ya da USB kullanın.

Bağlantı tutamayan ortamlar (web sunucusu, betik, başka dil) için: her istek ayrı bir `POST /v1/messages`, lisans başlıkta. `RestTransport` bunu `AskClient`'ın akışına çevirir; kod soketteki ile aynıdır:

```csharp
var client = new AskClient(new RestTransport("192.168.1.50", 9200), credentials);
```

Farklar: ara aşamalar (`EVENT`) canlı gelmez, son yanıtla birlikte gelir; ödeme yanıtı en çok 15 dakika beklenir. Cihazda `EnabledChannels` 6'yı, başka bilgisayardan erişim için `RestLanEnabled`'ı içermeli. Doğrudan HTTP ile kullanım: [PROTOKOL.md](PROTOKOL.md) §7.

## Kendi yolunuz

Protokol yalnızca çift yönlü bir bayt akışı ister. Yeni bir yol eklemek için `IAskTransport` arayüzünü uygulayıp bir `Stream` döndürmeniz yeterlidir; kütüphanenin geri kalanı değişmez. Cihazdaki bir Android uygulaması için AIDL kanalı vardır ([PROTOKOL.md](PROTOKOL.md) §7).
