# Payera ASK Örnek Uygulama

> **Sürüm 1.0.4** · Windows 64 bit · [Sürüm notları](CHANGELOG.md)

Kasa ya da satış yazılımınızı Payera POS cihazına bağlamak için gereken her şey burada: çalışan bir örnek uygulama, cihazın yerine geçen bir simülatör ve projenize ekleyeceğiniz .NET kütüphanesi.

Yazılımınız cihazdaki **Ara Satış Katmanı (ASK)** ile konuşur; satış, iptal, iade ve gün sonu gibi işlemleri oradan başlatır, sonucu oradan alır.

![Örnek uygulama: simülatöre bağlı, onaylanmış bir satış](docs/images/uygulama.png)

## İndir

| Paket | Kimler için | İçinde ne var |
|---|---|---|
| **[⬇ Uygulamayı indir](https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases/download/v1.0.4/AskSampleApp-1.0.4-win-x64-uygulama.zip)** | Saha testi, deneme | Yalnızca uygulama. Kaynak kod yok. |
| **[⬇ Tam paketi indir](https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases/download/v1.0.4/AskSampleApp-1.0.4-win-x64.zip)** | Yazılım evleri | Uygulama, simülatör, kaynak kod, .NET kütüphanesi ve örnekler. |

Kurulum gerekmez: zip'i açın, `AskSampleApp.exe`'ye çift tıklayın. Windows ilk açılışta "Windows kişisel bilgisayarınızı korudu" derse **Ek bilgi → Yine de çalıştır**'a basın.

Önceki sürümler ve sürüm notları [Sürümler sayfasındadır](https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases).

## Cihaz olmadan deneyin

Elinizde cihaz olmasa da birkaç dakikada satış denemesi yapabilirsiniz:

1. **Tam paketi** indirin ve zip'i açın.
2. `AskSimulator.exe`'yi açın. Simülatör, POS cihazının yerine geçer.
3. `AskSampleApp.exe`'yi açın, şu bilgileri girip **Bağlan**'a basın:

   | IP adresi | Port | İstemci kodu | Lisans anahtarı |
   |---|---|---|---|
   | `127.0.0.1` | `9000` | `dev` | `dev-license` |

4. Tutarı yazıp **Satışı başlat**'a basın.

Tutarın kuruşu sonucu belirler: `,51` red, `,52` zaman aşımı, `,53` müşteri vazgeçti, `,54` sonuç belirsiz; diğerleri onaylanır. Ayrıntılar: [Örnek uygulama ve simülatör](docs/UYGULAMA.md).

## Gerçek cihazla çalışın

Üç şey gerekir:

- **Lisans.** Payera'nın size verdiği istemci kodu ve lisans anahtarı.
- **Güncel cihaz.** Wi-Fi / Ethernet için cihazda ASK 1.0.4 ya da üstü, USB kablo için 0.2.3 ya da üstü kurulu olmalı.
- **Bağlantı.** Bilgisayar ve cihaz aynı ağdaysa Wi-Fi / Ethernet, değilse USB kablo. Wi-Fi / Ethernet için cihazın yerel ağa açılması gerekir; bunu Payera cihazın ayarlarından yapar. USB kablo için cihazda USB hata ayıklama açık olmalıdır.

Adım adım anlatım: [Cihaza bağlanma](docs/BAGLANTI.md).

## Kendi yazılımınıza ekleyin

