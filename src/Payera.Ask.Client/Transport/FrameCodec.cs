// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Buffers.Binary;

namespace Payera.Ask.Client.Transport;

/// <summary>
/// ASK soketinin tel biçimi: her mesaj bir çerçevedir.
/// <code>
/// [ 4 bayt uzunluk, big-endian ][ UTF-8 JSON gövde ]
///   00 00 00 11                   {"Type":"PING"}...
/// </code>
/// TCP bir akıştır, mesaj sınırı tanımaz; uzunluk ön eki mesajların nerede bittiğini söyler.
/// </summary>
internal static class FrameCodec
{
    /// <summary>ASK'nın kabul ettiği en büyük gövde. Büyüğünü gönderen bağlantı cihaz tarafından kapatılır.</summary>
    public const int MaxFrameBytes = 64 * 1024;

    private const int HeaderBytes = 4;

    /// <summary>Bir çerçeve yazar. Başlık ve gövde tek seferde gönderilir.</summary>
    public static async ValueTask WriteAsync(Stream stream, ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        if (body.Length > MaxFrameBytes)
        {
            throw new InvalidOperationException($"Mesaj çok büyük: {body.Length} bayt (sınır {MaxFrameBytes}).");
        }

        var frame = new byte[HeaderBytes + body.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame, body.Length);
        body.CopyTo(frame.AsMemory(HeaderBytes));

        await stream.WriteAsync(frame, 0, frame.Length, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Bir çerçeve okur. Karşı taraf bağlantıyı iki çerçeve arasında kapattıysa <c>null</c> döner.
    /// </summary>
    /// <exception cref="EndOfStreamException">Bağlantı çerçevenin ortasında kesildi.</exception>
    /// <exception cref="InvalidDataException">Uzunluk alanı geçersiz.</exception>
    public static async ValueTask<byte[]?> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[HeaderBytes];
        var read = await ReadFullyAsync(stream, header, cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            return null;
        }
        if (read < HeaderBytes)
        {
            throw new EndOfStreamException("Bağlantı çerçeve başlığının ortasında kesildi.");
        }

        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length is < 0 or > MaxFrameBytes)
        {
            throw new InvalidDataException($"Geçersiz çerçeve uzunluğu: {length}.");
        }

        var body = new byte[length];
        if (await ReadFullyAsync(stream, body, cancellationToken).ConfigureAwait(false) < length)
        {
            throw new EndOfStreamException("Bağlantı çerçevenin ortasında kesildi.");
        }
        return body;
    }

    /// <summary>
    /// Arabelleği doldurana ya da bağlantı kapanana kadar okur; okunan bayt sayısını döner. Akıştan tek okuma
    /// istenenden az dönebilir (TCP, Bluetooth): her dilde bu döngü gerekir.
    /// </summary>
    private static async Task<int> ReadFullyAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer, total, buffer.Length - total, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }
            total += read;
        }
        return total;
    }
}
