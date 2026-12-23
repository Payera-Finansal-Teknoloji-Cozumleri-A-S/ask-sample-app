// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Payera.Ask.Client.Transport;

namespace Payera.Ask.Client.Protocol;

/// <summary>
/// Tek bir soket bağlantısı. İstekleri gönderir, gelen yanıtları <c>MessageId</c> ile bekleyen isteğe teslim eder.
/// </summary>
/// <remarks>
/// <para>Okuma ayrı bir döngüde sürekli yapılır; böylece bir ödeme beklerken PING ya da STATUS da gönderilebilir.</para>
/// <para>Bağlantı koptuğunda bekleyen her istek <see cref="AskConnectionException"/> ile biter. Bağlantı tek kullanımlıktır;
/// yeniden bağlanmak yeni bir örnek demektir.</para>
/// </remarks>
internal sealed class AskConnection : IAsyncDisposable
{
    private const string MaskedSecret = "***";

    private readonly Stream _stream;
    private readonly AskClientOptions _options;
    private readonly Action<WireMessage> _log;
    private readonly Action<AskConnection> _onClosed;
    private readonly ConcurrentDictionary<string, PendingRequest> _pending = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Task _readLoop;
    private Task _heartbeat = Task.CompletedTask;
    private int _closed;

    public AskConnection(Stream stream, AskClientOptions options, Action<WireMessage> log, Action<AskConnection> onClosed)
    {
        _stream = stream;
        _options = options;
        _log = log;
        _onClosed = onClosed;
        _readLoop = Task.Run(ReadLoopAsync);
    }

    public bool IsClosed => Volatile.Read(ref _closed) == 1;

    /// <summary>Bağlantının neden kapandığı; açıkken null.</summary>
    public AskConnectionException? CloseReason { get; private set; }

    /// <summary>Cihaz bağlantıyı kendisi kapattığında verilen açıklama.</summary>
    internal const string RemoteClosedMessage =
        "Cihaz bağlantıyı kapattı. Olası nedenler: lisansı geçerli başka bir kasa ya da uygulama aynı kanaldan (Wi-Fi / USB " +
        "ya da Bluetooth) bağlandı ve bu bağlantının yerini aldı; TSM parametresi değişti ve kanal yeniden başladı; ASK " +
        "yeniden başladı ya da güncellendi; USB kablosu çıkarıldı ya da cihaz kapandı. Yeniden bağlanın.";

    /// <summary>
    /// İsteği gönderir ve yanıtını bekler. Aynı <c>MessageId</c> ile gelen <c>EVENT</c> mesajları <paramref name="onEvent"/>'e verilir.
    /// </summary>
    /// <exception cref="AskTimeoutException">Yanıt <paramref name="timeout"/> içinde gelmedi.</exception>
    /// <exception cref="AskConnectionException">Bağlantı kapalı ya da yanıt beklenirken koptu.</exception>
    public async Task<IncomingMessage> RequestAsync(
        OutgoingMessage message,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        Action<IncomingMessage>? onEvent = null)
    {
        var id = Guid.NewGuid().ToString("N");
        var pending = new PendingRequest(onEvent);
        _pending[id] = pending;
        try
        {
            await SendAsync(message with { MessageId = id }, cancellationToken).ConfigureAwait(false);
            return await pending.Response.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new AskTimeoutException($"Cihaz {message.Type} isteğine {timeout.TotalSeconds:0} sn içinde yanıt vermedi.");
        }
        finally
        {
            // Süre dolduktan sonra gelen geç yanıt sahipsiz kalır ve yok sayılır.
            _pending.TryRemove(id, out _);
        }
    }

