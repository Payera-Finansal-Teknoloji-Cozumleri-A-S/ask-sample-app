// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------
//
// Node.js (18+) ile ASK entegrasyonu: bağımlılık yok, yalnızca Node'un kendi modülleri.
// Soket kanalı (Wi-Fi / Ethernet; USB'de önce "adb forward tcp:9000 tcp:9000") ve yerel REST kanalı.
// Protokolün tamamı: docs/PROTOKOL.md
//
//   node samples/nodejs/ask-client.mjs socket 127.0.0.1 9000
//   node samples/nodejs/ask-client.mjs rest   127.0.0.1 9200

import net from "node:net";
import { randomUUID } from "node:crypto";

const CLIENT_ID = "dev";          // TSM'de size tanımlı istemci kodu
const LICENSE_KEY = "dev-license"; // ve lisans anahtarı

// ------------------------------------------------------------------ Soket kanalı

/**
 * Kalıcı bağlantı. Her mesaj: 4 bayt büyük uçlu uzunluk + UTF-8 JSON. Yanıt ve ara olaylar isteğin MessageId'siyle döner.
 */
class AskSocket {
  #socket;
  #buffer = Buffer.alloc(0);
  #pending = new Map(); // MessageId -> { resolve, reject, onEvent }

  async connect(host, port) {
    this.#socket = net.createConnection({ host, port });
    this.#socket.setNoDelay(true);
    await new Promise((resolve, reject) => {
      this.#socket.once("connect", resolve);
      this.#socket.once("error", reject);
    });
    this.#socket.on("data", (chunk) => this.#onData(chunk));
    this.#socket.on("close", () => {
      // Bağlantı koptu: bekleyen ödemenin sonucu cihazda saklıdır; yeniden bağlanıp RESULT ile sorun.
      for (const { reject } of this.#pending.values()) reject(new Error("Bağlantı koptu"));
      this.#pending.clear();
    });

    const hello = await this.request({ Type: "HELLO", ProtocolVersion: 2, ClientId: CLIENT_ID, LicenseKey: LICENSE_KEY });
    if (hello.Type !== "HELLO_OK") throw new Error(`Lisans reddedildi: ${hello.Code}`);
    return hello; // { DeviceSerial, ProtocolVersion, Operations: [...] }
  }

  /** İstek gönderir; EVENT'leri onEvent'e verir, ilk EVENT dışı yanıtla (RESULT, ERROR...) çözülür. */
  request(message, onEvent = () => {}) {
    const id = randomUUID().replaceAll("-", "");
    const body = Buffer.from(JSON.stringify({ ...message, MessageId: id }), "utf8");
    const header = Buffer.alloc(4);
    header.writeUInt32BE(body.length); // uzunluk BAYT olarak (Türkçe karakter birden çok bayttır)
    return new Promise((resolve, reject) => {
      this.#pending.set(id, { resolve, reject, onEvent });
      this.#socket.write(Buffer.concat([header, body]));
    });
  }

  close() {
    this.#socket?.end();
  }

  /** TCP akışından tam çerçeveleri ayıklar: tek "data" olayı yarım ya da birden çok çerçeve taşıyabilir. */
  #onData(chunk) {
    this.#buffer = Buffer.concat([this.#buffer, chunk]);
    while (this.#buffer.length >= 4) {
      const length = this.#buffer.readUInt32BE(0);
      if (this.#buffer.length < 4 + length) return;
      const message = JSON.parse(this.#buffer.subarray(4, 4 + length).toString("utf8"));
      this.#buffer = this.#buffer.subarray(4 + length);
      const waiter = this.#pending.get(message.MessageId);
      if (!waiter) continue;
      if (message.Type === "EVENT") {
        waiter.onEvent(message);
      } else {
        this.#pending.delete(message.MessageId);
        waiter.resolve(message);
      }
    }
  }
}

// ------------------------------------------------------------------ Yerel REST kanalı

/** Her istek ayrı: lisans başlıkta, HELLO gerekmez. Yanıt { Reply, Events }. */
async function restRequest(host, port, message) {
  const response = await fetch(`http://${host}:${port}/v1/messages`, {
    method: "POST",
    headers: { "Content-Type": "application/json", "X-Client-Id": CLIENT_ID, "X-License-Key": LICENSE_KEY },
    body: JSON.stringify({ MessageId: randomUUID().replaceAll("-", ""), ...message }),
    signal: AbortSignal.timeout(16 * 60_000), // ödeme yanıtı en çok 15 dakika beklenir
  });
  const body = await response.json();
  // Reply yoksa HTTP katmanının hatasıdır. 504 TIMEOUT ve 500 INTERNAL_ERROR'da ödeme yapılmış olabilir: RESULT ile sorun.
  if (!body.Reply) throw new Error(`REST HTTP ${response.status}: ${body.Code} ${body.Message}`);
  return body; // 401'de Reply bir ERROR'dur (LICENSE_INVALID...)
}

// ------------------------------------------------------------------ Örnek akış

/** Sonucu kasiyere anlatır. Pos: TechPOS'un yanıtı (kart no maskeli). */
function show(result) {
  if (result.Type === "ERROR" && ["INTERNAL_ERROR", "IN_PROGRESS", "DUPLICATE_REFERENCE"].includes(result.Code)) {
    // Çekim yapılmış olabilir: yeni ödeme açmayın, aynı referansın sonucunu { Type: "RESULT", Reference, Wait: 20 } ile sorun.
    console.log(`Sonuç belli değil, sorgulayın: ${result.Code} ${result.Message}`);
    return;
  }
  if (result.Type === "ERROR") {
    // İşlem başlamadı, çekim yok: Code'a göre davranın (DEVICE_BUSY, OPERATION_NOT_ALLOWED, INVALID_REQUEST...).
    console.log(`İşlem yapılmadı: ${result.Code} ${result.Message}`);
    return;
  }
  // APPROVED, DECLINED, TIMEOUT, CANCELLED, FAILED; UNKNOWN: para çekilmiş olabilir, tekrar çekmeyin, mutabakat yapın.
  console.log(`Sonuç: ${result.Status}, onay kodu ${result.AuthCode}, işlem ${result.TransactionId}`);
  if (result.Pos) {
    console.log(`  TechPOS: RRN ${result.Pos.Rrn}, işlem no ${result.Pos.ProcessNumber}, kart ${result.Pos.MaskedPan}`);
  }
}

const [mode = "socket", host = "127.0.0.1", portText] = process.argv.slice(2);
// Reference sizin fiş/sipariş no'nuzdur ve tekrar denemede DEĞİŞMEZ: aynı referansla ikinci istek karttan tekrar çekmez.
const sale = { Type: "SALE", Reference: `NODE-${Date.now()}`, Amount: 4550, CurrencyCode: "949" };

if (mode === "rest") {
  const port = Number(portText ?? 9200);
  const { Reply, Events } = await restRequest(host, port, sale);
  for (const event of Events) console.log(`  … ${event.Status}`);
  show(Reply);
  // Bağlantı koparsa: aynı referansla { Type: "RESULT", Reference, Wait: 20 } sorun.
  show((await restRequest(host, port, { Type: "RESULT", Reference: sale.Reference })).Reply);
} else {
  const port = Number(portText ?? 9000);
  const ask = new AskSocket();
  const hello = await ask.connect(host, port);
  console.log(`Bağlandı: ${hello.DeviceSerial}, izinli işlemler: ${hello.Operations.join(", ")}`);
  show(await ask.request(sale, (event) => console.log(`  … ${event.Status} ${event.Message ?? ""}`)));
  ask.close();
}