.NET kullanıyorsanız `Payera.Ask.Client` kütüphanesini projenize ekleyin (.NET 8 ve üstü, .NET Framework 4.6.2 ve üstü). Kütüphane bu depodadır: [`src/Payera.Ask.Client`](src/Payera.Ask.Client). Nasıl ekleneceği [Entegrasyon kılavuzunda](docs/ENTEGRASYON.md#1-kütüphaneyi-ekleyin). Bir satış birkaç satırdır:

```csharp
using Payera.Ask.Client;
using Payera.Ask.Client.Transport;

var client = new AskClient(
    new TcpTransport("192.168.1.50"),                              // cihazın IP adresi
    new AskCredentials("istemci-kodunuz", "lisans-anahtarınız"));

await client.ConnectAsync();

var result = await client.SaleAsync(
    new SaleRequest("FIS-2026-000123", Money.FromLira(125.50m)));  // fiş numaranız ve tutar

Console.WriteLine(result.IsApproved
    ? $"Onaylandı, onay kodu {result.AuthCode}"
    : $"{result.Status}: {result.ErrorMessage}");
```

Bu, işin en kısa halidir. Gerçek bir kasada hataları ve bağlantı kopmasını da ele almanız gerekir; aksi halde müşteriden iki kez çekim yapılabilir. İptal, iade, ön provizyon, gün sonu ve fişle birlikte hepsi [Entegrasyon kılavuzunda](docs/ENTEGRASYON.md).

Başka bir dil mi kullanıyorsunuz? Java, Kotlin, Node.js, Delphi, Python ve diğerleri için [protokol belgesi](docs/PROTOKOL.md) yeterlidir; Node.js, Java ve Android (Kotlin) için [çalışan örnekler](samples) de var.

## Belgeler

| Belge | Ne anlatır |
|---|---|
| [Örnek uygulama ve simülatör](docs/UYGULAMA.md) | Paketlerin içeriği, cihazsız deneme, ekran, güncelleme |
| [Cihaza bağlanma](docs/BAGLANTI.md) | Lisans, cihaz ayarları, Wi-Fi / Ethernet ve USB |
| [Entegrasyon kılavuzu](docs/ENTEGRASYON.md) | Kendi yazılımınıza ekleme: kod örnekleri, hatalar, fiş |
| [Protokol](docs/PROTOKOL.md) | .NET dışı diller için mesaj protokolü |
| [Sorun giderme](docs/SORUN-GIDERME.md) | Sık karşılaşılan iletiler ve çözümleri |
| [Geliştirme](docs/GELISTIRME.md) | Kaynak koddan derleme, testler, paket üretme |
| [Sürüm notları](CHANGELOG.md) | Her sürümde ne değişti |

## Güncellemeler

Uygulama her açılışta yeni sürüm olup olmadığına bakar. Varsa neyin değiştiğini gösterir ve güncellemek isteyip istemediğinizi sorar; **Güncelle** derseniz yeni sürümü kendisi indirir ve açar. Bağlantı ayarlarınız yeni sürüme taşınır.

Paketi başkasına verecekseniz dosyayı değil bu sayfanın bağlantısını gönderin; böylece herkes güncel sürümü kullanır.

## Destek ve iletişim

| | |
|---|---|
| Web | [payera.com.tr](https://payera.com.tr/) |
| E-posta | [info@payera.com.tr](mailto:info@payera.com.tr) |
| Telefon | [0 216 848 1818](tel:+902168481818) |

Bir sorunu Payera'ya iletirken iki şeyi ekleyin:

- Uygulamanın sürümü (pencerenin sağ alt köşesinde yazar).
- **Mesaj trafiği** sekmesinden **Kaydet** ile aldığınız dosya. Lisans anahtarınız bu dosyada gizlenmiştir.

Sık karşılaşılan durumlar için önce [Sorun giderme](docs/SORUN-GIDERME.md) sayfasına bakın. Güvenlik açıklarını herkese açık yazmayın; [Güvenlik](SECURITY.md) sayfasındaki yolu izleyin.

## Lisans

Kaynak kod [MIT lisansı](LICENSE) ile sunulur: kendi ürününüzde kullanabilir, değiştirebilir ve dağıtabilirsiniz. Payera adı ve logosu bu lisansın kapsamında değildir. Cihaza bağlanmak için gereken istemci kodunu ve lisans anahtarını Payera ayrıca verir.

---

**PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş.** ürünüdür. Bu bir örnek uygulamadır.