    /// <summary>Bağlantıyı canlı tutmak için düzenli PING gönderimini başlatır.</summary>
    public void StartHeartbeat()
    {
        if (_options.HeartbeatInterval > TimeSpan.Zero)
        {
            _heartbeat = Task.Run(HeartbeatLoopAsync);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Close(cause: null);
        // Döngüler bağlantı kapanınca kendiliğinden biter; hataları zaten Close ile bildirildi.
#if NET8_0_OR_GREATER
        await Task.WhenAll(_readLoop, _heartbeat).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
#else
        try
        {
            await Task.WhenAll(_readLoop, _heartbeat).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Hatalar zaten Close ile bildirildi.
        }
#endif
    }

    private async Task SendAsync(OutgoingMessage message, CancellationToken cancellationToken)
    {
        if (IsClosed)
        {
            throw new AskConnectionException("Cihaz bağlantısı kapalı.");
        }

        var body = WireJson.Serialize(message);
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Tele yazmadan ÖNCE günlüğe alınır: yanıt, isteğinden önce günlüğe düşmesin.
            // Lisans anahtarı günlüğe asla açık yazılmaz.
            var logged = message is HelloMessage hello
                ? WireJson.Serialize(hello with { LicenseKey = MaskedSecret })
                : body;
            _log(new WireMessage(WireDirection.Sent, Encoding.UTF8.GetString(logged), DateTimeOffset.Now));

            // Çağıranın iptali yazmayı yarıda kesmez: yarım çerçeve akışı bozar. Yalnızca bağlantı kapanınca kesilir.
            await FrameCodec.WriteAsync(_stream, body, _lifetime.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException)
        {
            Close(error);
            throw new AskConnectionException("Mesaj cihaza gönderilemedi; bağlantı kopmuş.", error);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task ReadLoopAsync()
    {
        Exception? failure = null;
        var remoteClosed = false;
        try
        {
            while (await FrameCodec.ReadAsync(_stream, _lifetime.Token).ConfigureAwait(false) is { } frame)
            {
                _log(new WireMessage(WireDirection.Received, Encoding.UTF8.GetString(frame), DateTimeOffset.Now));
                Dispatch(frame);
            }
            // Akış bitti: cihaz bağlantıyı kendisi kapattı (başka istemci bağlandı, ASK yeniden başladı...).
            remoteClosed = !_lifetime.IsCancellationRequested;
        }
        catch (Exception error) when (!_lifetime.IsCancellationRequested)
        {
            failure = error;
            // Karşı tarafın sıfırladığı bağlantı da cihazın kapatmasıdır (ASK eski istemciyi böyle bırakabilir).
            remoteClosed = (error as SocketException ?? error.InnerException as SocketException)?.SocketErrorCode
                is SocketError.ConnectionReset or SocketError.ConnectionAborted;
        }
        catch
        {
            // Bağlantıyı biz kapattık; beklenen durum.
        }
        finally
        {
            Close(failure, remoteClosed);
        }
    }

    private void Dispatch(byte[] frame)
    {
        IncomingMessage message;
        try
        {
            message = WireJson.Deserialize(frame);
        }
        catch (JsonException error)
        {
            // Okunamayan yanıt bir isteğe aitse o istek süresini doldurmadan hatayla biter.
            if (TryReadMessageId(frame) is { } id && _pending.TryGetValue(id, out var waiting))
            {
                waiting.Fail(new AskProtocolException(
                    "Cihazın yanıtı okunamadı. ASK ile kütüphane sürümü uyumsuz olabilir; Mesaj trafiğine bakın.", error));
            }
            return;
        }

        // MessageId'siz mesaj (ör. bozuk isteğe dönen ERROR) hiçbir isteğe bağlanamaz; günlükte kalır.
        if (message.MessageId is null || !_pending.TryGetValue(message.MessageId, out var pending))
        {
            return;
        }

        if (message.Type == MessageTypes.Event)
        {
            try
            {
                pending.OnEvent?.Invoke(message);
            }
            catch (Exception)
            {
                // Uygulamanın ilerleme işleyicisindeki bir hata okuma döngüsünü, dolayısıyla ödemeyi koparmamalı.
            }
        }
        else
        {
            pending.Complete(message);
        }
    }

    /// <summary>Bozuk bir yanıttan yalnızca MessageId'yi okumayı dener.</summary>
    private static string? TryReadMessageId(byte[] frame)
    {
        try
        {
            using var document = JsonDocument.Parse(frame);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("MessageId", out var id)
                && id.ValueKind == JsonValueKind.String
                ? id.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task HeartbeatLoopAsync()
    {
#if NET8_0_OR_GREATER
        using var timer = new PeriodicTimer(_options.HeartbeatInterval);
#endif
        try
        {
#if NET8_0_OR_GREATER
            while (await timer.WaitForNextTickAsync(_lifetime.Token).ConfigureAwait(false))
#else
            while (true)
#endif
            {
#if !NET8_0_OR_GREATER
                await Task.Delay(_options.HeartbeatInterval, _lifetime.Token).ConfigureAwait(false);
#endif
                await RequestAsync(new SimpleMessage(MessageTypes.Ping), _options.RequestTimeout, _lifetime.Token)
                    .ConfigureAwait(false);
            }
        }
        catch (AskTimeoutException error)
        {
            // PING'e yanıt yoksa hat ölüdür (kablo çekildi, Wi-Fi düştü). Erken fark edip kapatıyoruz.
            Close(error);
        }
        catch (Exception error) when (error is OperationCanceledException or AskConnectionException)
        {
            // Bağlantı zaten kapanıyor.
        }
    }

    /// <summary>Bağlantıyı bir kez kapatır ve bekleyen bütün istekleri hatayla bitirir.</summary>
    private void Close(Exception? cause, bool remoteClosed = false)
    {
        if (Interlocked.Exchange(ref _closed, 1) == 1)
        {
            return;
        }

        _lifetime.Cancel();
        _stream.Dispose();

        var error = new AskConnectionException(
            remoteClosed ? RemoteClosedMessage
            : cause is null ? "Cihaz bağlantısı kapandı."
            : $"Cihaz bağlantısı koptu: {cause.Message}",
            cause);
        CloseReason = error;
        foreach (var pending in _pending.Values)
        {
            pending.Fail(error);
        }

        _onClosed(this);
    }

    /// <summary>Yanıtı beklenen bir istek.</summary>
    private sealed class PendingRequest(Action<IncomingMessage>? onEvent)
    {
        // RunContinuationsAsynchronously: bekleyen kod okuma döngüsünü bloklamasın.
        private readonly TaskCompletionSource<IncomingMessage> _response =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Action<IncomingMessage>? OnEvent { get; } = onEvent;

        public Task<IncomingMessage> Response => _response.Task;

        public void Complete(IncomingMessage message) => _response.TrySetResult(message);

        public void Fail(Exception error) => _response.TrySetException(error);
    }
}
