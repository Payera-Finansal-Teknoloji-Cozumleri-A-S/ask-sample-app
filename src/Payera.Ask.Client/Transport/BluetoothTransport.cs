// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.IO.Ports;

namespace Payera.Ask.Client.Transport;

/// <summary>
/// Bluetooth seri port profili (SPP) ile bağlantı. ASK cihazda RFCOMM sunucusu açar (SPP UUID
/// <c>00001101-0000-1000-8000-00805F9B34FB</c>); çerçeve ve mesajlar soket kanalındakiyle aynıdır.
/// </summary>
/// <remarks>
/// <para>
/// İşletim sistemi eşleşmiş SPP cihazına bir seri port açar; bu sınıf o portu kullanır:
/// Windows'ta "Bluetooth ayarları → Diğer Bluetooth seçenekleri → COM bağlantı noktaları" altındaki <b>Giden</b>
/// port (ör. <c>COM5</c>), macOS'ta <c>/dev/cu.&lt;cihaz adı&gt;</c>, Linux'ta <c>rfcomm bind</c> ile açılan
/// <c>/dev/rfcomm0</c>.
/// </para>
/// <para>
/// Önce cihazla bir kez eşleşin: Payera Launcher'lı cihazda servis menüsünden Android ayarlarına girip Bluetooth'ta
/// cihazı görünür yapın, bilgisayardan eşleşin. Cihazda TSM parametresi <c>EnabledChannels</c> 8'i içermeli. Kanal
/// başına tek istemci: lisansı geçerli yeni bir istemci bağlanınca öncekinin bağlantısı kapanır.
/// </para>
/// </remarks>
/// <param name="portName">Seri port adı: <c>COM5</c>, <c>/dev/cu.DAKT-50</c>...</param>
public sealed class BluetoothTransport(string portName) : IAskTransport
{
    /// <summary>ASK'nın Bluetooth hizmetinin SPP UUID'si.</summary>
    public const string SerialPortProfileUuid = "00001101-0000-1000-8000-00805F9B34FB";

    /// <summary>
    /// Bilgisayardaki seri portlar. Bluetooth SPP portları da buradadır; hangisinin cihaza ait olduğu işletim
    /// sisteminin Bluetooth ayarlarında görünür.
    /// </summary>
    public static IReadOnlyList<string> ListPorts() =>
        SerialPort.GetPortNames().Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();

    /// <inheritdoc />
    public string Description => $"Bluetooth {portName}";

    /// <inheritdoc />
    public async Task<Stream> OpenAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(portName))
        {
            throw new AskConnectionException("Bluetooth portu seçilmedi. Eşleşmiş cihazın seri portunu seçin.");
        }

        // Hız ve eşlik Bluetooth sanal portunda anlamsızdır; varsayılanlar yeterli. Okuma süresizdir: ASK mesaj
        // göndermediği sürece beklenir, kopma portun kapanmasıyla anlaşılır.
        var port = new SerialPort(portName.Trim())
        {
            ReadTimeout = SerialPort.InfiniteTimeout,
            WriteTimeout = (int)TimeSpan.FromSeconds(15).TotalMilliseconds,
            Handshake = Handshake.None,
            DtrEnable = true,
            RtsEnable = true,
        };

        try
        {
            // Açılış, cihazla RFCOMM bağlantısının kurulmasını bekler (birkaç saniye sürebilir).
            await Task.Run(port.Open, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            port.Dispose();
            throw new AskConnectionException(
                $"{Description} açılamadı: {error.Message} Cihazın eşleşmiş, yakında ve açık olduğunu, ASK'da Bluetooth " +
                "kanalının açık (EnabledChannels 8) olduğunu ve portu başka bir programın kullanmadığını kontrol edin.",
                error);
        }
        catch
        {
            port.Dispose();
            throw;
        }

        return new PortStream(port);
    }

    /// <summary>Portun akışı; akış kapanınca port da kapanır.</summary>
    private sealed class PortStream(SerialPort port) : Stream
    {
        private readonly Stream _inner = port.BaseStream;

        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
#if NET8_0_OR_GREATER
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => _inner.ReadAsync(buffer, cancellationToken);
#endif
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);
#if NET8_0_OR_GREATER
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => _inner.WriteAsync(buffer, cancellationToken);
#endif
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => _inner.WriteAsync(buffer, offset, count, cancellationToken);
        public override void Flush() => _inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                // Port kapanınca bekleyen okuma da biter.
                port.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
