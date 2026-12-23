// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Text;
using Payera.Ask.Client.Transport;

namespace Payera.Ask.Client.Tests;

public sealed class FrameCodecTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Header_is_four_byte_big_endian_length()
    {
        using var stream = new MemoryStream();
        await FrameCodec.WriteAsync(stream, Encoding.UTF8.GetBytes("""{"Type":"PING"}"""), Token);

        var bytes = stream.ToArray();
        Assert.Equal(new byte[] { 0, 0, 0, 15 }, bytes[..4]);
        Assert.Equal("""{"Type":"PING"}""", Encoding.UTF8.GetString(bytes[4..]));
    }

    [Fact]
    public async Task Frames_round_trip_in_order()
    {
        using var stream = new MemoryStream();
        await FrameCodec.WriteAsync(stream, "birinci"u8.ToArray(), Token);
        await FrameCodec.WriteAsync(stream, "ikinci şçğ"u8.ToArray(), Token);
        stream.Position = 0;

        Assert.Equal("birinci", Encoding.UTF8.GetString((await FrameCodec.ReadAsync(stream, Token))!));
        Assert.Equal("ikinci şçğ", Encoding.UTF8.GetString((await FrameCodec.ReadAsync(stream, Token))!));
        Assert.Null(await FrameCodec.ReadAsync(stream, Token));
    }

    [Fact]
    public async Task Connection_cut_inside_a_frame_is_an_error()
    {
        using var stream = new MemoryStream([0, 0, 0, 10, (byte)'{']);
        await Assert.ThrowsAsync<EndOfStreamException>(async () => await FrameCodec.ReadAsync(stream, Token));
    }

    [Fact]
    public async Task Oversized_length_is_rejected()
    {
        using var stream = new MemoryStream([0x7F, 0xFF, 0xFF, 0xFF]);
        await Assert.ThrowsAsync<InvalidDataException>(async () => await FrameCodec.ReadAsync(stream, Token));
    }

    [Fact]
    public async Task Oversized_body_is_not_sent()
    {
        using var stream = new MemoryStream();
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await FrameCodec.WriteAsync(stream, new byte[FrameCodec.MaxFrameBytes + 1], Token));
        Assert.Equal(0, stream.Length);
    }
}
