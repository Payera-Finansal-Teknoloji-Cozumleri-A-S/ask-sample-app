# Örnek uygulama ve simülatör

> Payera ASK Örnek Uygulama · Sürüm 1.0.4 · [Ana sayfa](../README.md)

Paketlerde ne olduğu, cihaz olmadan nasıl deneneceği, ekranda neyin nerede durduğu ve uygulamanın kendini nasıl güncellediği.

## Paketler

Her sürüm **[GitHub'daki sürümler sayfasında](https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases/latest)** iki paketle yayımlanır. İkisi de kod derlemeden çalışır: zip'i açın, `AskSampleApp.exe`'ye çift tıklayın; .NET kurulumu gerekmez. Her sürümün notu aynı sayfadadır; paketin doğru sürüm olduğundan emin olmak için e-postayla gelen ek yerine bu sayfayı kullanın.

| Paket | Kimler için | İçinde ne var |
|---|---|---|
| **Uygulama**<br>`AskSampleApp-<sürüm>-win-x64-uygulama.zip`<br>[İndir · Sürüm 1.0.4](https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases/download/v1.0.4/AskSampleApp-1.0.4-win-x64-uygulama.zip) | Uygulamayı yalnızca kullanacaklar: saha testi, deneme | `AskSampleApp.exe`, `BENIOKU.txt` ve USB kablo için `platform-tools/` (adb). Kaynak kod, simülatör ve entegrasyon dosyaları yoktur. |
| **Tam paket**<br>`AskSampleApp-<sürüm>-win-x64.zip`<br>[İndir · Sürüm 1.0.4](https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases/download/v1.0.4/AskSampleApp-1.0.4-win-x64.zip) | Yazılım evleri | Aşağıdaki tablonun tamamı. |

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

> İmzasız exe ilk açılışta "Windows kişisel bilgisayarınızı korudu" uyarısı verebilir: **Ek bilgi → Yine de çalıştır**.

Yayımlanan paketler Windows 64 bit içindir. macOS için paketi kaynak koddan üretebilirsiniz: [Paket üretme](GELISTIRME.md#paket-üretme).

## Simülatör: cihaz olmadan deneme

Simülatör (`AskSimulator.exe`) cihazın yerine geçer ve ASK ile aynı protokolü konuşur. Tam pakettedir.

1. `AskSimulator.exe`'yi açın. Konsol penceresinde "Dinleniyor: 0.0.0.0:9000" yazar.
2. `AskSampleApp.exe`'yi açın.
3. **Wi-Fi / Ethernet** · IP adresi `127.0.0.1` · port `9000` · istemci kodu `dev` · lisans anahtarı `dev-license` ile **Bağlan**'a basın.
4. **Satışı başlat**'a basın.

Simülatörde sonuç tutarın kuruşuna göre belirlenir; her durumu cihaz olmadan deneyebilirsiniz:

| Tutar | Sonuç |
|---|---|
| `…,51` | Reddedildi (banka kodu 51) |
| `…,52` | Zaman aşımı |
| `…,53` | Müşteri vazgeçti |
| `…,54` | Sonuç belirsiz |
| diğer | Onaylandı |

### Simülatörün seçenekleri

Simülatörü komut satırından seçeneklerle açarak cihazın ve TSM'nin diğer durumlarını taklit edebilirsiniz. Örneğin kısıtlı bir lisans için izinli işlemleri verin; uygulama izin verilmeyen komutları soluk gösterir:

```bash
AskSimulator.exe --operations SALE,VOID,REFUND
```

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
| `--port 9100` | Dinlenecek port (varsayılan 9000) |
| `--rest-port 9200` | Yerel REST ucunu da açar (`POST /v1/messages`) |
| `--no-discovery` | "Ağda bul" sorularını yanıtlamaz (ASK 1.0.4 öncesi gibi) |

Kaynak koddan çalıştırırken seçenekler `--` işaretinden sonra gelir: `dotnet run --project tools/Payera.Ask.Simulator -- --print-owner 2`.

## Ekran

![Örnek uygulama: simülatöre bağlı, onaylanmış bir satış](images/uygulama.png)

- **Sol:** Cihaza bağlanma (Wi-Fi/Ethernet, USB kablo; Bluetooth ve REST şimdilik kapalı, `ConnectionViewModel.BluetoothOffered` / `RestOffered`). Bağlanınca cihazın seri no'su, ödeme alıp alamayacağı, kipi ve hizmet dışı nedeni, lisans süresi, ASK sürümü ve gecikmesi. Altında terminal işlemleri (gün sonu, son fiş, banka listesi, terminal bilgisi, kesinti kurtarma, POS menüsü) ve kurulum-bakım komutları; lisansın izin vermediği soluk.
- **Bağlantı ayarları** (yol, IP, port, istemci kodu, USB cihazı) kullanıcı klasörüne kaydedilir (Windows: `%AppData%\Payera\AskSampleApp\settings.json`). İstemci kodu yazıldığı anda kaydedilir. **Lisans anahtarı "Lisans anahtarını kaydet" seçiliyse saklanır (baştan seçilidir):** Windows'ta kullanıcı hesabınıza bağlı şifrelenir (DPAPI), macOS ve Linux'ta yalnızca sizin okuyabildiğiniz bir dosyaya yazılır; seçimi kaldırınca silinir. Alandaki göz düğmesi anahtarı görmeyi sağlar, bağlanınca yeniden gizlenir. Kendi uygulamanızda anahtarı işletim sisteminin gizli deposunda (Windows: DPAPI / Credential Manager, macOS: Keychain) tutun.
- **Orta:** Satış, ön provizyon, iptal, iade ve sorgu (ASK'daki sonuç ya da TechPOS'taki işlem). Enter işlemi başlatır.
- **Sağ:** Cihazın o anki durumu (kart bekleniyor, provizyon bekleniyor) ve işlem bitince TechPOS'un fişi ile kart, RRN, işlem no, batch, banka, terminal ve işyeri bilgisi. Fiş kopyalanıp kaydedilebilir. Esc beklemeyi bırakır.
- **Alt:** Son işlemler (onaylı satış buradan iptal ya da iade edilir) ve mesaj trafiği: cihazla aradaki ham JSON, oluş sırasıyla; arama, kopyalama, `.txt` / `.jsonl` kaydetme.
- **Güncelleme:** Yeni sürüm yayımlandıysa açılışta güncelleme penceresi çıkar; "Daha sonra" denirse üst çubukta "yeni sürüm yayımlandı" düğmesi kalır ([Güncelleme denetimi](#güncelleme-denetimi)).

Tema işletim sistemini izler. Zorlamak için `ASK_THEME=Light` ya da `ASK_THEME=Dark`.

## Güncelleme denetimi

Örnek uygulama açılışta ve açık kaldıkça 6 saatte bir GitHub'daki yayımlanmış sürümlere bakar (`UpdateChecker`). Çalışan sürümden yenisi varsa güncelleme penceresi açılır: aradaki her sürümün notu gösterilir ve güncelleme sorulur. Soru her açılışta yinelenir.

- **Güncelle:** `AskSampleApp-<sürüm>-<platform>.zip` paketi (tam paket; yalnızca uygulama paketini kullanan kopyada da) indirilir, boyutu ve GitHub'ın bildirdiği SHA-256 özeti doğrulanır, çalışan kopyanın **yanına** aynı adlı klasöre açılır ve yeni sürüm başlatılır (`UpdateInstaller`). Eski klasöre dokunulmaz: içindeki `Kaynak` ve `Entegrasyon` değiştirilmiş olabilir. Bağlantı ayarları ve kayıtlı lisans anahtarı kullanıcı klasöründe durduğu için yeni sürüme taşınır. Kısayolunuz varsa yeni klasöre yönlendirin.
- **Kaynak koddan çalışan kopya** (`dotnet run`, IDE) kendini güncellemez; düğme sürüm sayfasını açar.
- İnternet yoksa, GitHub yanıt vermezse ya da saatlik sorgu sınırı dolduysa denetim sessizce atlanır; uygulamanın çalışması etkilenmez. Cihazda işlem sürerken pencere açılmaz, işlem bitince sorulur.
- Uygulama GitHub'a yalnızca sürüm listesini sorar (`api.github.com`); cihaz, lisans ya da bilgisayarla ilgili bilgi göndermez. Paket yalnızca bu deponun sürüm dosyalarından indirilir.

Kendi uygulamanıza aynı denetimi eklemek isterseniz `Services/UpdateChecker.cs` ve `Services/UpdateInstaller.cs` arayüzden bağımsızdır.

## Sorun bildirirken

Bir sorunu Payera'ya iletirken uygulamanın sürümünü ve **Mesaj trafiği** sekmesinden **Kaydet** ile aldığınız dosyayı (`.txt` ya da `.jsonl`) ekleyin; ilgili mesajları aramayla süzüp **Kopyala** ile de yapıştırabilirsiniz. Lisans anahtarı günlükte zaten maskelidir.
