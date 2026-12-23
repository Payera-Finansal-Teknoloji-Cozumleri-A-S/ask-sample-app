// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------
//
// Java (11+) ile ASK entegrasyonu: bağımlılık yok. Gerçek projede JSON için Jackson ya da Gson kullanın;
// burada okunabilirlik için yalnızca gereken alanlar küçük bir yardımcıyla okunur.
// Soket kanalı (Wi-Fi / Ethernet; USB'de önce "adb forward tcp:9000 tcp:9000") ve yerel REST kanalı.
// Protokolün tamamı: docs/PROTOKOL.md
//
//   java samples/java/AskClientExample.java socket 127.0.0.1 9000
//   java samples/java/AskClientExample.java rest   127.0.0.1 9200

import java.io.DataInputStream;
import java.io.DataOutputStream;
import java.io.IOException;
import java.net.Socket;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.nio.charset.StandardCharsets;
import java.time.Duration;
import java.util.UUID;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

public class AskClientExample {

    static final String CLIENT_ID = "dev";           // TSM'de size tanımlı istemci kodu
    static final String LICENSE_KEY = "dev-license"; // ve lisans anahtarı

    // ------------------------------------------------------------------ Soket kanalı

    /**
     * Kalıcı bağlantı. Her mesaj: 4 bayt büyük uçlu uzunluk + UTF-8 JSON. Aynı anda tek istek gönderen basit
     * istemci; ödeme beklerken STATUS sormak isterseniz okuma döngüsünü ayrı iş parçacığına alıp MessageId ile eşleyin.
     */
    static final class AskSocket implements AutoCloseable {
        private final Socket socket;
        private final DataInputStream in;
        private final DataOutputStream out;

        AskSocket(String host, int port) throws IOException {
            socket = new Socket(host, port);
            socket.setTcpNoDelay(true);
            in = new DataInputStream(socket.getInputStream());
            out = new DataOutputStream(socket.getOutputStream());
        }

        /** İsteği gönderir; EVENT'leri yazdırır, ilk EVENT dışı yanıtı (RESULT, ERROR...) döner. */
        String request(String type, String fields) throws IOException {
            String id = UUID.randomUUID().toString().replace("-", "");
            String json = "{\"Type\":\"" + type + "\",\"MessageId\":\"" + id + "\"" + (fields.isEmpty() ? "" : "," + fields) + "}";
            byte[] body = json.getBytes(StandardCharsets.UTF_8);
            out.writeInt(body.length);   // big-endian; uzunluk BAYT olarak
            out.write(body);
            out.flush();
            while (true) {
                byte[] frame = new byte[in.readInt()];
                in.readFully(frame);     // read() istenenden az dönebilir: readFully tamamlar
                String message = new String(frame, StandardCharsets.UTF_8);
                if (!id.equals(text(message, "MessageId"))) continue;
                if ("EVENT".equals(text(message, "Type"))) {
                    System.out.println("  … " + text(message, "Status"));
                    continue;
                }
                return message;
            }
        }

        @Override
        public void close() throws IOException {
            socket.close();
        }
    }

    // ------------------------------------------------------------------ Yerel REST kanalı

    /** Her istek ayrı: lisans başlıkta, HELLO gerekmez. Yanıt {"Reply": {...}, "Events": [...]}. */
    static String restRequest(String host, int port, String type, String fields) throws Exception {
        String json = "{\"Type\":\"" + type + "\",\"MessageId\":\"" + UUID.randomUUID().toString().replace("-", "") + "\","
                + fields + "}";
        HttpRequest request = HttpRequest.newBuilder(URI.create("http://" + host + ":" + port + "/v1/messages"))
                .timeout(Duration.ofMinutes(16))                 // ödeme yanıtı en çok 15 dakika beklenir
                .header("Content-Type", "application/json")
                .header("X-Client-Id", CLIENT_ID)
                .header("X-License-Key", LICENSE_KEY)
                .POST(HttpRequest.BodyPublishers.ofString(json, StandardCharsets.UTF_8))
                .build();
        return HttpClient.newHttpClient().send(request, HttpResponse.BodyHandlers.ofString(StandardCharsets.UTF_8)).body();
    }

    // ------------------------------------------------------------------ Örnek akış

    public static void main(String[] args) throws Exception {
        String mode = args.length > 0 ? args[0] : "socket";
        String host = args.length > 1 ? args[1] : "127.0.0.1";
        // Reference sizin fiş/sipariş no'nuzdur ve tekrar denemede DEĞİŞMEZ: aynı referansla ikinci istek karttan tekrar çekmez.
        String sale = "\"Reference\":\"JAVA-" + System.currentTimeMillis() + "\",\"Amount\":4550,\"CurrencyCode\":\"949\"";

        if (mode.equals("rest")) {
            int port = args.length > 2 ? Integer.parseInt(args[2]) : 9200;
            String body = restRequest(host, port, "SALE", sale);
            show(body.substring(body.indexOf("\"Reply\":") + 8)); // Reply nesnesi; Events ara aşamalardır
            return;
        }

        int port = args.length > 2 ? Integer.parseInt(args[2]) : 9000;
        try (AskSocket ask = new AskSocket(host, port)) {
            String hello = ask.request("HELLO",
                    "\"ProtocolVersion\":2,\"ClientId\":\"" + CLIENT_ID + "\",\"LicenseKey\":\"" + LICENSE_KEY + "\"");
            if (!"HELLO_OK".equals(text(hello, "Type"))) {
                System.out.println("Lisans reddedildi: " + text(hello, "Code"));
                return;
            }
            System.out.println("Bağlandı: " + text(hello, "DeviceSerial"));
            show(ask.request("SALE", sale));
        }
        // Bağlantı ödeme sırasında koparsa yeni ödeme açmayın: yeniden bağlanıp HELLO, sonra
        // RESULT {"Reference": ..., "Wait": 20} ile aynı referansın sonucunu sorun.
    }

    /** Sonucu kasiyere anlatır. ERROR: işlem başlamadı (aşağıdaki üç kod dışında). UNKNOWN: para çekilmiş olabilir, mutabakat yapın. */
    static void show(String result) {
        String code = text(result, "Code");
        if ("ERROR".equals(text(result, "Type"))
                && ("INTERNAL_ERROR".equals(code) || "IN_PROGRESS".equals(code) || "DUPLICATE_REFERENCE".equals(code))) {
            // Çekim yapılmış olabilir: yeni ödeme açmayın, aynı referansın sonucunu RESULT ile sorun.
            System.out.println("Sonuç belli değil, sorgulayın: " + code + " " + text(result, "Message"));
            return;
        }
        if ("ERROR".equals(text(result, "Type"))) {
            System.out.println("İşlem yapılmadı: " + text(result, "Code") + " " + text(result, "Message"));
            return;
        }
        System.out.println("Sonuç: " + text(result, "Status") + ", onay kodu " + text(result, "AuthCode")
                + ", işlem " + text(result, "TransactionId"));
        // Pos: TechPOS'un yanıtı (kart no maskeli). İlk eşleşme Pos içindeki alandır.
        System.out.println("  TechPOS: RRN " + text(result, "Rrn") + ", kart " + text(result, "MaskedPan"));
    }

    /** Düz bir metin alanını okur (örnek için; gerçek projede JSON kütüphanesi kullanın). */
    static String text(String json, String field) {
        Matcher m = Pattern.compile("\"" + field + "\":\"((?:[^\"\\\\]|\\\\.)*)\"").matcher(json);
        return m.find() ? m.group(1) : null;
    }
}
