# Sorun giderme

> Payera ASK Örnek Uygulama · Sürüm 1.0.4 · [Ana sayfa](../README.md)

Belirtiyi bulun, yanındaki çözümü deneyin. Tırnak içindekiler uygulamanın gösterdiği iletilerdir; `LICENSE_INVALID` gibi büyük harfli adlar cihazın döndürdüğü hata kodlarıdır.

## Wi-Fi ve ağ bağlantısı

| Belirti | Neden / çözüm |
|---|---|
| "Ağda bul" cihazı bulmuyor | Cihazda ASK 1.0.4 ya da üstü, TSM'de `SocketLanEnabled = true` olmalı ve bilgisayar cihazla aynı alt ağda olmalı (misafir Wi-Fi'ı ve farklı VLAN'lar ayrı ağdır). Ağ yöneticisi UDP 9001'i engellemiş olabilir. IP'yi servis menüsünden okuyup elle girin. |
| Wi-Fi'de "adresine ulaşılamadı" | IP yanlış ya da bilgisayar ve cihaz farklı ağda (cihazın IP'si: Ayarlar → Wi-Fi). |
| Wi-Fi'de "cihaz yanıt verdi ama … portu bağlantı kabul etmiyor" | Ağ doğru, cihaza ulaşılıyor. Port yanlış (TSM `SocketPort`, varsayılan 9000) ya da ASK yerel ağa kapalı. ASK varsayılan olarak yalnızca cihazın kendisini dinler: cihazın TSM parametresinde `SocketLanEnabled = true` olmalı (port `SocketPort` ile aynı). O zamana kadar USB kablo kullanın. |
| "sn içinde ulaşılamadı" | Cihaz kapalı ya da uykuda, IP yanlış, bilgisayar ve cihaz farklı ağda; USB'de kablo çıkmış. |
| "bağlantıyı açtı ama hemen kapattı" | TCP açıldı ama cihaz hemen kapattı: ASK çalışmıyor, `EnabledChannels` 2'yi içermiyor, port `SocketPort` ile aynı değil ya da (USB'de) yönlendirme boşa düşüyor. |
| "kimlik doğrulamaya yanıt vermedi" | Port açık ama karşıdaki ASK değil (yanlış port) ya da ASK takılmış. |
| "Cihaz bağlantıyı kapattı … tek istemciye hizmet verir" | Bağlıyken koptu. ASK aynı anda tek istemciye hizmet verir: aynı cihaza başka bir kasa ya da uygulama bağlandıysa eski bağlantı kapanır. ASK yeniden başlamış ya da cihaz uykuya geçmiş de olabilir. `AskClient.DisconnectReason` nedeni verir. |
| `PROTOCOL_UNSUPPORTED` | Cihazdaki ASK protokol 2'yi tanımıyor. Cihazdaki ASK'yı 0.2.3 ya da üstüne güncelleyin. |

## USB kablo

| Belirti | Neden / çözüm |
|---|---|
| `USB ile bağlı cihaz bulunamadı` | Kablo, USB hata ayıklama ya da cihaz ekranındaki izin onayı. |
| `Birden fazla cihaz takılı` | USB'de hedef cihazı seçin (`AdbUsbTransport(deviceSerial: ...)`). |
| "adb … sn içinde yanıt vermedi", "offline" | adb takıldı ya da cihaz USB'de yanıt vermiyor: kabloyu çıkarıp takın; düzelmezse `adb kill-server`. |

## Lisans ve izinler

