# Geliştirme

> Payera ASK Örnek Uygulama · Sürüm 1.0.4 · [Ana sayfa](../README.md)

Bu depoyu kaynak koddan derleyecek ya da değiştirecekler için.

## Depoda ne var

| Parça | Ne işe yarar |
|---|---|
| [`src/Payera.Ask.Client`](../src/Payera.Ask.Client) | **Entegrasyon kütüphanesi.** Kendi projenize ekleyeceğiniz tek şey. Arayüzden bağımsız (WinForms, WPF, Avalonia, MAUI, konsol, servis); tek bağımlılığı Microsoft'un `System.IO.Ports` paketi (Bluetooth). |
| [`samples/Payera.Ask.QuickStart`](../samples/Payera.Ask.QuickStart) | **En kısa entegrasyon örneği.** Arayüzsüz, tek dosya: bağlan, satış, hatalar, kurtarma, gün sonu. Buradan başlayın. |
| [`src/Payera.Ask.SampleApp`](../src/Payera.Ask.SampleApp) | Windows ve macOS'ta çalışan örnek masaüstü uygulaması (Avalonia). Kütüphanenin nasıl kullanılacağını gösterir. |
| [`tools/Payera.Ask.Simulator`](../tools/Payera.Ask.Simulator) | **Cihazsız geliştirme** için ASK simülatörü. ASK 1.0.9 ile aynı protokolü konuşur; `--rest-port` ile REST ucu da açar. |
| [`tests/`](../tests) | Kütüphanenin testleri (gerçek TCP üzerinden simülatöre karşı) ve örnek uygulamanın güncelleme denetimi testleri. |
| [`docs/PROTOKOL.md`](PROTOKOL.md) | .NET dışı dillerde (Java, Delphi, Python...) entegrasyon için protokol belgesi. |

## Kaynak koddan çalıştırma

Gerekenler: [.NET 10 SDK](https://dotnet.microsoft.com/download) (Windows, macOS ya da Linux).

```bash
# 1. Simülatörü başlatın (cihaz yerine geçer)
dotnet run --project tools/Payera.Ask.Simulator

# 2. Başka bir terminalde örnek uygulamayı açın
dotnet run --project src/Payera.Ask.SampleApp
```

Uygulamada **Wi-Fi / Ethernet**, adres `127.0.0.1`, port `9000`, istemci `dev`, lisans `dev-license` ile **Bağlan**'a, sonra **Satışı başlat**'a basın.

Simülatörün seçenekleri: [Simülatör](UYGULAMA.md#simülatör-cihaz-olmadan-deneme).

## Paket üretme

Dağıtılan iki paketi (tam paket ve yalnızca uygulama) üretmek için:

```bash
pwsh scripts/Publish.ps1                       # dist/AskSampleApp-<sürüm>-win-x64.zip ve ...-win-x64-uygulama.zip
pwsh scripts/Publish.ps1 win-x64, osx-arm64    # Windows + Apple Silicon Mac
```

Sürüm numarası paket adına `Directory.Build.props`'tan otomatik girer.

Yalnızca örnek uygulamayı tek dosya ve .NET kurulumu gerektirmeyecek biçimde yayınlamak için:

```bash
dotnet publish src/Payera.Ask.SampleApp -c Release -r win-x64   --self-contained -p:PublishSingleFile=true
dotnet publish src/Payera.Ask.SampleApp -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true
dotnet publish src/Payera.Ask.SampleApp -c Release -r osx-x64   --self-contained -p:PublishSingleFile=true
```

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

Testler gerçek TCP üzerinden simülatöre karşı çalışır: kimlik doğrulama, ara aşamalar, her sonuç türü, yinelenen referans, meşgul ve hizmet dışı cihaz, lisansın her istekte denetlenmesi, beklemeli sonuç sorgusu, fiş metni, iptal/iade, heartbeat ve **ödeme sırasında kopan bağlantıdan kurtarma**. `ProtocolTests` tel biçimini ham JSON ile sınar (17 alanlı `RESULT` ve `Pos`, lisansla açılan bakım mesajları, sürüm denetimi). `TransportTests` yerel REST'i simülatörün gerçek HTTP ucuna karşı uçtan uca, Bluetooth'u donanımsız sınanabilen kısmıyla sınar.

## Sürümler

Sürüm numarası `BÜYÜK.KÜÇÜK.YAMA` biçimindedir ve her güncellemede artırılır:

| Değişiklik | Örnek | Anlamı |
|---|---|---|
| YAMA | 1.0.0 → 1.0.1 | Hata düzeltmesi, metin değişikliği |
| KÜÇÜK | 1.0.x → 1.1.0 | Yeni özellik; mevcut entegrasyonlar bozulmaz |
| BÜYÜK | 1.x.x → 2.0.0 | Entegratörün kodunu değiştirmesini gerektiren değişiklik |

Sürüm tek yerde tutulur (`Directory.Build.props`). Uygulama ekranı, simülatör ve `ProductInfo.Version` oradan okur. Sürüm notları: [CHANGELOG.md](../CHANGELOG.md).

Kendi uygulamanızda kullandığınız kütüphane sürümünü kodda okuyabilirsiniz:

```csharp
Console.WriteLine($"{ProductInfo.Product} {ProductInfo.Version}");
Console.WriteLine(ProductInfo.RepositoryUrl);   // sürümlerin yayımlandığı depo
```

## Üçüncü taraf varlıklar

| Varlık | Lisans |
| --- | --- |
| IBM Plex Sans / Mono yazı tipleri (`Assets/Fonts`) | SIL Open Font License 1.1 (`OFL.txt`) |
| Microsoft Fluent UI System Icons (`Themes/Icons.axaml`) | MIT |
| Avalonia (örnek uygulamanın arayüzü) | MIT |
| CommunityToolkit.Mvvm (örnek uygulama) | MIT |
| Microsoft .NET paketleri (`System.IO.Ports`, `System.Text.Json`, `System.Threading.Channels`, `Microsoft.Bcl.AsyncInterfaces`, `System.Security.Cryptography.ProtectedData`) | MIT |
| Android Debug Bridge, adb (USB kablo; yalnızca hazır paketlerde ve NuGet paketinde, depoda yok) | Apache 2.0 ve `platform-tools/NOTICE.txt` içindeki lisanslar |
