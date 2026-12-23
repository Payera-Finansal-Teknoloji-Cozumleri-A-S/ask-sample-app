# ASK Soket Protokolü — v2

> Belge: Sürüm 1.0.4 · PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş.  
>
> "v2", cihazla konuşulan **protokolün** sürümüdür (`HELLO` içindeki `ProtocolVersion`); belge ve örnek uygulama sürümünden bağımsızdır. Bu belge **ASK 1.0.9**'un davranışını anlatır. Protokol 2'yi ASK 0.2.3 ve üstü konuşur; sonradan gelen alan ve kurallarda sürüm ayrıca yazılıdır.

Bu belge, Harici Satış Uygulaması (HSU) ile cihazdaki **Ara Satış Katmanı (ASK)** arasındaki soket protokolünü dilden bağımsız anlatır. .NET kullanıyorsanız protokolü elle yazmanız gerekmez: `Payera.Ask.Client` kütüphanesi bunu yapar (bkz. [Entegrasyon kılavuzu](ENTEGRASYON.md)). Java, Delphi, Python, Go, Node.js... ile entegre oluyorsanız bu belge yeterlidir.

## 1. Bağlantı

| Konu | Değer |
|---|---|
| Taşıma | TCP. HSU istemci, ASK sunucudur. |
| Port | `9000` (TSM parametresi `SocketPort` ile değişebilir) |
| Erişim | Varsayılan olarak yalnızca cihazın kendisinden. Yerel ağdan erişim için TSM'de `SocketLanEnabled = true` ve ASK 1.0.4 ya da üstü olmalı. |
| USB kablo | `adb forward tcp:9000 tcp:9000`, ardından `127.0.0.1:9000`'e bağlanın. |
| İstemci sayısı | Aynı anda **bir**. Yeni bağlantı, geçerli `HELLO` gönderdiği anda eskisini kapatır (ASK 1.0.3 ve üstü; öncesinde bağlandığı anda). |
| `HELLO` süresi | Bağlanır bağlanmaz `HELLO` gönderin: **10 saniye** içinde geçerli `HELLO` gelmezse ASK bağlantıyı kapatır. `PING` bu süreyi uzatmaz. |
| Hatalı lisans denemesi | Bir bağlantıda **5** retten sonra bağlantı kapatılır. Son bir dakikada ret varsa sonraki `HELLO` 0,5 ile 4 saniye arasında bekletilir. `LICENSE_INVALID` alınca döngüyle yeniden denemeyin. |
| Boşta kalma | İstemciden **15 dakika** veri gelmezse ASK bağlantıyı kapatır. Bu süre en uzun işlemden (ödeme en çok 12 dk, gün sonu en çok 10 dk) uzundur: sonuç beklerken `PING` göndermek gerekmez. `PING` zararsızdır; kopan hattı erken fark etmek için 30 sn'de bir gönderebilirsiniz. ASK'nın gönderdiği ara olaylar bu süreyi sıfırlamaz. |
| Bağlantı ömrü | Kalıcı. Her işlem için yeniden bağlanmayın. |

### Cihazı ağda bulma (ASK 1.0.4)

Cihazın IP'sini bilmiyorsanız aynı ağa **UDP 9001**'den sorun (port TSM ile değişmez). `SocketLanEnabled` açık cihaz, soruyu gönderen adrese tek paketle yanıt verir:

```json
{"Type":"DISCOVER"}
```
```json
{"Type":"ASK_HERE","ProtocolVersion":2,"Serial":"123456789","Model":"DAKT-50","AskVersion":"1.0.9","SocketPort":9000}
```

- Soru en çok 512 bayttır; çerçeve (uzunluk ön eki) yoktur. Genel yayın adresine ve alt ağın yayın adresine gönderin; bazı Wi-Fi ağları yayını iletmez, orada adreslere tek tek sorun.
- Aynı göndericiye 250 ms'de bir yanıt verilir. Paket kaybolabilir: soruyu birkaç kez, en az yarım saniye arayla yineleyin.
- Cihazın IP'si yanıtın geldiği adrestir, bağlanılacak port `SocketPort`'tur. `Serial` ve `Model` bilinmiyorsa yanıtta bulunmaz.
- Yanıt kimlik kanıtı değildir ve bağlanma izni vermez; bağlantı yine `HELLO` ile kurulur.

## 2. Çerçeve (tel biçimi)

TCP bir bayt akışıdır; mesaj sınırını uzunluk ön eki belirler:

```
+----------------------------+---------------------------+
| uzunluk: 4 bayt, big-endian | gövde: UTF-8 JSON         |
+----------------------------+---------------------------+
```

- Uzunluk yalnızca gövdenin bayt sayısıdır (başlık dahil değil).
- En büyük gövde: **65 536 bayt (64 KiB)**. Büyüğünü gönderen bağlantı kapatılır.
- Türkçe karakterler UTF-8'de birden çok bayttır: uzunluğu **karakter değil bayt** olarak hesaplayın.

Örnek: `{"Type":"PING"}` 15 bayttır:

```
00 00 00 0F 7B 22 54 79 70 65 22 3A 22 50 49 4E 47 22 7D
└─ 15 ───┘ {  "  T  y  p  e  "  :  "  P  I  N  G  "  }
```

Okurken önce tam 4 bayt, sonra tam `uzunluk` kadar bayt okuyun. `read()` istenenden az dönebilir; döngüyle tamamlayın.

## 3. Mesaj zarfı

Her gövde tek bir JSON nesnesidir. Alan adları **PascalCase**'dir.

| Alan | Açıklama |
|---|---|
| `Type` | Mesaj türü. Zorunlu. |
| `MessageId` | İsteğe sizin verdiğiniz kimlik (en fazla 64 karakter; fazlası kesilir). Yanıt ve ara olaylar **aynı** `MessageId` ile döner. |

- Bilinmeyen alanları yok sayın; ASK ileride alan ekleyebilir.
- Boş alanı hiç göndermeyebilirsiniz; ASK eksik alanı varsayılan değeriyle okur. ASK'nın yanıtlarında değeri olmayan alan JSON `null` olarak yazılır.
- 32 düzeyden derin iç içe nesne ya da dizi taşıyan mesaj ayrıştırılmadan `INVALID_MESSAGE` alır.
- Bir ödeme beklerken başka istek (`STATUS`, `PING`, `RESULT`, `CHECK_TRANSACTION`) gönderebilirsiniz. Yanıtları `MessageId` ile eşleyin, sıraya güvenmeyin.

## 4. Akış

```
HSU                                   ASK
 |--- TCP bağlan ----------------------->|
 |--- HELLO {ProtocolVersion: 2, ...} -->|
 |<-- HELLO_OK {DeviceSerial, ...} ------|
 |                                       |
 |--- SALE {Reference, Amount} --------->|
 |<-- EVENT {Status: PRESENT_CARD} ------|   müşteri kartı okutuyor
 |<-- EVENT {Status: ONLINE} ------------|   banka yanıtı bekleniyor
 |<-- RESULT {Status: APPROVED, ...} ----|
```

İlk mesaj `HELLO` olmalıdır. Kimlik doğrulanmadan yalnızca `PING` yanıtlanır; diğer her istek `NOT_AUTHENTICATED` alır.

