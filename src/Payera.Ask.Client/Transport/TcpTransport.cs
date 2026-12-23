// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Net.Sockets;

namespace Payera.Ask.Client.Transport;

/// <summary>
/// Wi-Fi ya da kablolu yerel ağ (LAN) üzerinden TCP bağlantısı.
/// </summary>
/// <remarks>
/// Cihazın ASK'yı yerel ağa açmış olması gerekir (TSM parametresi: <c>SocketLanEnabled = true</c>).
/// Kapalıysa ASK yalnızca cihazın kendisinden bağlantı kabul eder; o durumda <see cref="AdbUsbTransport"/> kullanın.
/// </remarks>
/// <param name="host">Cihazın IP adresi ya da ağ adı. Örnek: <c>192.168.1.50</c>.</param>
/// <param name="port">ASK'nın dinlediği port. Varsayılan <see cref="DefaultPort"/>.</param>
public sealed class TcpTransport(string host, int port = TcpTransport.DefaultPort) : IAskTransport
{
    /// <summary>ASK'nın varsayılan soket portu.</summary>
    public const int DefaultPort = 9000;

    /// <inheritdoc />
    public string Description => $"{host}:{port}";

    /// <inheritdoc />
    public async Task<Stream> OpenAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new AskConnectionException("Cihazın IP adresi girilmedi.");
        }
        if (port is < 1 or > 65535)
        {
            throw new AskConnectionException($"Port {port} geçersiz: 1 ile 65535 arasında olmalı (ASK varsayılanı {DefaultPort}).");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp)
        {
            // Küçük JSON mesajları beklemeden gitsin.
            NoDelay = true,
        };
        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);

        try
        {
#if NET8_0_OR_GREATER
            await socket.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
#else
            // Eski çerçevede bağlanma iptal edilemez: iptal gelince soket kapatılır.
            using (cancellationToken.Register(socket.Dispose))
            {
                try
                {
                    await socket.ConnectAsync(host, port).ConfigureAwait(false);
                }
                catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
            }
#endif
        }
        catch (SocketException error)
        {
            socket.Dispose();
            throw new AskConnectionException(Explain(error.SocketErrorCode), error);
        }
        catch
        {
            socket.Dispose();
            throw;
        }

        // ownsSocket: akış kapanınca soket de kapanır.
        return new NetworkStream(socket, ownsSocket: true);
    }

    /// <summary>
    /// Bağlanamamanın nedenini ayırır: cihaza ulaşıldı ama port kapalı (çoğunlukla ASK yerel ağa kapalı) ile cihaza hiç
    /// ulaşılamadı (farklı ağ, yanlış IP) farklı çözümler ister.
    /// </summary>
    private string Explain(SocketError code) => code switch
    {
        SocketError.ConnectionRefused =>
            $"{Description}: cihaz yanıt verdi ama {port} portu bağlantı kabul etmiyor. Olası nedenler: port yanlış (ASK'nın " +
            $"portu TSM'deki SocketPort'tur, varsayılan {DefaultPort}); ASK yerel ağa kapalı (TSM'de SocketLanEnabled kapalıyken " +
            "ASK yalnızca cihazın kendisinden ve USB kablodan bağlantı kabul eder); soket kanalı kapalı (EnabledChannels'ta 2 " +
            "yok) ya da ASK çalışmıyor. Yerel ağ kapalıyken USB kablo ile bağlanabilirsiniz.",
        SocketError.TimedOut or SocketError.HostUnreachable or SocketError.NetworkUnreachable or SocketError.HostDown =>
            $"{Description} adresine ulaşılamadı ({code}). IP adresini ve bilgisayarla cihazın aynı ağda olduğunu kontrol edin.",
        SocketError.HostNotFound or SocketError.NoData =>
            $"{host} adı çözülemedi. Cihazın IP adresini girin.",
        _ => $"{Description} adresine bağlanılamadı ({code}). Cihazın açık, aynı ağda ve ASK'nın yerel ağa açık olduğunu kontrol edin.",
    };
}
