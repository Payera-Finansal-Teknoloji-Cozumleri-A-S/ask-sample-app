// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace Payera.Ask.Client.Transport;

/// <summary>
/// ASK'nın yerel REST kanalı (HTTP/1.1): <c>POST /v1/messages</c>, lisans başlıkta. Bağlantı tutamayan ortamlar
/// (web sunucusu, betik, başka dil) için. Varsayılan port <see cref="DefaultPort"/>.
/// </summary>
/// <remarks>
/// <para>
/// REST'te her istek ayrı bir oturumdur. Bu sınıf onu <see cref="AskClient"/>'ın beklediği akışa çevirir: giden her
/// mesaj bir HTTP isteği olur, yanıttaki ara olaylar ve son yanıt sırayla geri okunur. Bu yüzden istemci kodu soket
/// kanalındakiyle aynıdır. Kendi kodunuzla doğrudan HTTP de kullanabilirsiniz (bkz. docs/PROTOKOL.md).
/// </para>
/// <para>
/// Farklar: ara olaylar (<c>EVENT</c>) canlı gelmez, son yanıtla birlikte topluca gelir. Ödeme yanıtı en çok 15 dakika
/// beklenir; süre dolarsa ödeme cihazda sürer, sonucu <see cref="AskClient.GetResultAsync(string, CancellationToken)"/>
/// ile sorulur. Cihazda TSM parametresi <c>EnabledChannels</c> 6'yı içermeli; başka bilgisayardan bağlanmak için
/// <c>RestLanEnabled</c> açık olmalı.
/// </para>
/// </remarks>
/// <param name="host">Cihazın IP adresi ya da ağ adı.</param>
/// <param name="port">REST kanalının portu (TSM parametresi <c>RestPort</c>).</param>
public sealed class RestTransport(string host, int port = RestTransport.DefaultPort) : IAskTransport
{
    /// <summary>ASK'nın varsayılan REST portu.</summary>
    public const int DefaultPort = 9200;

    /// <summary>ASK'nın son yanıtı en çok bu kadar beklettiği süre; HTTP isteği bundan biraz uzun bekler.</summary>
    internal static readonly TimeSpan ReplyTimeout = TimeSpan.FromMinutes(16);

    /// <inheritdoc />
    public string Description => $"http://{host}:{port}";

    /// <inheritdoc />
    public async Task<Stream> OpenAsync(CancellationToken cancellationToken)
    {
        var baseUri = new Uri($"http://{host}:{port}/");
#if NET8_0_OR_GREATER
        var http = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10) })
#else
        var http = new HttpClient(new HttpClientHandler())
#endif
        {
            BaseAddress = baseUri,
            Timeout = ReplyTimeout,
        };

        // Kanal açık mı: sağlık adresi lisans istemez.
        try
        {
            using var health = await http.GetAsync("v1/health", cancellationToken).ConfigureAwait(false);
            if (health.StatusCode != HttpStatusCode.OK)
            {
                throw new AskConnectionException(health.StatusCode switch
                {
                    HttpStatusCode.Forbidden => $"{Description}: cihaz isteği reddetti (HTTP 403). Adres olarak cihazın IP'sini " +
                        "ya da 127.0.0.1'i girin; ad kullanılamaz.",
                    HttpStatusCode.ServiceUnavailable => $"{Description}: REST kanalı meşgul (HTTP 503). Biraz sonra yeniden deneyin.",
                    _ => $"{Description}: REST kanalı beklenmeyen yanıt verdi (HTTP {(int)health.StatusCode}). Portun TSM " +
                        "RestPort ile aynı olduğunu kontrol edin.",
                });
            }
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            http.Dispose();
            throw new AskConnectionException(
                $"{Description} adresine bağlanılamadı. Cihazda REST kanalının açık (EnabledChannels 6) ve " +
                "başka bilgisayardan erişim için RestLanEnabled'ın açık olduğunu kontrol edin.",
                error);
        }
        catch
        {
            http.Dispose();
            throw;
        }

        return new ExchangeStream(http);
    }

    /// <summary>
    /// Yazılan çerçeveleri HTTP isteğine, yanıtları okunacak çerçevelere çeviren akış. Her istek kendi görevinde yürür:
    /// süren bir ödeme, durum sorgusunu bekletmez.
    /// </summary>
    private sealed class ExchangeStream(HttpClient http) : Stream
    {
        private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>();
        private readonly CancellationTokenSource _closing = new();
        private readonly MemoryStream _pending = new();
        private readonly object _gate = new();
        private ReadOnlyMemory<byte> _current = ReadOnlyMemory<byte>.Empty;
        private string _clientId = "";
        private string _licenseKey = "";

        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <summary>Okuma: sıradaki yanıt çerçevesinin baytları; akış kapanınca 0.</summary>
        private async ValueTask<int> ReadCoreAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            while (_current.IsEmpty)
            {
                if (!await _incoming.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    return 0; // Akış kapandı.
                }
                _incoming.Reader.TryRead(out var next);
                _current = next ?? ReadOnlyMemory<byte>.Empty;
            }
            var count = Math.Min(buffer.Length, _current.Length);
            _current.Slice(0, count).CopyTo(buffer);
            _current = _current.Slice(count);
            return count;
        }

        /// <summary>Yazma: tamamlanan her çerçeve bir HTTP isteği olarak gönderilir; beklemeden döner.</summary>
        private void WriteCore(ReadOnlyMemory<byte> buffer)
        {
            if (_closing.IsCancellationRequested)
            {
                throw new ObjectDisposedException(nameof(RestTransport));
            }
            List<byte[]> frames = [];
            lock (_gate)
            {
                var bytes = buffer.ToArray();
                _pending.Write(bytes, 0, bytes.Length);
                // Tamamlanan her çerçeve bir istektir.
                while (TryTakeFrame(out var body))
                {
                    frames.Add(body);
                }
            }
            foreach (var body in frames)
            {
                _ = ExchangeAsync(body);
            }
        }

        private bool TryTakeFrame(out byte[] body)
        {
            body = [];
            var data = _pending.GetBuffer().AsSpan(0, (int)_pending.Length);
            if (data.Length < 4)
            {
                return false;
            }
            var length = BinaryPrimitives.ReadInt32BigEndian(data);
            if (data.Length < 4 + length)
            {
                return false;
            }
            body = data.Slice(4, length).ToArray();
            var rest = data.Slice(4 + length).ToArray();
            _pending.SetLength(0);
            _pending.Write(rest, 0, rest.Length);
            return true;
        }

        /// <summary>Tek mesajın HTTP alışverişi; yanıt çerçeveleri sıraya girer.</summary>
        private async Task ExchangeAsync(byte[] body)
        {
            var message = JsonNode.Parse(body) as JsonObject;
            var id = message?["MessageId"]?.GetValue<string>();
            if (message?["Type"]?.GetValue<string>() == "HELLO")
            {
                // REST'te lisans her istekte başlıkla gider; HELLO'daki kimlik sonraki isteklerde kullanılır.
                _clientId = message["ClientId"]?.GetValue<string>() ?? "";
                _licenseKey = message["LicenseKey"]?.GetValue<string>() ?? "";
            }

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "v1/messages")
                {
                    Content = new ByteArrayContent(body) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" } } },
                };
                request.Headers.Add("X-Client-Id", _clientId);
                request.Headers.Add("X-License-Key", _licenseKey);
                using var response = await http.SendAsync(request, _closing.Token).ConfigureAwait(false);
