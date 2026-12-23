# Değişiklikler

Bu dosya her sürümde güncellenir. Biçim: en yeni sürüm en üstte. Sürümleme kuralı için [Geliştirme](docs/GELISTIRME.md#sürümler).

PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş.

## 1.0.4 — 2026-12-23

### Uygulamada neler değişti

- **Lisans anahtarınız artık kaybolmuyor.** "Lisans anahtarını kaydet" kutusu eskiden kapalı geliyordu; işaretlemeyi unutunca anahtarı her açılışta yeniden yazmak gerekiyordu. Artık kutu baştan işaretli. Güncellemeden sonra anahtarı bir kez girmeniz yeterli. Anahtar bilgisayarınızda şifreli saklanır; ortak kullanılan bir bilgisayardaysanız işareti kaldırabilirsiniz, kayıtlı anahtar silinir.
- Anahtar kaydedilemezse ya da kayıtlı anahtar okunamazsa uygulama bunu artık söylüyor.
- Sol üstte artık Payera logosu var.
- Cihaza bağlanınca sol tarafta ödeme seri numarasını da görebilirsiniz.

### Yazılım evleri için önemli

- **Ödemeye `ERROR` dönmesi her zaman "para çekilmedi" demek değildir.** Belgemiz ve Node.js, Java örneklerimiz bunu eksik anlatıyordu, düzelttik. Cihaz `INTERNAL_ERROR`, `IN_PROGRESS` ya da `DUPLICATE_REFERENCE` dönerse para çekilmiş olabilir: yeni ödeme başlatmayın, önce aynı referansla `RESULT` gönderip sonucu sorun. Protokolü kendiniz kodladıysanız ya da bu örneklerden yola çıktıysanız kodunuzu kontrol edin.
- .NET kütüphanesinde `AskErrorCodes.ReferenceConflict` kaldırıldı, çünkü cihaz bu kodu artık göndermiyor. Kullanıyorsanız yerine `DuplicateReference` yazın.
- .NET kütüphanesine `DeviceStatus.PaymentSerialNo` (ödeme seri numarası) eklendi.

### Belgeler ve simülatör

- Belgeleri cihazdaki ASK 1.0.9 ile tek tek karşılaştırdık, eksikleri tamamladık: cihazı ağda bulma, REST hata kodları, bağlantı süresi ve hatalı lisans sınırları, Android (AIDL) oturum kuralları.
- Simülatör gerçek cihaza daha yakın davranıyor. Örneğin yeni bir bağlantı, lisansı doğrulanmadan eskisini düşürmüyor; art arda 5 kez yanlış lisans gönderen bağlantı kapanıyor.
- Simülatördeki banka, terminal ve kart bilgileri uydurma değerlerle değişti. Testlerinizde banka kodu kullanıyorsanız yeni kodlar `0002` ve `0003`.
- Kaynak kod artık MIT lisansıyla sunuluyor. Güvenlik bildirimi için `SECURITY.md` dosyasını ekledik.

## 1.0.3 — 2026-12-16

- Ödeme işlemleri TechPOS'un 18 işlem türü oldu (TSM lisans ekranındaki "Ödeme" bölümüyle aynı, aynı sırayla). Katalog 28 işlem. Yeni sabitler: `AskOperations.PreAuthVoid` (ön provizyon iptali: açık batch'teki ön provizyonun iptali), `RefundWithRrn` (RRN ile iade), `PointsInquiry`, `VariableInstallmentInquiry`, `OnlineImprinter`, `NonInstallableSale`, `FarmerCardSale`, `FarmerCardCampaignSale`, `FarmerCardInquiry`. `AskOperations.All` TechPOS sırasına göre yeniden dizildi.
- İptal ve iade ayrı izin (ASK 1.0.7): `OriginalReference` ya da `ReferenceNumber` taşıyan iade `REFUND_WITH_RRN`, asıl işlemi bu uygulamadan açılmış ön provizyon olan iptal `PRE_AUTH_VOID` ister; mesajlar değişmedi (`REFUND`, `VOID`). TSM, `REFUND` içeren lisanslara `REFUND_WITH_RRN`'i, `VOID` içerenlere `PRE_AUTH_VOID`'i ekler; bugün yapılabilen hiçbir işlem kapanmaz.
- TechPOS'un henüz istemeye açmadığı yedi işlem (`AskOperations.Unsupported`): lisansta bulunabilir, cihaz `HELLO_OK.Operations`'ta listelemez (`Supports` false) ve istenirse lisansa bakılmadan `NOT_SUPPORTED` yanıtlar. Yeni kod: `AskErrorCodes.NotSupported`.
- Örnek uygulama: iptal sekmesi iptal ya da ön provizyon iptali izniyle, iade sekmesi iade ya da RRN ile iade izniyle açılır; iadede asıl işlem ya da TechPOS numarası girilince başlat düğmesi RRN ile iade iznini arar.
- Simülatör yeni izinleri ASK gibi denetler; desteklenmeyen işlemlere `NOT_SUPPORTED` döner.
- Sürümler GitHub'da yayımlanır: paketler ve sürüm notları https://github.com/Payera-Finansal-Teknoloji-Cozumleri-A-S/ask-sample-app/releases adresindedir. Paketi e-postadaki ek yerine buradan alın.
- Her sürümde iki paket var: yazılım evleri için tam paket (`AskSampleApp-<sürüm>-win-x64.zip`) ve uygulamayı yalnızca kullanacaklar (saha testi, deneme) için yalnızca uygulama (`AskSampleApp-<sürüm>-win-x64-uygulama.zip`: `AskSampleApp.exe` ve USB kablo için adb; kaynak kod, simülatör ve entegrasyon dosyaları yok). İki paketteki uygulama aynı dosyadır. Doğrudan indirme bağlantıları README'nin başındadır.
- Örnek uygulama güncellemeyi kendisi sorar: açılışta (açık kaldıkça 6 saatte bir) yayımlanmış son sürüme bakar; çalışan sürümden yenisi varsa aradaki sürümlerin notlarını gösterir ve güncellemeyi sorar. Onaylanınca paket indirilir, boyutu ve SHA-256 özeti doğrulanır, çalışan kopyanın yanına kendi klasörüne (`AskSampleApp-<sürüm>-<platform>`) kurulur ve yeni sürüm açılır. Eski klasöre dokunulmaz (içindeki `Kaynak` ve `Entegrasyon` üzerine yazılmaz); bağlantı ayarları ve kayıtlı lisans anahtarı yeni sürüme taşınır. Soru her açılışta yinelenir; "Daha sonra" denirse üst çubukta "Sürüm … yayımlandı" düğmesi kalır. İnternet yoksa denetim sessizce atlanır. Uygulama GitHub'a yalnızca sürüm listesini sorar; cihaz, lisans ya da bilgisayar bilgisi göndermez.
- `ProductInfo.RepositoryUrl`: sürümlerin yayımlandığı depo adresi (`Directory.Build.props` içinde `RepositoryUrl`).

