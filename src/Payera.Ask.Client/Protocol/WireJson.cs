// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace Payera.Ask.Client.Protocol;

/// <summary>
/// JSON kodlaması. Kaynak üretici (source generator) kullanılır: yansıma (reflection) yoktur,
/// AOT ve kırpma (trimming) ile uyumludur.
/// </summary>
internal static class WireJson
{
    private static readonly WireJsonContext Context = new(new JsonSerializerOptions
    {
        // Boş alanlar gönderilmez; cihaz eksik alanı varsayılan değeriyle okur.
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        // Türkçe karakterler ş gibi kaçışlanmasın; günlükte okunur kalsın.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    });

    public static byte[] Serialize(OutgoingMessage message) =>
        JsonSerializer.SerializeToUtf8Bytes(message, message.GetType(), Context);

    /// <exception cref="JsonException">Gövde geçerli bir JSON nesnesi değil.</exception>
    public static IncomingMessage Deserialize(ReadOnlySpan<byte> utf8Json) =>
        JsonSerializer.Deserialize(utf8Json, Context.IncomingMessage)
        ?? throw new JsonException("Mesaj boş (null).");
}

[JsonSerializable(typeof(HelloMessage))]
[JsonSerializable(typeof(PaymentMessage))]
[JsonSerializable(typeof(ResultQueryMessage))]
[JsonSerializable(typeof(SimpleMessage))]
[JsonSerializable(typeof(EndOfDayMessage))]
[JsonSerializable(typeof(PrintReceiptMessage))]
[JsonSerializable(typeof(CheckTransactionMessage))]
[JsonSerializable(typeof(IncomingMessage))]
internal sealed partial class WireJsonContext : JsonSerializerContext;