#if NET8_0_OR_GREATER
                var text = await response.Content.ReadAsStringAsync(_closing.Token).ConfigureAwait(false);
#else
                var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
#endif
                foreach (var frame in Replies(response.StatusCode, text, id))
                {
                    _incoming.Writer.TryWrite(Frame(frame));
                }
            }
            catch (OperationCanceledException) when (_closing.IsCancellationRequested)
            {
                // Akış kapanıyor.
            }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
            {
                // Cihaza ulaşılamıyor: soket kanalındaki kopmaya denk düşer, istemci yeniden bağlanır.
                _incoming.Writer.TryComplete(new IOException($"REST isteği başarısız: {error.Message}", error));
            }
        }

        /// <summary>
        /// 200 / 401: <c>{"Reply": {...}, "Events": [...]}</c>, önce olaylar sonra yanıt. Diğer durumlar
        /// <c>{"Code","Message"}</c>; istemci için <c>ERROR</c> mesajına çevrilir.
        /// </summary>
        private static IEnumerable<string> Replies(HttpStatusCode status, string text, string? id)
        {
            JsonObject? body = null;
            try
            {
                body = JsonNode.Parse(text) as JsonObject;
            }
            catch (System.Text.Json.JsonException)
            {
                // Aşağıda genel hataya düşer.
            }

            if (body?["Reply"] is JsonObject reply)
            {
                if (body["Events"] is JsonArray events)
                {
                    foreach (var item in events.OfType<JsonObject>())
                    {
                        yield return item.ToJsonString();
                    }
                }
                // Lisans reddinde (401) yanıt, ASK'nın örtük HELLO'sunun hatasıdır ve kendi kimliğini ("hello") taşır;
                // istemci yanıtı isteğiyle eşleştirebilsin diye isteğin kimliği yazılır.
                reply["MessageId"] = id;
                yield return reply.ToJsonString();
                yield break;
            }

            var error = new JsonObject
            {
                ["Type"] = "ERROR",
                ["MessageId"] = id,
                // HTTP katmanının 404'ü ("bilinmeyen adres") ASK'nın NOT_FOUND'u (bu referansla işlem yok) ile karışmasın.
                ["Code"] = status == HttpStatusCode.NotFound ? "HTTP_404" : body?["Code"]?.GetValue<string>() ?? $"HTTP_{(int)status}",
                ["Message"] = body?["Message"]?.GetValue<string>() ?? $"REST kanalı HTTP {(int)status} döndü",
            };
            yield return error.ToJsonString();
        }

        private static byte[] Frame(string json)
        {
            var body = Encoding.UTF8.GetBytes(json);
            var frame = new byte[4 + body.Length];
            BinaryPrimitives.WriteInt32BigEndian(frame, body.Length);
            body.CopyTo(frame, 4);
            return frame;
        }

        public override void Write(byte[] buffer, int offset, int count) => WriteCore(buffer.AsMemory(offset, count));
        public override int Read(byte[] buffer, int offset, int count) => ReadCoreAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            WriteCore(buffer.AsMemory(offset, count));
            return Task.CompletedTask;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadCoreAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

#if NET8_0_OR_GREATER
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            WriteCore(buffer);
            return ValueTask.CompletedTask;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ReadCoreAsync(buffer, cancellationToken);
#endif

        public override void Flush() { }
        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_closing.IsCancellationRequested)
            {
                // Yürüyen ödeme cihazda sürer; yalnızca bekleme bırakılır.
                _closing.Cancel();
                _incoming.Writer.TryComplete();
                http.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