## 1.0.2 — 2026-12-13

- Satış türleri lisansta ayrı izin: `AskOperations.Installment` (taksitli satış), `VariableInstallment` (vade farklı taksit) ve `PointsSale` (puan kullanımı) eklendi. `SALE` artık yalnız tek çekim satışı açar. Mesaj değişmedi (`SALE` + `SaleType`); izni olmayan satış türü `OPERATION_NOT_ALLOWED` alır ve `Message` türün adını söyler (ör. `INSTALLMENT`). TSM, `SALE` içeren mevcut lisanslara üç türü ekler; yeni lisansta ayrıca seçilmeleri gerekir. Ayrı izni ASK 1.0.7 ve üstü uygular; eski ASK taksit, vade farkı ve puanı `SALE` izniyle yürütür.
- Örnek uygulama: satış sekmesi lisans satış türlerinden birini açıyorsa seçilebilir; seçilen türün (ve taksit sayısının) izni yoksa başlat düğmesi kapanır. Türlerin adı TSM ile aynı: "Vade farklı taksitli satış", "Puan kullanımı".
- İşlem sonucu sorgusu (`RESULT`) ve cihaz durumu (`STATUS`) lisans işlemi değil protokol mesajıdır (`HELLO`, `PING` gibi): lisansı doğrulanmış her uygulamaya yanıtlanır. `AskOperations.Result` ve `AskOperations.Status` kaldırıldı; katalog 19 işlem. Örnek uygulamada sonuç sorgusu her lisansta açıktır. ASK 1.0.7 ve üstü bu kuralı uygular; ASK 1.0.6 ikisini lisansta arar.
- Simülatör satış türlerini ASK gibi ayrı izinle denetler; sonuç ve durum sorgusunu lisanstan bağımsız yanıtlar.
- Silme komutları harici protokolden çıktı: harici uygulamadan gelirse ASK bilinmeyen mesaj türü (`UNKNOWN_TYPE`) yanıtı verir. `AskOperations`'tan beş sabit ve `TerminalCommand`'dan `DeleteKeys`, `DeleteParameters`, `DeleteReversals`, `DeleteBatch`, `DeleteAdvice` değerleri kaldırıldı; katalog 19 işlem. Örnek uygulamada kurulum ve bakım listesinde yalnız anahtar değişimi, parametre indirme ve terminal kurulumu kaldı; silme düğmeleri ve onay kutusu kalktı. `KEY_EXCHANGE`, `PARAM_DOWNLOAD` ve `INSTALL_TERMINAL` değişmedi. Simülatör silme mesajlarını `UNKNOWN_TYPE` ile yanıtlar.

