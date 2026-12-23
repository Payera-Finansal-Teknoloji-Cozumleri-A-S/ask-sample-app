// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------
//
// Cihazın kendisinde çalışan bir Android satış uygulamasının ASK'ya AIDL ile bağlanması (Kotlin).
// Mesajlar soket kanalındakiyle aynı JSON'dur; çerçeve yoktur, her çağrı tek mesajdır.
//
// Kurulum:
//  1. samples/android/aidl/com/payera/ask/channel/*.aidl dosyalarını projenizin src/main/aidl/ klasörüne aynı paket
//     yoluyla kopyalayın; build.gradle'da: android { buildFeatures { aidl = true } }
//  2. AndroidManifest.xml'e (Android 11+ paket görünürlüğü):
//       <queries><package android:name="com.payera.ask" /></queries>
//  3. Lisans: TSM'de lisansınızın AppSignatures listesinde uygulamanızın imza sertifikasının SHA-256 özeti olmalı;
//     hiçbir lisansta imza listesi yoksa CHANNEL_DISABLED, imzanız yoksa LICENSE_INVALID. Cihazda AIDL kanalı açık
//     olmalı (EnabledChannels 5).
//
// Bağlantının yaşam döngüsü (bu sınıf hepsini yönetir):
//  - ASK açılırken gelen HELLO "DEVICE_UNAVAILABLE" alır: birkaç saniye sonra yeniden denenir.
//  - ASK güncellenir ya da çökerse Android bağı koparır: bekleyen işler "DISCONNECTED" ile biter, yeniden bağlanılır.
//    Bekleyen ödemenin sonucunu aynı Reference ile RESULT sorarak alın; yeni referansla tekrar çekmeyin.
//  - ASK oturumu kapatırsa (MessageId'siz NOT_AUTHENTICATED) yeniden HELLO gönderilir.
//
// Bu dosya ASK'nın AIDL arayüzüne karşı derlenerek denetlenir.

package com.example.kasa

import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.ServiceConnection
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.RemoteException
import com.payera.ask.channel.ISaleLayer
import com.payera.ask.channel.ISaleLayerCallback
import org.json.JSONObject
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap

/**
 * @param clientId TSM'de tanımlı istemci kodunuz.
 * @param licenseKey Payera'dan aldığınız lisans anahtarı. Kodun içine yazmayın; güvenli depodan okuyun.
 * @param onReady Oturum açıldı (HELLO_OK): satış yapılabilir. Ana iş parçacığında çağrılır.
 * @param onUnavailable Oturum kapalı ve nedeni (ör. LICENSE_INVALID kalıcıdır, DEVICE_UNAVAILABLE geçicidir).
 *   Ana iş parçacığında çağrılır.
 */