| Belirti | Neden / çözüm |
|---|---|
| `LICENSE_INVALID` | İstemci kimliği ya da lisans anahtarı yanlış ya da lisans TSM'de kaldırıldı. `dev` / `dev-license` yalnızca TSM'den henüz lisans almamış geliştirme yapısında geçer; cihaz TSM'den lisans aldıysa orada tanımlı değerleri kullanın. Bağlıyken de gelebilir. |
| `LICENSE_EXPIRED`, `CHANNEL_DISABLED` | Lisansın süresi (tolerans dahil) doldu ya da lisans bu kanalı kapsamıyor. Bağlıyken de, herhangi bir istekte gelebilir; lisans TSM'de düzelince aynı bağlantı çalışır. |
| `CHANNEL_DISABLED` | Lisansınız bu kanalı (soket, Bluetooth, REST, AIDL) kapsamıyor ya da AIDL'de imza listesi boş. TSM'de lisansın `Channels` listesine ekletin. |
| `OPERATION_NOT_ALLOWED` | Lisans bu işleme izin vermiyor (`Message` işlemin adını söyler) ya da (gün sonunda) TSM'de uzaktan gün sonu kapalı. İzinli işlemler `ConnectAsync`'in döndürdüğü `DeviceInfo.Operations` listesindedir; adlar `AskOperations` sabitleridir (ör. `device.Supports(AskOperations.EndOfDay)`). Katalog 28 işlemdir (18'i TechPOS'un ödeme işlem türleri); satış türleri ayrı izindir (`Sale` tek çekim, `Installment`, `VariableInstallment`, `PointsSale`); asıl işlemle ya da TechPOS numarasıyla iade `RefundWithRrn`, bu uygulamadan açılmış ön provizyonun iptali `PreAuthVoid` ister; terminal bakım komutları (`AskOperations.Risky`) lisansta açıkça listelenmelidir. `AskOperations.Unsupported` işlemleri TechPOS henüz istemeye açmadı: lisansta olsa da `Supports` false döner. |

## Ödeme ve cihaz durumu

| Belirti | Neden / çözüm |
|---|---|
| `IN_PROGRESS` ödeme başlatırken | Aynı referanslı önceki deneme cihazda sürüyor. Çekim olabilir: `RecoverPaymentAsync` ile sonucu bekleyin, yeni ödeme açmayın. |
| `DUPLICATE_REFERENCE` | Aynı referansla farklı tutar, taksit ya da türde bir işlem yapılmış. Önce o referansın sonucunu getirin; ayrı bir işlemse yeni referans üretin. |
| `DEVICE_UNAVAILABLE` ya da durum "ödeme alamıyor" | `GetStatusAsync` ile `Mode` ve `OutOfServiceReason`'a bakın: `POS_DOWN` ise TechPOS'un açık ve terminalin kurulu olduğunu, `NTP` ise **cihaz saatinin doğru** olduğunu kontrol edin. Saati yanlış cihaz TSM ile eşitlenemez. |

## Diğer

| Belirti | Neden / çözüm |
|---|---|
| "Windows kişisel bilgisayarınızı korudu" uyarısı | Uygulama imzasız olduğu için ilk açılışta çıkabilir: **Ek bilgi → Yine de çalıştır**. |
| Simülatöre bağlanınca başka bir cihaz yanıt veriyor | Bilgisayarda elle açılmış (ya da eski sürümden kalma) bir `adb forward tcp:9000` var: 127.0.0.1:9000'i adb tutuyor. `adb forward --list` ile görün, `adb forward --remove tcp:9000` ile kaldırın ya da simülatörü `-- --port 9100` ile başlatın. |
| `CS8370` (.NET Framework projesinde) | Projenin C# sürümü 7.3. `.csproj`'a `<LangVersion>9.0</LangVersion>` (ya da `latest`) ekleyin. |
| Bluetooth portu açılmıyor | Cihaz eşleşmiş ve yakında mı, **Giden** COM portu mu seçili, portu başka program tutuyor mu, cihazda `EnabledChannels` 8 var mı. |
| REST'e bağlanılamıyor | Cihazda `EnabledChannels` 6, başka bilgisayardan erişim için `RestLanEnabled` açık mı; port 9200 mü. |

## Sorun bildirirken

Bir sorunu Payera'ya iletirken uygulamanın sürümünü ve **Mesaj trafiği** sekmesinden **Kaydet** ile aldığınız dosyayı (`.txt` ya da `.jsonl`) ekleyin; ilgili mesajları aramayla süzüp **Kopyala** ile de yapıştırabilirsiniz. Lisans anahtarı günlükte zaten maskelidir.
