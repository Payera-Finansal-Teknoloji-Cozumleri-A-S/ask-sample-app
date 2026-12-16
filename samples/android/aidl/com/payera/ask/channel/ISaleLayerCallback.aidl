package com.payera.ask.channel;

/** Ara Satış Katmanı'ndan çağıran uygulamaya dönen mesajlar: ara olaylar, sonuçlar ve hatalar. */
oneway interface ISaleLayerCallback {
    /** Tek bir JSON mesajı. Biçim soket kanalındakiyle aynıdır. */
    void onMessage(String message);
}