class SaleLayerClient(
    private val context: Context,
    private val clientId: String,
    private val licenseKey: String,
    private val onReady: (hello: JSONObject) -> Unit = {},
    private val onUnavailable: (code: String, message: String) -> Unit = { _, _ -> },
) {
    private val main = Handler(Looper.getMainLooper())

    @Volatile
    private var service: ISaleLayer? = null

    @Volatile
    private var bound = false

    /** HELLO_OK alındı mı. */
    @Volatile
    var ready = false
        private set

    /** Art arda başarısız denemede bekleme (ms); her denemede iki katına çıkar, üst sınırı vardır. */
    private var retryDelay = FIRST_RETRY_MILLIS

    /** MessageId -> (ara olay, son yanıt). EVENT'ler ilkine, son yanıt (RESULT, PONG, ERROR...) ikincisine gider. */
    private val waiting = ConcurrentHashMap<String, Pair<(JSONObject) -> Unit, (JSONObject) -> Unit>>()

    /**
     * Oturum bu geri çağrı nesnesine bağlıdır: aynı nesneyle gönderilen mesajlar aynı oturumdadır (önce HELLO).
     * Geri çağrı binder iş parçacığında gelir; arayüzü güncellerken ana iş parçacığına geçin.
     */
    private val callback = object : ISaleLayerCallback.Stub() {
        override fun onMessage(message: String) {
            val json = try {
                JSONObject(message)
            } catch (_: Exception) {
                return
            }
            val id = json.optString("MessageId")
            if (id.isEmpty()) {
                // Kimliksiz ERROR oturumun kendisiyle ilgilidir: oturum kapatıldı ya da HELLO süresinde gelmedi.
                if (json.optString("Type") == "ERROR") main.post { sessionLost(json.optString("Code"), json.optString("Message")) }
                return
            }
            val (onEvent, onReply) = waiting[id] ?: return
            if (json.optString("Type") == "EVENT") {
                onEvent(json)
            } else {
                waiting.remove(id)
                onReply(json)
                // Oturum ASK tarafında kapanmış: sonraki istekler için yeniden HELLO.
                if (json.optString("Code") == "NOT_AUTHENTICATED") main.post { sessionLost("NOT_AUTHENTICATED", json.optString("Message")) }
            }
        }
    }

    private val connection = object : ServiceConnection {
        override fun onServiceConnected(name: ComponentName, binder: IBinder) {
            val remote = ISaleLayer.Stub.asInterface(binder)
            val version = try {
                remote.protocolVersion
            } catch (_: RemoteException) {
                return // Bağ hemen koptu; onServiceDisconnected / onBindingDied gelir.
            }
            if (version < PROTOCOL_VERSION) {
                onUnavailable("PROTOCOL_UNSUPPORTED", "Cihazdaki ASK protokol $version konuşuyor; en az $PROTOCOL_VERSION gerekir")
                return
            }
            service = remote
            hello()
        }

        override fun onServiceDisconnected(name: ComponentName) {
            // ASK süreci öldü: Android aynı bağla yeniden bağlar (onServiceConnected yeniden gelir, yeniden HELLO).
            service = null
            disconnected("ASK bağlantısı koptu")
        }

        override fun onBindingDied(name: ComponentName) {
            // ASK güncellendi ya da kaldırılıp kuruldu: bu bağ bir daha bağlanmaz. Bırakılır, yeniden bağlanılır.
            service = null
            disconnected("ASK güncellendi ya da yeniden kuruldu")
            if (bound) {
                try {
                    context.unbindService(this)
                } catch (_: IllegalArgumentException) {
                    // Zaten bırakılmış.
                }
                bound = false
                main.postDelayed({ bind() }, FIRST_RETRY_MILLIS)
            }
        }

        override fun onNullBinding(name: ComponentName) {
            // Servis bu isteğe bağ vermedi (eylem ya da paket yanlış).
            onUnavailable("NOT_CONNECTED", "ASK servisi bağlantıyı kabul etmedi; eylem ve paket adını denetleyin")
        }
    }

    /** ASK'ya bağlanır. ASK kurulu değilse ya da görünmüyorsa (manifestteki <queries>) false döner. */
    fun bind(): Boolean {
        if (bound) return true
        bound = context.bindService(
            Intent(ACTION).setPackage(PACKAGE),
            connection,
            Context.BIND_AUTO_CREATE,
        )
        if (!bound) onUnavailable("NOT_CONNECTED", "ASK bulunamadı: cihazda kurulu mu, manifestte <queries> var mı?")
        return bound
    }

    fun unbind() {
        main.removeCallbacksAndMessages(null)
        if (bound) {
            try {
                context.unbindService(connection)
            } catch (_: IllegalArgumentException) {
                // Zaten bırakılmış.
            }
        }
        bound = false
        service = null
        disconnected("Bağlantı kapatıldı")
    }

    /**
     * Mesaj gönderir; beklemeden döner, yanıtlar geri çağrıya gelir. Bağlı değilken ya da bağ koptuysa yanıt
     * hemen `ERROR NOT_CONNECTED` olur: istek ASK'ya ulaşmamıştır.
     */
    fun send(message: JSONObject, onEvent: (JSONObject) -> Unit = {}, onReply: (JSONObject) -> Unit) {
        val id = UUID.randomUUID().toString().replace("-", "")
        val remote = service
        if (remote == null) {
            onReply(error("NOT_CONNECTED", "ASK'ya bağlı değil", id))
            return
        }
        waiting[id] = onEvent to onReply
        try {
            remote.send(message.put("MessageId", id).toString(), callback)
        } catch (failure: RemoteException) {
            // DeadObjectException dahil: istek ASK'ya ulaşmadı.
            waiting.remove(id)
            onReply(error("NOT_CONNECTED", "ASK'ya ulaşılamadı: ${failure.javaClass.simpleName}", id))
        }
    }

    /** Satış: Reference sizin fiş no'nuzdur ve tekrar denemede DEĞİŞMEZ. Tutar kuruş. */
    fun sale(reference: String, amountKurus: Long, onStage: (String) -> Unit, onResult: (JSONObject) -> Unit) = send(
        JSONObject().put("Type", "SALE").put("Reference", reference).put("Amount", amountKurus).put("CurrencyCode", "949"),
        onEvent = { event -> onStage(event.optString("Status")) },   // PRESENT_CARD, ONLINE...
        onReply = onResult,                                           // RESULT { Status, AuthCode, Pos {...} } ya da ERROR (INTERNAL_ERROR'da sonucu result() ile sorun)
    )

    /**
     * Kesilen ödemenin sonucunu sorar (Wait saniye kadar bekler). Ödeme `DISCONNECTED` ile bittiyse yeniden
     * bağlanınca bunu aynı Reference ile çağırın.
     */
    fun result(reference: String, waitSeconds: Int = 30, onResult: (JSONObject) -> Unit) = send(
        JSONObject().put("Type", "RESULT").put("Reference", reference).put("Wait", waitSeconds),
        onReply = onResult,
    )

    private fun hello() {
        ready = false
        // İlk mesaj HELLO: lisansı kanıtlar. Yanıt HELLO_OK { DeviceSerial, Operations } ya da ERROR.
        send(
            JSONObject().put("Type", "HELLO").put("ProtocolVersion", PROTOCOL_VERSION)
                .put("ClientId", clientId).put("LicenseKey", licenseKey),
        ) { reply ->
            main.post {
                if (reply.optString("Type") == "HELLO_OK") {
                    ready = true
                    retryDelay = FIRST_RETRY_MILLIS
                    onReady(reply)
                    return@post
                }
                val code = reply.optString("Code")
                onUnavailable(code, reply.optString("Message"))
                // Geçici durumlar yeniden denenir; lisans ve imza reddi TSM'de düzelmeden geçmez.
                if (code in RETRYABLE) retryHello()
            }
        }
    }

    private fun retryHello() {
        main.postDelayed({ if (service != null && !ready) hello() }, retryDelay)
        retryDelay = (retryDelay * 2).coerceAtMost(MAX_RETRY_MILLIS)
    }

    /** ASK oturumu kapattı ama bağ duruyor: yeniden HELLO. */
    private fun sessionLost(code: String, message: String) {
        if (!ready) return
        ready = false
        onUnavailable(code, message)
        if (service != null) hello()
    }

    /** Bağ koptu: bekleyen her iş biter. Ödemeyse sonucu yeniden bağlanınca RESULT ile sorun. */
    private fun disconnected(reason: String) {
        ready = false
        val pending = waiting.keys.toList()
        pending.forEach { id -> waiting.remove(id)?.second?.invoke(error("DISCONNECTED", reason, id)) }
        main.post { onUnavailable("DISCONNECTED", reason) }
    }

    private fun error(code: String, message: String, id: String) =
        JSONObject().put("Type", "ERROR").put("MessageId", id).put("Code", code).put("Message", message)

    private companion object {
        const val ACTION = "com.payera.ask.channel.SALE_LAYER"
        const val PACKAGE = "com.payera.ask"
        const val PROTOCOL_VERSION = 2
        const val FIRST_RETRY_MILLIS = 2_000L
        const val MAX_RETRY_MILLIS = 30_000L

        /** ASK açılıyor, meşgul ya da kanal açılış sırasında henüz kurulmadı: kısa süre sonra geçer. */
        val RETRYABLE = setOf("DEVICE_UNAVAILABLE", "DEVICE_BUSY", "CHANNEL_DISABLED")
    }
}