**Lisans her istekte denetlenir.** Açık oturumdaki herhangi bir istek `LICENSE_INVALID`, `LICENSE_EXPIRED` ya da `CHANNEL_DISABLED` alabilir (lisans TSM'de kaldırıldı, süresi doldu, kanal kapsamdan çıktı). Oturum kapanmaz; lisans TSM'de düzelince aynı bağlantı çalışmayı sürdürür. Bu kodları yalnızca `HELLO` yanıtında beklemeyin.

## 5. Mesajlar

Mesaj türleri TechPOS'un ECR sözleşmesindeki (`IECRPos`) metotları karşılar. ASK isteği doğrular, AIDL ile TechPOS'a iletir, sonucu size döner.

| İstek | TechPOS metodu | Yanıt |
|---|---|---|
| `HELLO` | | `HELLO_OK` |
| `SALE` (`SaleType` ile) | `sale` | `EVENT`..., `RESULT` |
| `VOID` | `voidTxn` | `EVENT`..., `RESULT` |
| `REFUND` | `refund` | `EVENT`..., `RESULT` |
| `PRE_AUTH_CANCEL` | `offBatchPreAuthCancel` | `EVENT`..., `RESULT` |
| `RESULT` | (ASK kaydı) | `RESULT` |
| `CHECK_TRANSACTION` | `checkTransaction` | `RESULT` |
| `END_OF_DAY` | `endOfDay` | `END_OF_DAY_RESULT` |
| `PRINT_LAST_RECEIPT` | `printLastReceipt` | `COMMAND_RESULT` |
| `ACQUIRER_LIST` | `acquirerList` | `ACQUIRER_LIST` |
| `STATUS` | | `STATUS` |
| `POWER_CUT_RECOVERY` | `powerCutRecovery` | `COMMAND_RESULT` (`Pos` ile) |
| `OPEN_POS_MENU` | `openPosMenu` | `COMMAND_RESULT` |
| `PROPERTIES_INFO` | `propertiesInfo` | `PROPERTIES_INFO` |
| `KEY_EXCHANGE`, `PARAM_DOWNLOAD`, `INSTALL_TERMINAL` | aynı adla | `COMMAND_RESULT` |
| `PING` | | `PONG` |

TechPOS'a aynı anda tek komut gider: bir ödeme ya da ekran açan komut (gün sonu, son fiş, kurtarma, menü, bakım) sürerken ikincisi `DEVICE_BUSY` alır. `STATUS`, `RESULT`, `CHECK_TRANSACTION`, `ACQUIRER_LIST` ve `PROPERTIES_INFO` ödeme sürerken de yanıtlanır.

### Lisans ve izinler

`HELLO`, `PING`, `RESULT` ve `STATUS` protokol mesajıdır: lisansı doğrulanmış her istemciye yanıtlanır, lisansta yer almaz (ASK 1.0.7 ve üstü). Diğer her mesajın işlemi lisansınızın `Operations` listesinde olmalıdır. Listede yoksa:

```json
{"Type":"ERROR","MessageId":"k-1","Code":"OPERATION_NOT_ALLOWED","Message":"Bu lisansla izin verilmeyen işlem: KEY_EXCHANGE"}
```

Ödeme ailesinde denetlenen ad işlem adıdır (`SALE` + `SaleType: OPEN_PRE_AUTH` için `PRE_AUTH`). Satış türleri ayrı izindir: `SALE` yalnız tek çekim satışı açar; taksitli satış `INSTALLMENT`, vade farklı taksit `VAR_INSTALLMENT`, puan kullanımı `POINTS_SALE` iznini ister (aşağıda "SALE — satış ve ön provizyon"). İptal ve iade asıl işleme göre ayrı izindir (ASK 1.0.7): `OriginalReference` ya da `ReferenceNumber` taşıyan `REFUND` (RRN ile iade) `REFUND_WITH_RRN`, taşımayan `REFUND` (eşleniksiz iade) `REFUND` ister; asıl işlemi bu uygulamadan yapılmış ön provizyon olan `VOID` (açık batch'teki ön provizyonun iptali) `PRE_AUTH_VOID`, öteki `VOID` `VOID` ister. Asıl işlemi yalnızca TechPOS numarasıyla verdiğiniz iptal `VOID` ister. Batch dışı ön provizyon iptali `PRE_AUTH_CANCEL`'dır. İzinli işlemler `HELLO_OK.Operations`'tadır; düğmeleri buna göre açın.

Ödeme işlemleri TechPOS'un 18 işlem türüdür. Yedisini TechPOS henüz istemeye açmadı: `POINTS_INQUIRY`, `VAR_INSTALLMENT_INQUIRY`, `ONLINE_IMPRINTER`, `NON_INSTALLABLE_SALE`, `FARMER_CARD_SALE`, `FARMER_CARD_CAMPAIGN_SALE`, `FARMER_CARD_INQUIRY`. Lisansınızda bulunsalar da `HELLO_OK.Operations`'ta yer almazlar; bu adlarla mesaj gönderilirse lisansa bakılmadan `ERROR NOT_SUPPORTED` döner (işlem başlamaz, çekim yok). TechPOS açtığında mesajları bu belgeye eklenir.

Kesinti kurtarma, POS menüsü, terminal bilgisi, kurulum ve bakım mesajları yalnızca lisans açıkça listelediğinde çalışır ve her çalışması TSM'de kayıt bırakır. Ödemeyle aynı cihaz kurallarına bağlıdırlar.

```json
{"Type":"KEY_EXCHANGE","MessageId":"16"}
```
```json
{"Type":"COMMAND_RESULT","MessageId":"16","Command":"KEY_EXCHANGE","ResultCode":"APPROVED","ResultCodeValue":0,"Message":"İşlem tamamlandı"}
```

`ResultCode` TechPOS'un `EcrResultCode` adıdır: `APPROVED` (0), `DECLINED` (1), `CANCELLED` (2), `TIMEOUT` (3), `BUSY` (4), `NOT_PROVISIONED` (5), `BAD_REQUEST` (6), `NOT_SUPPORTED` (7), `ERROR` (8).
`POWER_CUT_RECOVERY`'nin `COMMAND_RESULT`'ı TechPOS'un işlem yanıtını `Pos` alanında taşır.

```json
{"Type":"PROPERTIES_INFO","MessageId":"14","PaymentSerialNo":"PMR000000001","MerchantNo":"000000001","TerminalNo":"TP000001",
 "BatchNo":"000042","AppVersion":"01.02.00","ContractVersion":10,"PaymentSerialNoAvailable":true,"KeysLoaded":true,
 "ParamsLoaded":true,"SetupComplete":true,"LastEndOfDayDate":"20261119183000","LastParamDownloadDate":null,"Mode":"ECR"}
```

### HELLO → HELLO_OK

```json
{"Type":"HELLO","MessageId":"h","ProtocolVersion":2,"ClientId":"acme-pos","LicenseKey":"..."}
```
```json
{"Type":"HELLO_OK","MessageId":"h","DeviceSerial":"123456789","ProtocolVersion":2,
 "Operations":["SALE","VOID","PRE_AUTH","PRE_AUTH_CLOSE","PRE_AUTH_VOID","PRE_AUTH_CANCEL","REFUND","REFUND_WITH_RRN",
               "INSTALLMENT","POINTS_SALE","VAR_INSTALLMENT","END_OF_DAY","PRINT_LAST_RECEIPT","CHECK_TRANSACTION",
               "ACQUIRER_LIST"]}
```

- `ProtocolVersion` 1 ya da 2 olabilir; yeni istemci **2** göndermelidir. Alan yoksa ya da başka bir değerse `PROTOCOL_UNSUPPORTED`.
- `HELLO_OK.ProtocolVersion` her durumda **2**'dir ve yanıtların biçimi istenen sürüme göre değişmez: 1 gönderen istemci de bu belgedeki biçimi alır. `HELLO_OK.ProtocolVersion == 1` denetimi yapmayın.
- `Operations`: ASK'nın 28 işlemlik kataloğundan (18'i ödeme) lisansınızın izin verdikleri ve cihazın sunabildikleri, katalog sırasıyla (.NET: `AskOperations`); yukarıdaki örnek 15 işlemlik bir lisanstır. TechPOS'un henüz istemeye açmadığı yedi işlem lisansta olsa da listelenmez. `INSTALLMENT`, `VAR_INSTALLMENT`, `POINTS_SALE`, `PRE_AUTH` ve `PRE_AUTH_CLOSE` mesaj türü değil işlem adıdır: mesaj olarak `SALE` + `SaleType` gönderilir; `PRE_AUTH_VOID` ve `REFUND_WITH_RRN` de öyledir: mesajları `VOID` ve `REFUND`'dur. `RESULT` ve `STATUS` listede görünmez; lisanstan bağımsız her zaman açıktır. (ASK 1.0.6 ve öncesi ikisini lisansta arar.)
- Ret: `ERROR` + `LICENSE_INVALID` (bilinmeyen kimlik ya da yanlış anahtar, lisansın başlangıç tarihi gelmedi, TSM'deki tarih çözülemedi), `LICENSE_EXPIRED` (bitiş günü ve tolerans günleri geçti), `CHANNEL_DISABLED` (lisans bu kanalı kapsamıyor) ya da `PROTOCOL_UNSUPPORTED`.

### Ödeme ailesinin ortak alanları

`SALE`, `VOID`, `REFUND` ve `PRE_AUTH_CANCEL` bu alanları kabul eder:

| Alan | Tür | Zorunlu | Açıklama |
|---|---|---|---|
| `Reference` | metin | evet | Sizin tekil işlem numaranız, 1–100 karakter. **Çift çekimi önleme anahtarıdır** (bkz. §8). |
| `Amount` | tamsayı | iptal dışında | **Kuruş.** 125,50 TL → `12550`. İptal dışında sıfırdan büyük; hiçbir işlemde negatif olamaz. |
| `CurrencyCode` | metin | hayır | ISO 4217 sayısal, 3 ya da 4 rakam. Varsayılan `"949"` (TL). |
| `OriginalReference` | metin | işleme göre | Asıl işlemin sizin Reference'ınız (iptal, iade, ön provizyon kapama ve iptali). |
| `ReferenceNumber` | metin | işleme göre | Asıl işlem ASK'tan geçmediyse TechPOS'taki numarası (en çok 20 karakter): iptalde işlem no (6) ya da RRN (12), diğerlerinde RRN (12) ya da banka referansı (16). |
| `AcquirerId` | metin | hayır | İşlemin yapılacağı banka (`ACQUIRER_LIST`'ten). Boşsa TSM'nin varsayılan yönlendirme kuralı, o da yoksa TechPOS seçer. |
| `ZNo`, `RNo`, `InvoiceNo` | metin | hayır | Adisyon: Z no, fiş no, fatura no. TechPOS'a gider, saklanır ve TechPOS'un geri döndürdüğü haliyle `RESULT.Pos` içinde döner. |
| `Timeout` | tamsayı | hayır | Kart bekleme süresi, saniye. Sıfır ya da eksi değer `INVALID_REQUEST` alır. Yalnızca kısaltır: 10 ile TSM'deki `CardWaitTimeoutSec` (varsayılan 60) arasına çekilir. ASK sonucu `Timeout + 120` sn bekler; süre dolarsa sonuç `UNKNOWN` (`ErrorCode: RESULT_UNKNOWN`). |
| `Description` | metin | hayır | En fazla **120 karakter**; aşan istek `INVALID_REQUEST` alır. Cihazdaki ve TSM'deki işlem kaydına yazılır. |
| `Metadata` | nesne | hayır | Sizin serbest verileriniz. Nesnenin JSON metni UTF-8 olarak en fazla **2048 bayt**; aşan istek `INVALID_REQUEST` alır. Mesajın tamamı en çok **32 düzey** iç içe olabilir (mesajın kendisi bir düzey, yani Metadata için 31); daha derin mesaj `MessageId`'siz `INVALID_MESSAGE` alır ve isteğinize eşlenemez, bu yüzden göndermeden önce denetleyin. Nesne olmayan değer (dizi, metin, sayı) yok sayılır. Yorumlanmaz; cihazdaki ve TSM'deki işlem kaydına yazılır. |

`Description` ve `Metadata` TSM'ye giden işlem kaydına da yazıldığı için içlerine kart verisi ya da kişisel veri koymayın.

Kontrol sırası: `SaleType`, lisans izni, diğer alanlar, aynı referans (`DUPLICATE_REFERENCE`, `IN_PROGRESS` ya da saklı sonuç), asıl işlem, cihazın hizmette olması, TechPOS bağlantısı, TechPOS kurulumu, tek şerit (`DEVICE_BUSY`). Ödeme komutuna dönen `ERROR` bu isteğin işlenmediği anlamına gelir. Üç kodda yine de çekim olabilir: `INTERNAL_ERROR`, `IN_PROGRESS`, `DUPLICATE_REFERENCE` (§6).

### SALE — satış ve ön provizyon

`SaleType`, TechPOS'un `SaleType` listesidir. Her tür lisansta kendi adını ister:

| SaleType | Anlamı | Ek alan | Lisanstaki ad |
|---|---|---|---|
| `SALE` | Peşin (tek çekim) satış (verilmezse de bu; `Installment` > 1 ise taksitli sayılır) | | `SALE` (`Installment` > 1 ise `INSTALLMENT`) |
| `INSTALLMENT` | Taksitli satış | `Installment` ≥ 2 | `INSTALLMENT` |
| `VAR_INSTALLMENT` | Vade farklı (değişken) taksitli satış | `Installment` ≥ 2 | `VAR_INSTALLMENT` |
| `POINTS_SALE` | Puan kullanımı | | `POINTS_SALE` |
| `OPEN_PRE_AUTH` | Ön provizyon açma: tutar bloke edilir | | `PRE_AUTH` |
| `CLOSE_PRE_AUTH` | Ön provizyon kapama: bloke tutar ya da azı çekilir | `OriginalReference` ya da `ReferenceNumber` | `PRE_AUTH_CLOSE` |

`Installment` 0 ile 99 arasıdır. Bilinmeyen `SaleType` `INVALID_REQUEST` alır.

```json
{"Type":"SALE","MessageId":"2","Reference":"FIS-000123","Amount":12550,"SaleType":"INSTALLMENT","Installment":3,"Timeout":45}
{"Type":"SALE","MessageId":"3","Reference":"OTEL-501","Amount":500000,"SaleType":"OPEN_PRE_AUTH","AcquirerId":"0002",
 "Description":"Oda 214","Metadata":{"Kasa":"Resepsiyon"}}
{"Type":"SALE","MessageId":"4","Reference":"OTEL-501-K","Amount":420000,"SaleType":"CLOSE_PRE_AUTH","OriginalReference":"OTEL-501"}
```

### VOID — iptal

Gün sonu alınmamış satış, iade, ön provizyon ya da kapamasının iptali. Tutar gönderilmez; TechPOS asıl işlemin tutarını iptal eder. İptalin `RESULT`'ında `Amount` istekteki tutardır, yani gönderilmediyse **0**'dır. İptal edilen tutarı asıl işlemin `RESULT`'ından okuyun.

```json
{"Type":"VOID","MessageId":"5","Reference":"IPT-000123","OriginalReference":"FIS-000123"}
{"Type":"VOID","MessageId":"6","Reference":"IPT-000124","ReferenceNumber":"000057"}
```

### REFUND — iade

Kısmi olabilir. `OriginalReference` ve `ReferenceNumber` ikisi de boşsa eşleniksiz iade yapılır.

```json
{"Type":"REFUND","MessageId":"7","Reference":"IAD-000123","Amount":5000,"OriginalReference":"FIS-000123"}
```

### PRE_AUTH_CANCEL — batch dışı ön provizyon iptali

Gün sonu alınmış, artık açık batch'te olmayan ön provizyonun iptali (BKM 300002). Açık batch'teki ön provizyon `VOID` ile iptal edilir.

```json
{"Type":"PRE_AUTH_CANCEL","MessageId":"8","Reference":"OTEL-499-I","Amount":300000,"ReferenceNumber":"620906167424"}
```

Asıl işlem eşlemesi: iptal satış, iade, ön provizyon ve kapamasını; iade satış ve ön provizyon kapamasını; ön provizyon kapama ve batch dışı iptal ön provizyonu kabul eder. Asıl işlem yoksa ya da türü uymuyorsa `ORIGINAL_NOT_FOUND`, onaylanmamışsa `ORIGINAL_NOT_APPROVED`.

### EVENT — ara aşama (yalnızca ASK gönderir)

TechPOS'un `IPosCallback.onStatus` bildirimleri. `Status` TechPOS'un `EcrStatus` adıdır; `Stage` eski istemciler içindir (`CARD_WAITING`, `PROCESSING` ya da `null`). Aynı aşama art arda gelirse bir kez bildirilir.

```json
{"Type":"EVENT","MessageId":"2","Stage":"CARD_WAITING","Status":"PRESENT_CARD","StatusCode":1,"Message":"Kartı okutun"}
```

| Status (kod) | Anlamı |
|---|---|
| `STARTED` (0) | İşlem başladı |
| `PRESENT_CARD` (1) | Kart bekleniyor (`Stage`: `CARD_WAITING`) |
| `PROCESSING` (2), `ONLINE` (3), `PRINTING` (4) | Hazırlanıyor, bankaya bağlanılıyor, fiş basılıyor (`Stage`: `PROCESSING`) |
| `SELECT_APPLICATION` (5), `SELECT_ACQUIRER` (6), `SELECT_POINTS` (7), `SELECT_DEPARTMENT` (8), `ONLINE_CONFIRMATION` (9), `CIFTCI_CREDIT` (10) | Cihazda açık ekran: sırasıyla kart uygulaması, banka, puan, bölüm seçimi, müşteri onayı, Çiftçi Kart |
| `CHIP_READ_FAILED` (11), `CONTACTLESS_LIMIT_EXCEEDED` (12), `USE_CHIP_INTERFACE` (13) | Kart başka okuyucuya yönlendiriliyor |
| `PIN_ENTRY` (14), `PIN_ENTERED` (15), `BYPASS_PIN` (25) | Şifre adımı |
| `CARD_REMOVED` (16) | Kart okunurken çekildi |
| `ACQUIRER_SELECTED` (17), `SELECT_TERMINAL` (18), `TERMINAL_SELECTED` (19) | Banka/terminal seçimi; `Message` seçileni söyler |
| `CARD_READING_IN_PROGRESS` (20), `CARD_READ_SUCCESS` (21) | Kart okunuyor, okundu |
| `QR_SCREEN_OPEN` (22), `QR_CREATED_SUCCESS` (23), `MANUAL_ENTRY_SCREEN` (24) | Karekod ve elle giriş ekranları |

Tanımadığınız `Status` değerinde `Message`'ı gösterin.

### RESULT — ödemenin sonucu

Ödeme komutlarının, `RESULT` sorgusunun ve `CHECK_TRANSACTION`'ın yanıtı. Alan listesi **sabittir**; her yanıtta bu 17 alan bulunur, değeri olmayan alan `null` gelir. Üst düzey alanlar işlemin özetidir; TechPOS'un işlemden sonra döndüğü yanıtın tamamı `Pos` bloğundadır:

```json
{"Type":"RESULT","MessageId":"2","Reference":"FIS-000123","TransactionId":"0192f0b2-...",
 "Operation":"SALE","SaleType":"INSTALLMENT","Status":"APPROVED","Amount":12550,"CurrencyCode":"949",
 "Installment":3,"AuthCode":"123456","CompletedAt":"2026-11-19T10:58:02+03:00",
 "ErrorCode":null,"ErrorMessage":null,"Printed":true,"SlipText":null,
 "Pos":{"Approved":true,"Status":"STATUS_SUCCESS","ResponseCode":"00","ErrorCode":null,"Message":"ONAYLANDI",
        "Amount":12550,"Installment":3,"AuthCode":"123456","Rrn":"620906167424","Stan":"000045",
        "ProcessNumber":"000123","BatchNo":"000042","BankReferenceNo":"0002620906167424","RefundBankReferenceNo":null,
        "TransDateTime":"20261119105802","MaskedPan":"000000******1234","CardType":"C","OnusType":"O",
        "IssuerId":"0002","AcquirerId":"0002","MerchantNo":"000000001","TerminalNo":"TP000001",
        "PaymentSerialNo":"PMR000000001","OperationCode":"C11","TransactionType":"sale","LoyaltyPointAmount":0,
        "ZNo":null,"RNo":null,"InvoiceNo":null,"TransactionUniqueId":"0192f0b2-...",
        "SlipType":"BOTH","CustomerSlip":"{\"lines\":[...]}","MerchantSlip":"{\"lines\":[...]}","Printed":true}}
```

| Alan | Anlamı |
|---|---|
| `Type`, `MessageId` | `"RESULT"` ve isteğin kimliği |
| `Reference` | Sizin referansınız |
| `TransactionId` | ASK'nın işlem kimliği (UUID sürüm 7). Destek taleplerinde bunu iletin. |
| `Operation` | `SALE`, `VOID`, `REFUND`, `PRE_AUTH`, `PRE_AUTH_CLOSE`, `PRE_AUTH_CANCEL` |
| `SaleType` | Satış ailesinde `SALE`, `INSTALLMENT`, `VAR_INSTALLMENT`, `POINTS_SALE`, `OPEN_PRE_AUTH`, `CLOSE_PRE_AUTH`; diğerlerinde `null` |
| `Status` | Aşağıdaki tablo |
| `Amount`, `CurrencyCode`, `Installment` | İstekteki değerler (para birimi ilk istekteki yazımıyla). İptalde tutar gönderilmediyse `Amount` 0 |
| `AuthCode` | Bankanın onay kodu |
| `CompletedAt` | Bitiş anı, ofsetli ISO 8601 |
| `ErrorCode` | Onaylanmayan işlemde ASK'nın kodu (`RESULT_UNKNOWN`, `POS_NOT_REACHED`, `NOT_SENT`), yoksa TechPOS'un hata kodu, yoksa bankanın yanıt kodu; onaylananda `null` |
| `ErrorMessage` | Onaylanmayan işlemde TechPOS'un iletisi, yoksa ASK kodunun açıklaması; en çok 200 karakter; onaylananda `null` |
| `Printed` | Fişi cihaz bastı mı |
| `SlipText` | Müşteri fişinin satırları (metin dizisi) ya da `null`. Bkz. aşağıda |
| `Pos` | TechPOS'un yanıtı (aşağıdaki tablo). Komut TechPOS'a ulaşmadıysa, sonuç belirsizse (`UNKNOWN`) ve `PENDING` yanıtında `null` |

**`Pos` alanları** (TechPOS `PosResponse`, kart numarası yalnızca maskeli):

| Alan | Anlamı |
|---|---|
| `Approved`, `Status` | Banka onayladı mı; TechPOS işlemi tamamladı mı (`STATUS_SUCCESS` / `STATUS_ERROR`, onaydan bağımsız) |
| `ResponseCode`, `ErrorCode`, `Message` | Bankanın yanıt kodu (`00` onay, `MC` kart sahibi vazgeçti, `TM` zaman aşımı), TechPOS'un alt hata kodu, iletisi |
| `Amount`, `Installment`, `LoyaltyPointAmount` | Onaylanan tutar (kuruş; iptalde iptal edilen tutar), taksit, kullanılan puan |
| `AuthCode`, `Rrn`, `Stan`, `ProcessNumber`, `BatchNo` | Onay kodu, RRN (12), STAN, batch içi işlem no (6), batch no |
| `BankReferenceNo`, `RefundBankReferenceNo` | Banka referansı (~16); iptal ve iadede asıl işlemin referansı |
| `TransDateTime` | İşlem zamanı, `yyyyMMddHHmmss` |
| `MaskedPan`, `CardType`, `OnusType`, `IssuerId` | Maskeli kart no, `C` kredi / `D` banka kartı, `O` on-us, kartı veren banka |
| `AcquirerId`, `MerchantNo`, `TerminalNo`, `PaymentSerialNo` | İşlemi yapan banka, işyeri no, terminal no, GİB seri no |
| `OperationCode`, `TransactionType` | BKM işlem kodu (`C11`: çip, online, şifresiz); TechPOS'un işlem türü (aşağıda) |
| `ZNo`, `RNo`, `InvoiceNo`, `TransactionUniqueId` | İstekteki adisyon ve ASK'nın işlem kimliği, TechPOS'un geri döndürdüğü haliyle |
| `SlipType`, `CustomerSlip`, `MerchantSlip`, `Printed` | Üretilen nüshalar (`NO_SLIP`, `MERCHANT`, `CUSTOMER`, `BOTH`), cihaz serbest fiş gövdesi olarak müşteri ve işyeri fişi, fişi cihaz bastı mı |

`Pos.TransactionType` değerleri: `sale`, `cancel`, `preAuthorization`, `preAuthorizationClose`, `preAuthorizationCancel` (açık batch'teki ön provizyonun ya da kapamasının iptali), `offBatchPreAuthorizationCancel`, `refund`, `refundWithRRN`, `loyaltyInstallment` (taksitli satış), `loyaltyPointsUsage`, `lateChargeInstallment` (vade farklı taksit). Cihaz menüsünden yapılmış işlemlerin sorgusunda başka adlar da gelebilir; tanımadığınız adı olduğu gibi saklayın.

| Status | Para çekildi mi | Kasiyere |
|---|---|---|
| `APPROVED` | **Evet** | İşlem onaylandı. |
| `DECLINED` | Hayır | Banka reddetti (`ErrorCode` bankanın kodu). Başka kart. |
| `TIMEOUT` | Hayır | Kart süresinde okutulmadı. |
| `CANCELLED` | Hayır | Cihaz ekranından vazgeçildi. |
| `FAILED` | Hayır | İşlem tamamlanamadı. |
| `UNKNOWN` | **Belki** | Sonuç belirsiz. Tekrar çekmeden önce mutabakat yapın; yeni referansla yeniden denemeyin. |
| `PENDING` | Henüz yok | **Sonuç değildir**: işlem sürüyor. Yalnızca `Wait` verilmiş `RESULT` sorgusunun yanıtında gelir; ödeme komutunun kendi yanıtında gelmez. Biraz sonra yeniden sorun. |

`PENDING`'i ayrıca ele alın; tanımadığınız diğer `Status` değerlerini `UNKNOWN` gibi ele alın.

**TechPOS bilgileri.** Kart numarası (maskeli), kart türü, banka, işyeri ve terminal numarası, RRN, STAN, işlem ve batch numarası, işlem kodu, müşteri ve işyeri fişi, adisyon alanları `Pos` bloğundadır. Açık kart numarası hiçbir mesajda yoktur.

**SlipText.** Fişi harici uygulama basıyorsa (TSM'de `PrintOwner` 2) TechPOS fişi basmaz, ASK müşteri nüshasını `SlipText` ile düz metin satırları olarak verir:

```json
"SlipText":["   ÖRNEK MAĞAZA","KART NO      000000******1234","TUTAR          45,50 TL"]
```

- Her satırı olduğu gibi, düz metin olarak basın. Satırlar boşlukla hizalıdır, sağdaki boşluk kırpılmıştır; yazı tipi ve kalınlık bilgisi ile görsel (logo) satırları atılmıştır.
- Veri beklenen biçimde değilse ASK ham veriyi tek elemanlı dizi olarak verir. Satır biçimi ileride genişleyebilir: tanımadığınız alanları yok sayın.
- `PrintOwner` 1 (cihaz basar) ya da 3 (kimse basmaz) ise, TechPOS fiş verisi döndürmediyse ve `PENDING` yanıtında `SlipText` `null`'dır. İşyeri nüshası gelmez.
- Fişin üzerinde TechPOS'un bastığı bilgiler (maskeli kart numarası, onay kodu, işyeri ve terminal numarası) bulunur; aynı bilgiler ayrı alan olarak `Pos` içindedir. `Pos.CustomerSlip` ve `Pos.MerchantSlip` fişi cihaz serbest fiş gövdesi olarak her `PrintOwner`'da taşır.

### RESULT sorgusu

Bir ödemenin sonucunu referansla sorar. Bağlantı ödeme sırasında koptuysa yeniden bağlanıp bunu kullanın.

```json
{"Type":"RESULT","MessageId":"9","Reference":"FIS-000123","Wait":20}
```

| `Wait` | Davranış |
|---|---|
| verilmedi | İşlem bittiyse `RESULT`. Sürüyorsa `ERROR IN_PROGRESS`. |
| 0 ile 30 (saniye, kesirli olabilir) | İşlem bittiyse hemen `RESULT`. Sürüyorsa bitmesi en çok `Wait` kadar beklenir (yoklama yapılmaz, işin bitişine bağlanır): süre içinde biterse kesin `RESULT`; dolarsa `Status: "PENDING"` ile `RESULT` (`AuthCode`, `CompletedAt`, `ErrorCode`, `ErrorMessage`, `SlipText` `null`; `Printed` `false`). `Wait: 0` beklemeden `PENDING` döner. |
| sayı değil, eksi ya da 30'dan büyük | `ERROR INVALID_REQUEST` |

Referans yoksa `ERROR NOT_FOUND`: komut cihaza hiç ulaşmamıştır.

### CHECK_TRANSACTION → RESULT

TechPOS'taki bir işlemi sorar. Ekran açmaz; ödeme sürerken de yanıtlanır.

```json
{"Type":"CHECK_TRANSACTION","MessageId":"13","Reference":"FIS-000123"}
{"Type":"CHECK_TRANSACTION","MessageId":"14","ProcessOrReferenceNumber":"620906167424"}
```

- **ASK'dan geçmiş işlem** kendi referansınızla (`Reference`) sorulur; TechPOS numarasını ASK kendi kaydından bulur. Önerilen yol budur. Referansla kayıt yoksa ya da kaydın TechPOS numarası yoksa `ERROR NOT_FOUND`.
- **ASK'dan geçmemiş işlem** (ör. cihaz menüsünden yapılan) fişten okunan işlem no ya da RRN ile (`ProcessOrReferenceNumber`, 1 ile 20 karakter) sorulur.
- İkisi birlikte verilirse sorgu numarayla yapılır, alanlar `Reference` kaydından doldurulur. İkisi de yoksa `ERROR INVALID_REQUEST`.

Yanıt `RESULT`'ın 17 alanıdır; `Pos` TechPOS'un sorgu yanıtıdır (işlem bulunamadıysa `Approved: false` ve TechPOS'un iletisi). İşlem ASK'dan geçmediyse (yalnızca numarayla sorulduysa) `Reference`, `TransactionId`, `Operation`, `SaleType`, `CurrencyCode`, `CompletedAt` `null` gelir. `Amount` TechPOS'un onayladığı tutardır (sıfırsa ASK kaydındaki tutar); `Status` TechPOS'un yanıtından çıkarılır, `PENDING` olmaz; `Printed` her zaman `false`'tur. `SlipText` aynı kuralla (`PrintOwner` 2) TechPOS'un sorgu yanıtındaki müşteri fişinden doldurulur.

### END_OF_DAY → END_OF_DAY_RESULT

```json
{"Type":"END_OF_DAY","MessageId":"10","Reference":"GS-2026-11-22","ReportOption":0,"ZNo":"0042"}
```
```json
{"Type":"END_OF_DAY_RESULT","MessageId":"10","Reference":"GS-2026-11-22","Approved":true,"Status":"STATUS_SUCCESS",
 "Message":"GÜN SONU BAŞARILI","ResponseCode":"00","BatchNo":"000042","ZNo":"0042","TransDateTime":"20261122183000",
 "Totals":[{"CurrencyCode":"0949","PositiveAmount":1250050,"PositiveCount":31,"NegativeAmount":10000,"NegativeCount":1}],
 "SlipData":null}
```

- `ReportOption`: 0 özet, 1 ayrıntılı. `ZNo` TechPOS'a gider.
- `Reference` isteğe bağlıdır (en çok 100 karakter; fazlası kesilir) ve yanıtta geri döner; verilmezse `null`. Yineleme anahtarı **değildir**: aynı referansla ikinci istek ikinci bir gün sonu başlatır.
- TSM'de `EndOfDayRemoteEnabled` kapalıysa `ERROR OPERATION_NOT_ALLOWED`.
- `SlipData` yalnızca fişi harici uygulama basıyorsa (`PrintOwner` 2) ve TechPOS fiş verisi döndürdüyse doludur, TechPOS'un verdiği haliyle (dönüştürülmeden). `PrintOwner` 1 ya da 3 ise `null`.
- `BatchNo`, `Totals` ve `ResponseCode` her durumda döner.
- Gün sonu ödemeyle aynı şeridi kullanır: ödeme sürerken `DEVICE_BUSY`. Komut en çok 10 dakika beklenir; yanıt gelmezse `POS_TIMEOUT`.

### PRINT_LAST_RECEIPT → COMMAND_RESULT

```json
{"Type":"PRINT_LAST_RECEIPT","MessageId":"11","CopyType":0}
```
```json
{"Type":"COMMAND_RESULT","MessageId":"11","Command":"PRINT_LAST_RECEIPT","ResultCode":"APPROVED","ResultCodeValue":0,
 "Message":null,"Printed":true,"Pos":{"Approved":true,"Rrn":"620906167424","CustomerSlip":"{\"lines\":[...]}","...":"..."}}
```

`CopyType`: 0 iki nüsha, 1 müşteri, 2 işyeri; başka değer `INVALID_REQUEST`. Yanıt sonucu ve TechPOS'un yeniden bastığı işlemin yanıtını (`Pos`, fiş verisiyle) taşır. `ResultCode` için bkz. §5 "Lisans ve izinler".

### ACQUIRER_LIST

```json
{"Type":"ACQUIRER_LIST","MessageId":"15"}
```
```json
{"Type":"ACQUIRER_LIST","MessageId":"15","Approved":true,"Status":"STATUS_SUCCESS","Message":null,
 "Acquirers":[{"AcquirerId":"0002","Name":"Örnek Banka A","TerminalNo":["TP000001"],"MerchantNo":"000000001","IsDefault":true,"IsActive":true}]}
```

TechPOS'un yanıtı olduğu gibi döner. Etkin olmayan banka da listelenir (`IsActive: false`); ödeme için seçtirmeyin. `Approved` false ise liste alınamamıştır; neden `Message`'dadır.

### STATUS — cihaz durumu

```json
{"Type":"STATUS","MessageId":"17"}
```
```json
{"Type":"STATUS","MessageId":"17","Available":true,"Busy":false,"PosConnected":true,"Mode":1,"OutOfServiceReason":null,
 "License":{"ValidTo":"2026-12-31","DaysLeft":39,"InGrace":false},"AppVersion":"1.0.9","PaymentSerialNo":"PMR000000001"}
```

| Alan | Anlamı |
|---|---|
| `Available` | Cihaz hizmette ve ödeme uygulaması hazır. ASK'nın kendi yürüttüğü ödeme ya da komut bunu `false` yapmaz; launcher'ın bildirdiği meşguliyet (ör. güncelleme kurulumu) yapar. |
| `Busy` | TechPOS'ta bir ödeme ya da komut sürüyor. |
| `PosConnected` | Cihazdaki ödeme uygulamasına (TechPOS) bağlı mı. |
| `Mode` | 1 hizmette, 2 hizmet dışı, 3 meşgul, 4 güvenlik kilidi. |
| `OutOfServiceReason` | Kip 1 ve 3'te `null`. Kip 2'de `POS_DOWN` (TechPOS bağlı değil ya da kurulumu tamam değil) `TAMPERED` (ASK'nın bütünlüğü doğrulanamadı) ya da launcher'ın verdiği neden: `STATUS`, `MERCHANT`, `COMMAND`, `NTP`, `SAFE_MODE`, `NOT_ENROLLED`, `UPDATING`, `SERVICE_MODE` (cihaz yetkili servis modunda ya da servis ekranı açık), `NO_OWNER`, `KEY_REJECTED`, `APP_MISSING`, `ASK_DOWN`. Yeni neden eklenebilir; tanımadığınızı olduğu gibi gösterin. Kip 4'te launcher'ın nedeni ya da `null`. |
| `License` | `ValidTo`: oturumdaki lisansın bitiş günü (`yyyy-MM-dd`); `DaysLeft`: bitiş gününe kalan tam gün. İkisi de tolerans günlerini katmaz, süresiz lisansta ikisi de `null`. Bitiş günü geçmiş ama tolerans süresi sürüyorsa (istekler kabul ediliyor) `DaysLeft` 0 ve `InGrace` `true`. |
| `AppVersion` | ASK'nın sürümü. |
| `PaymentSerialNo` | Cihazın TSM'deki ödeme seri numarası; tanımlı değilse `null`. `HELLO_OK.DeviceSerial` cihazın kendi seri numarasıdır. |

**Yeni ödeme kabul edilir mi:** `Available && !Busy`.

### PING → PONG

```json
{"Type":"PING","MessageId":"18"}
```
```json
{"Type":"PONG","MessageId":"18"}
```

İsteğe bağlıdır; bağlantıyı açık tutmak için gerekmez (§1).

### ERROR — ret

```json
{"Type":"ERROR","MessageId":"2","Code":"DEVICE_BUSY","Message":"Cihazda başka bir işlem yürüyor"}
```

`Message` geliştirici içindir; son kullanıcıya `Code`'a göre kendi metninizi gösterin. Bir ödeme komutuna dönen `ERROR`, **bu isteğin işlenmediği** anlamına gelir ve çekim yoktur; üç kod dışında:

- `INTERNAL_ERROR`: işlem başlamış olabilir. `RESULT` ile sonucu sorun.
- `IN_PROGRESS`, `DUPLICATE_REFERENCE`: aynı referanslı **önceki** işlem sürüyor ya da yapılmış. Önce onun sonucunu sorun.

## 6. Hata kodları

| Code | Ne zaman | Ne yapmalı |
|---|---|---|
| `LICENSE_INVALID` | Kimlik ya da anahtar hatalı, lisans kaldırıldı, başlangıç tarihi gelmedi, TSM'deki tarih çözülemedi. **Her istekte gelebilir** | Lisans bilgisini kontrol edin; TSM'de düzelince aynı bağlantı çalışır |
| `LICENSE_EXPIRED` | Bitiş günü ve tolerans günleri geçti. **Her istekte gelebilir** | Payera ile iletişime geçin |
| `CHANNEL_DISABLED` | Lisansın kanal listesi bağlanılan kanalı kapsamıyor. **Her istekte gelebilir** | TSM'de lisansın kanal listesini düzeltin |
| `PROTOCOL_UNSUPPORTED` | `ProtocolVersion` 1 ya da 2 değil ya da yok | `ProtocolVersion: 2` gönderin |
| `NOT_AUTHENTICATED` | `HELLO` gönderilmeden istek | Önce `HELLO` |
| `INVALID_MESSAGE` | Gövde geçerli JSON nesnesi değil, `Type` yok ya da 32 düzeyden derin | İstemci hatası |
| `UNKNOWN_TYPE` | Tanınmayan `Type` (mesaj türü olmayan `PRE_AUTH`, `PRE_AUTH_CLOSE`, `PRE_AUTH_VOID`, `REFUND_WITH_RRN` dahil) | İstemci hatası |
| `NOT_SUPPORTED` | İşlem katalogda var ama TechPOS henüz istemeye açmadı (§5'teki yedi işlem); lisansa bakılmaz | İşlem başlamadı, çekim yok; işlemi sunmayın |
| `INVALID_REQUEST` | Alan geçersiz: ödeme alanları, `Wait`, `CopyType`, `ProcessOrReferenceNumber`, asıl işlem alanı eksik | `Message`'a bakın, düzeltin |
| `OPERATION_NOT_ALLOWED` | İşlem lisansta yok (`Message` işlemi adlandırır, §5); `END_OF_DAY` TSM'de kapalı | Lisansı TSM'de güncelletin |
| `DUPLICATE_REFERENCE` | Aynı referans başka işlem türü, tutar, para birimi, taksit ya da satış çeşidiyle geldi | Bu istek işlenmedi ama ilk işlem onaylanmış olabilir: önce `RESULT` ile ilk işlemin sonucunu sorun; ayrı bir işlemse yeni referans |
| `IN_PROGRESS` | Bu referansla işlem sürüyor (`Wait`'siz `RESULT` ya da yinelenen ödeme) | Çekim olabilir, "işlem yapılmadı" demeyin: `RESULT` ile `Wait` vererek sonucu bekleyin |
| `NOT_FOUND` | Bu referansla işlem yok; `CHECK_TRANSACTION`'da kaydın TechPOS numarası yok | Komut cihaza ulaşmamış; aynı referansla güvenle yeniden deneyin |
| `ORIGINAL_NOT_FOUND` | Asıl işlem yok ya da türü uymuyor | Referansı kontrol edin |
| `ORIGINAL_NOT_APPROVED` | Asıl işlem onaylanmamış | — |
| `DEVICE_BUSY` | Başka bir ödeme ya da komut sürüyor | Bitmesini bekleyin |
| `DEVICE_UNAVAILABLE` | Cihaz hizmet dışı ya da güvenlik kilidinde (ödeme, bütün terminal komutları ve TechPOS sorguları); TechPOS bağlı değil; TechPOS kurulumu tamam değil (ödeme, gün sonu, son fiş); TechPOS terminal komutu sürerken gitti (sonuç belirsiz) | `STATUS` ile kipi ve nedeni okuyun; cihazı kontrol edin |
| `POS_TIMEOUT` | TechPOS ekran açan terminal komutuna (gün sonu, son fiş, kurtarma, menü, bakım) 10 dakikada yanıt vermedi | Komut çalışmış olabilir: cihazı kontrol edin, sonra yeniden deneyin |
| `INTERNAL_ERROR` | ASK isteği işlerken beklenmeyen bir hata aldı (ASK 1.0.3) | **Ödemede çekim yapılmış olabilir**: yeni ödeme açmayın, `RESULT` ile sonucu sorun |

`CHECK_TRANSACTION`, `ACQUIRER_LIST` ve `PROPERTIES_INFO` yalnızca okur: hizmet dışı ya da kilitli cihazda ve TechPOS bağlı değilken `DEVICE_UNAVAILABLE` alır, TechPOS kurulumu eksikken yanıtlanır.

`RESULT.ErrorCode` bunlardan ayrıdır ve işlemin sonucunu açıklar: `NOT_SENT`, `POS_NOT_REACHED` (çekim yok), `RESULT_UNKNOWN` (belirsiz) ya da TechPOS'un veya bankanın kodu.

## 7. Diğer kanallar

Mesajlar her kanalda aynı JSON'dur. Hangi kanalların açık olduğuna TSM karar verir (`EnabledChannels`: 2 soket, 5 AIDL, 6 yerel REST, 8 Bluetooth). `Payera.Ask.Client`'ta karşılıkları: `TcpTransport` (Wi-Fi / Ethernet), `AdbUsbTransport` (USB kablo, soket kanalı), `BluetoothTransport`, `RestTransport`; istemci kodu her kanalda aynıdır.

**Bluetooth** (kanal 8): RFCOMM, seri port profili (SPP) UUID'si `00001101-0000-1000-8000-00805F9B34FB`. Çerçeve, mesajlar ve tek istemci kuralı soket kanalındakiyle aynıdır (§2). Cihaz bir kez eşleştirilir (Android Ayarlar'dan görünür yapılır, HSU eşleşir); varsayılan olarak yalnızca eşleşmiş cihazdan şifreli bağlantı kabul edilir. Windows eşleşmiş cihaza bir COM portu açar ("Diğer Bluetooth seçenekleri → COM bağlantı noktaları", **Giden** port), macOS `/dev/cu.<cihaz adı>`; o porta çerçeveleri yazıp okumanız yeterlidir.

**Yerel REST** (port `RestPort`, varsayılan 9200): her istek kendi oturumudur. `POST /v1/messages`, başlıklar `Content-Type: application/json`, `X-Client-Id`, `X-License-Key`; gövde tek bir ASK mesajıdır, `HELLO` göndermek gerekmez (ASK örtük `HELLO`'yu sürüm 2 ile yapar). Yanıt `200 {"Reply": {...}, "Events": [...]}`. Örtük `HELLO` reddedilirse (`LICENSE_INVALID`, `LICENSE_EXPIRED`, `CHANNEL_DISABLED`) HTTP 401 döner, neden `Reply.Code`'dadır. Lisansta olmayan işlemin reddi HTTP 200 ve `Reply.Code: OPERATION_NOT_ALLOWED` ile döner. 401'de `Reply.MessageId` ASK'nın örtük HELLO'sunun kimliğidir (`"hello"`), isteğinizinki değil. Ara olaylar (`Events`) canlı gelmez, son yanıtla birlikte gelir; ödeme yanıtı en çok 15 dakika beklenir (süre dolarsa 504, ödeme sürer, sonucu `RESULT` ile sorun). `GET /v1/health` lisans istemez, `200 {"Status":"UP"}` döner.

```
curl -s -H "Content-Type: application/json" -H "X-Client-Id: acme" -H "X-License-Key: ..." \
     -d '{"Type":"SALE","MessageId":"m-1","Reference":"MBUS-1","Amount":4550}' http://127.0.0.1:9200/v1/messages
```

HTTP katmanının hataları `{"Code","Message"}` gövdesiyle gelir (`Reply` yoktur):

| HTTP | Code | Ne zaman |
|---|---|---|
| 400 | `INVALID_MESSAGE`, `BAD_REQUEST` | Gövde tek bir JSON nesnesi değil ya da 32 düzeyden derin; HTTP isteği bozuk |
| 403 | `FORBIDDEN` | İstek `Origin` başlığı taşıyor (tarayıcı) ya da `Host` bir ad: adres olarak cihazın IP'sini, `127.0.0.1`'i ya da `localhost`'u kullanın |
| 404, 405 | `NOT_FOUND`, `METHOD_NOT_ALLOWED` | Adres ya da yöntem yanlış. Bu `NOT_FOUND`'u `Reply` içindeki "bu referansla işlem yok" ile karıştırmayın |
| 408 | `REQUEST_TIMEOUT` | İstek 10 saniyede tamamlanmadı; işlenmedi |
| 411, 413, 415 | `LENGTH_REQUIRED`, `PAYLOAD_TOO_LARGE`, `UNSUPPORTED_MEDIA_TYPE` | `Content-Length` yok (parçalı gönderim kabul edilmez), gövde 64 KB'tan büyük, `Content-Type` `application/json` (UTF-8) değil |
| 431 | `HEADER_TOO_LARGE` | İstek başlıkları 8 KB'tan büyük |
| 500 | `INTERNAL_ERROR` | Beklenmeyen hata. **Ödemede çekim yapılmış olabilir**, sonucu `RESULT` ile sorun |
| 503 | `BUSY` | Aynı anda en çok 4 bağlantı sunulur; biraz sonra yeniden deneyin |
| 504 | `TIMEOUT` | Son yanıt 15 dakikada gelmedi. **Ödeme sürüyor olabilir**, sonucu `RESULT` ile sorun |

Lisansı reddedilen isteğin 401 yanıtı 0,5 ile 4 saniye arasında bekletilir.

**AIDL** (cihazdaki Android uygulaması): `ISaleLayer.getProtocolVersion()` 2 döner. Lisans tek başına yetmez: çağıran uygulamanın imza sertifikasının SHA-256 özeti lisansın `AppSignatures` listesinde olmalıdır. Liste boşsa `CHANNEL_DISABLED`, imza listede yoksa `LICENSE_INVALID`.

AIDL kurulumu: `samples/android/aidl/` altındaki `ISaleLayer.aidl` ve `ISaleLayerCallback.aidl` dosyalarını projenize aynı paket yoluyla kopyalayın, servise `Intent("com.payera.ask.channel.SALE_LAYER").setPackage("com.payera.ask")` ile bağlanın, Android 11+ için manifeste `<queries><package android:name="com.payera.ask" /></queries>` ekleyin. Her `send()` tek bir JSON mesajıdır (çerçeve yok); yanıtlar ve ara olaylar geri çağrıya gelir, oturum geri çağrı nesnesine bağlıdır (önce `HELLO`). Kotlin örneği: `samples/android/SaleLayerClient.kt`.

AIDL oturumunun kuralları:

- Tek bir geri çağrı nesnesi kullanın. Bir uygulamanın en çok 4 oturumu olur; sınır dolunca en uzun süredir sessiz olan oturumu kapatılır, kapatılamıyorsa `DEVICE_BUSY` döner. Yanıtı beklenen en çok 32 mesaj sıraya girer.
- `HELLO` 10 saniye içinde gelmelidir. Oturum kapatılınca `MessageId`'siz `NOT_AUTHENTICATED` gelir: yeniden `HELLO` gönderin.
- ASK açılırken gelen mesaj `DEVICE_UNAVAILABLE` alır: birkaç saniye sonra yeniden deneyin.
- Mesaj en çok 65 536 karakterdir; büyüğü `MessageId`'siz `INVALID_MESSAGE` alır.

**Örnek kodlar.** Bağımlılıksız, simülatöre karşı denenmiş istemciler: Node.js `samples/nodejs/ask-client.mjs` (soket ve REST), Java `samples/java/AskClientExample.java` (soket ve REST). .NET için `Payera.Ask.Client` kütüphanesi (.NET 8+ ve .NET Framework 4.6.2+). Kendi dilinizde yazarken: uzunluk ön eki **bayt** sayısıdır, okuma döngüyle tamamlanır, yanıtlar `MessageId` ile eşlenir; Bluetooth'ta işletim sisteminin eşleşmiş cihaza açtığı seri porta (Windows COM, macOS `/dev/cu.*`) aynı çerçeveler yazılıp okunur.

## 8. Güvenli ödeme kuralları

Bu üç kural uygulanırsa bağlantı ne zaman koparsa kopsun müşteri **iki kez çekilmez** ve **hiçbir sonuç kaybolmaz**:

1. **Referans tekildir ve tekrar denemede değişmez.** ASK aynı `Reference` ile gelen ikinci komutu karttan tekrar çekmez; ilk işlemin sonucunu döner. İkinci istek tutar, para birimi, taksit, işlem türü ya da satış çeşidiyle ilkinden farklıysa `DUPLICATE_REFERENCE` alır (yalnızca `Description` ve `Metadata` farkı aynı istek sayılır). Referansı fiş/sipariş numaranızdan türetin.
2. **Bağlantı ödeme sırasında koparsa yeni ödeme açmayın.** ASK işlemi tamamlar ve sonucu saklar. Yeniden bağlanın, `HELLO` gönderin, `RESULT {Reference, Wait: 20}` sorun:
   - `RESULT` → kesin sonuç.
   - `RESULT` + `Status: PENDING` → işlem sürüyor; aynı sorguyu yineleyin.
   - `NOT_FOUND` → komut cihaza hiç ulaşmamış; aynı referansla yeniden başlatabilirsiniz.
3. **`UNKNOWN` bir sonuçtur, hata değil.** Para çekilmiş olabilir; kasiyere mutabakat gerektiğini gösterin, otomatik tekrar denemeyin.

Bir ödeme kart okutma dahil dakikalar sürebilir: ASK kartı `CardWaitTimeoutSec` (varsayılan 60, en çok 600 sn) kadar, sonucu bunun üstüne 120 sn daha bekler. Yanıt bekleme sürenizi buna göre, en az **13 dakika** tutun ya da kendi sürenizi doldurunca bağlantıyı kesmeden `RESULT` ile `Wait` vererek sorun.