## 1.0.1 — 2026-12-03

- adb pakete girdi: örnek uygulamanın Windows paketinde ve `Payera.Ask.Client` NuGet paketinde gelir; NuGet paketi adb'yi kullanan uygulamanın derleme ve yayın çıktısına `platform-tools` klasörüyle kopyalar. Kasa bilgisayarında Android SDK ya da adb kurulu olmadan USB kablo ile bağlanılır.
- USB cihaz listesi adb sunucusu yeni açıldığında boş gelmiyor (ilk taramada bir kez yeniden sorulur).
- Cihaz bulunamadığında ve onay beklerken Payera Launcher'lı cihaza göre yol gösterilir: USB hata ayıklama servis menüsünden açılır, bilgisayar onayı yalnızca servis modunda verilir.
- Wi-Fi için cihazda ASK 1.0.4 ya da üstü ve TSM'de `SocketLanEnabled` gerekir.
- Örnek uygulama: "Lisans anahtarını kaydet" seçeneği. Anahtar bu bilgisayarda kullanıcı hesabına bağlı şifrelenir (Windows DPAPI; macOS ve Linux'ta yalnızca kullanıcının okuyabildiği dosya), seçim kaldırılınca silinir. Alan artık her açılışta `dev-license` ile dolmuyor.
- Örnek uygulama: lisans anahtarındaki göz düğmesi odak başka alana geçince ters çalışmıyor; düğme imleci kutudan almıyor.
- Ödeme sürerken cihazın `INTERNAL_ERROR` (soket, Bluetooth) ya da REST'in 504 `TIMEOUT` yanıtı artık "çekim yok" sayılmaz: `PaymentInterruptedException` fırlatılır, sonuç `RecoverPaymentAsync` ile alınır (çift çekim riski kapandı). Yeni kodlar: `AskErrorCodes.InternalError`, `Timeout`, `Forbidden`, `Busy`, `RequestTimeout`, `IsOutcomeUncertain`.
- REST'in HTTP 404'ü ("bilinmeyen adres") `HTTP_404` olarak gelir; ASK'nın `NOT_FOUND`'u (bu referansla işlem yok) ile karışmaz.
- Hata ve uyarı metinleri ASK 1.0.4 ve Payera Launcher'ın gerçek davranışına göre düzeltildi: bağlantı yoluna göre (Wi-Fi, USB, Bluetooth) ayrı açıklamalar; kanal kodları (Wi-Fi / USB 2, Bluetooth 8, REST 6); kopmada olası nedenler (başka kasa yerini aldı, TSM parametresi değişti, ASK güncellendi, kablo çekildi); lisans geçersizken "Parametre güncelle" önerisi; launcher'ın bütün hizmet dışı nedenleri (`UPDATING`, `KEY_REJECTED`, `ASK_DOWN`...); gün sonunda sonucu belirsiz durumlar ile hiç başlamayan gün sonunun ayrımı.
- Cihazı IP yazmadan bulma: `AskDiscovery.DiscoverAsync()` aynı ağdaki ASK'lı cihazları (ASK 1.0.4+, `SocketLanEnabled`) modeli, seri numarası, IP'si, portu ve ASK sürümüyle listeler; örnek uygulamada Wi-Fi / Ethernet altında "Ağda bul". Yayın paketini iletmeyen Wi-Fi'larda alt ağdaki adreslere tek tek sorar. Simülatör de yanıt verir (`--no-discovery`). Aynı seri numarası birden çok adresten yanıt verirse hepsi listelenir ve adres kendiliğinden dolmaz.
- Örnek uygulama: ölçekli ekranda (ör. %125'te 1920×1080) pencere ekrana sığmadığında açılışta büyütülür; başlık çubuğu ve küçült / büyüt / kapat düğmeleri ekranın üstünden taşmıyor.
- Android örneği (`samples/android/SaleLayerClient.kt`): ASK güncellenince ya da çökünce yeniden bağlanır, ASK açılırken HELLO'yu yeniden dener, oturum kapanınca yeniden HELLO gönderir, kopmada bekleyen işleri `DISCONNECTED` ile bitirir (ödemenin sonucu `result()` ile sorulur). ASK'nın AIDL arayüzüne karşı derlenerek denetlendi.

## 1.0.0 — 2026-11-23

İlk sürüm. Cihazda ASK 0.2.3 veya üstü (protokol sürümü 2) gerekir.

Kütüphane (`Payera.Ask.Client`; NuGet paketi `Entegrasyon/Payera.Ask.Client.1.0.0.nupkg`)

- .NET 8+ ve .NET Framework 4.6.2+ (WinForms, WPF, Windows servisi; .NET Framework projesinde C# 9 ya da üstü).
- Bağlantı hataları nedenleriyle: ulaşılamayan IP, kapalı ya da yanlış port, kimlik doğrulamaya yanıt vermeyen port, adb hataları; bağlıyken kopmada neden `AskClient.DisconnectReason`'da (ör. aynı cihaza başka kasa bağlandı).
- Bağlantı: Wi-Fi / Ethernet (`TcpTransport`) ve USB kablo (`AdbUsbTransport`; adb kendiliğinden bulunur, birden çok cihazdan seçim, bilgisayardaki port otomatik seçilir ve açık yönlendirme yeniden kullanılır). Bluetooth (`BluetoothTransport`) ve yerel REST (`RestTransport`) önizlemedir; örnek uygulamada şimdilik kapalıdır.
- Ödeme: satış (peşin, taksitli, değişken taksitli, puanlı), ön provizyon açma, kapama ve batch dışı iptali, iptal, iade; banka seçimi, adisyon, kart bekleme süresi, açıklama ve metadata.
- Ödeme sürerken aşamalar (`progress`) ve cihazın ara bildirimleri açıklama metniyle (`AskClient.PaymentUpdated`: seçilen banka, terminal, yeni aşamalar).
- İstek sınırları gönderilmeden denetlenir: açıklama 120 karakter, Metadata 2048 bayt ve 31 düzey.
- Sonuç: işlemin özeti ve TechPOS'un yanıtının tamamı (`PaymentResult.Pos`: RRN, işlem ve batch no, maskeli kart no, banka, işyeri ve terminal no, fiş verisi).
- Güvenli ödeme: referansla yineleme koruması, kopan ödemenin sonucunu kurtarma (`RecoverPaymentAsync`), beklemeli sonuç sorgusu.
- Terminal: gün sonu, son fiş, TechPOS'ta işlem sorgusu, banka listesi; lisans açıkça listelediğinde kesinti kurtarma, POS menüsü, terminal bilgisi, kurulum ve bakım komutları.
- Cihaz durumu, lisans süresi, ASK sürümü; lisansa göre işlem izni (`AskOperations`, `DeviceInfo.Supports`).

Örnek uygulama (Windows ve macOS)

- Cihaza bağlanma, ödeme işlemleri, terminal ekranı ve TechPOS fişi, terminal işlemleri ve bakım (silmede onay), son işlemler.
- Bağlantı ayarları ve istemci kodu hatırlanır; lisans anahtarı diske yazılmaz, göz düğmesiyle görülebilir.
- Mesaj trafiği: cihazla aradaki ham JSON, oluş sırasıyla; arama, kopyalama, `.txt` / `.jsonl` kaydetme.

Araçlar ve örnekler

- ASK simülatörü: cihazsız geliştirme; sonuç tutarın kuruşuna göre, cihaz ve TSM durumları seçeneklerle.
- QuickStart (C#, .NET 8 ve .NET Framework 4.8), Node.js ve Java (soket ve REST), Android (Kotlin + AIDL).
- `docs/PROTOKOL.md`: .NET dışı diller için protokol belgesi.
