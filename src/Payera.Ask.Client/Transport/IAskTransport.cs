// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

namespace Payera.Ask.Client.Transport;

/// <summary>
/// Cihaza giden fiziksel yol. ASK protokolü yalnızca çift yönlü bir bayt akışı ister;
/// bu akışın Wi-Fi, LAN, USB kablo, Bluetooth ya da HTTP üzerinden gelmesi protokolü değiştirmez.
/// </summary>
/// <remarks>
/// Hazır olanlar: <see cref="TcpTransport"/> (Wi-Fi / Ethernet), <see cref="AdbUsbTransport"/> (USB kablo),
/// <see cref="BluetoothTransport"/> (Bluetooth SPP) ve <see cref="RestTransport"/> (yerel REST). Cihazda hangi kanalın
/// açık olduğuna TSM'nin <c>EnabledChannels</c> parametresi karar verir. Yeni bir yol eklemek için bu arayüzü uygulamak
/// yeterlidir.
/// </remarks>
public interface IAskTransport
{
    /// <summary>Ekranda ve hata mesajlarında gösterilen kısa tanım. Örnek: <c>192.168.1.50:9000</c>.</summary>
    string Description { get; }

    /// <summary>
    /// Cihaza bağlanır ve okunup yazılabilen bir akış döner. Akışın sahibi çağırandır; kapatınca bağlantı kapanır.
    /// </summary>
    /// <exception cref="AskConnectionException">Bağlantı kurulamadı.</exception>
    Task<Stream> OpenAsync(CancellationToken cancellationToken);
}
