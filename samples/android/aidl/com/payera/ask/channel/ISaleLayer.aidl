package com.payera.ask.channel;

import com.payera.ask.channel.ISaleLayerCallback;

/**
 * Cihazdaki bir satış uygulamasının Ara Satış Katmanı'na bağlandığı arayüz.
 * Servis eylemi: com.payera.ask.channel.SALE_LAYER, paket: com.payera.ask.
 *
 * Mesajlar soket kanalındakiyle aynı JSON'dur: önce HELLO, sonra SALE, VOID, REFUND, PRE_AUTH_CANCEL, RESULT, STATUS,
 * PING ve lisansın açtığı öteki mesajlar. Hangi işlemin açık olduğunu HELLO_OK.Operations bildirir; ödeme işlemleri
 * TechPOS'un 18 işlem türüdür (ön provizyon iptali PRE_AUTH_VOID ve RRN ile iade REFUND_WITH_RRN ayrı izindir, mesajları
 * VOID ve REFUND'dur). TechPOS'un henüz istemeye açmadığı işlemler NOT_SUPPORTED alır. Arayüz değişmedi.
 * Oturum, verilen geri çağrı nesnesine bağlıdır: aynı nesneyle gönderilen mesajlar aynı oturuma aittir.
 *
 * Yeni yöntemler yalnızca sona eklenir; var olan yöntemin sırası ve imzası değişmez.
 */
interface ISaleLayer {
    /** Mesaj protokolünün sürümü. */
    int getProtocolVersion();

    /** Bir mesaj gönderir. Çağrı beklemeden döner; yanıtlar geri çağrıya gelir. */
    void send(String message, ISaleLayerCallback callback);
}
