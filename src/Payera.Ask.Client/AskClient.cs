// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using Payera.Ask.Client.Protocol;
using Payera.Ask.Client.Transport;

namespace Payera.Ask.Client;

/// <summary>
/// Payera Ara Satış Katmanı (ASK) istemcisi. Uygulamanızın cihazla konuştuğu tek sınıf.
/// </summary>
/// <example>
/// <code>
/// await using var client = new AskClient(
///     new TcpTransport("192.168.1.50"),                 // ya da: new AdbUsbTransport()
///     new AskCredentials("acme-pos", "lisans-anahtari"));
///
/// await client.ConnectAsync();
///
/// var result = await client.SaleAsync(
///     new SaleRequest("FIS-000123", Money.FromLira(125.50m)),
///     new Progress&lt;PaymentStage&gt;(stage =&gt; Console.WriteLine(stage)));
///
/// if (result.IsApproved) Console.WriteLine($"Onay kodu: {result.AuthCode}");
/// </code>
/// </example>
/// <remarks>
/// <para><b>İş parçacığı güvenliği:</b> Bütün metotlar herhangi bir iş parçacığından çağrılabilir.
/// Olaylar (<see cref="StateChanged"/>, <see cref="MessageLogged"/>) arka plan iş parçacığında tetiklenir;
/// arayüzü güncellerken arayüz iş parçacığına geçin.</para>
/// <para><b>Tek ödeme kuralı:</b> Cihaz aynı anda tek ödeme yürütür. Ödeme sürerken
/// <see cref="GetStatusAsync"/> ve <see cref="PingAsync"/> çağrılabilir; ikinci ödeme <c>DEVICE_BUSY</c> alır.</para>
/// <para><b>Lisans her istekte denetlenir:</b> açık bağlantıdaki herhangi bir istek <c>LICENSE_INVALID</c>,
/// <c>LICENSE_EXPIRED</c> ya da <c>CHANNEL_DISABLED</c> ile reddedilebilir (<see cref="AskErrorCodes.IsLicenseProblem"/>).
/// Bağlantı kapanmaz; lisans TSM'de düzelince aynı bağlantı çalışmayı sürdürür.</para>
/// </remarks>
public sealed class AskClient : IAsyncDisposable
{
    /// <summary>Bu kütüphanenin konuştuğu protokol sürümü (ASK 0.2.x). <c>HELLO</c> ile gönderilir.</summary>
    public const int ProtocolVersion = 2;

    private readonly IAskTransport _transport;
    private readonly AskCredentials _credentials;
    private readonly AskClientOptions _options;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private AskConnection? _connection;
    private int _disposed;
    private volatile AskConnectionState _state;

    /// <param name="transport">
    /// Cihaza giden yol: <see cref="TcpTransport"/>, <see cref="AdbUsbTransport"/>, <see cref="BluetoothTransport"/> ya da
    /// <see cref="RestTransport"/>. Kopan bağlantı kendiliğinden yeniden kurulmaz: <see cref="ConnectAsync"/>'i yeniden
    /// çağırın; ödeme sırasında koptuysa <see cref="RecoverPaymentAsync"/> kendisi bağlanır.
    /// </param>
    /// <param name="credentials">Payera'nın verdiği istemci kimliği ve lisans anahtarı.</param>
    /// <param name="options">Süre ayarları. Boşsa varsayılanlar.</param>
    public AskClient(IAskTransport transport, AskCredentials credentials, AskClientOptions? options = null)
    {
        Guard.NotNull(transport, nameof(transport));
        Guard.NotNull(credentials, nameof(credentials));
        _transport = transport;
        _credentials = credentials;
        _options = options ?? new AskClientOptions();
    }

    /// <summary>Bağlantı durumu değişti. Arka plan iş parçacığında tetiklenir.</summary>
    public event EventHandler<AskConnectionState>? StateChanged;

    /// <summary>
    /// Ödeme sürerken cihazın gönderdiği her ara bildirim, açıklama metniyle birlikte (seçilen banka, terminal; bu
    /// kütüphanenin tanımadığı yeni aşamalar). Yalnızca aşama yetiyorsa ödeme çağrısının <c>progress</c>'i yeterlidir.
    /// Arka plan iş parçacığında tetiklenir: arayüze dokunmadan önce arayüz iş parçacığına geçin.
    /// </summary>
    public event EventHandler<PaymentUpdate>? PaymentUpdated;

    /// <summary>Bir mesaj gönderildi ya da alındı. Hata ayıklama ve destek günlüğü için. Arka plan iş parçacığında tetiklenir.</summary>
    public event EventHandler<WireMessage>? MessageLogged;

    /// <summary>Şu anki bağlantı durumu.</summary>
    public AskConnectionState State => _state;

    /// <summary>
    /// Bağlantı kendiliğinden koptuysa nedeni (cihaz kapattı, başka kasa bağlandı, PING yanıtsız kaldı); kasiyere
    /// gösterilebilir. <see cref="DisconnectAsync"/> ile kapatınca ve yeni bağlantıda null olur.
    /// </summary>
    public AskConnectionException? DisconnectReason { get; private set; }

    /// <summary>Bağlı cihazın bilgisi. Bağlı değilken <c>null</c>.</summary>
    public DeviceInfo? Device { get; private set; }

    /// <summary>Cihaza giden yolun tanımı. Örnek: <c>192.168.1.50:9000</c>.</summary>
    public string Endpoint => _transport.Description;

    /// <summary>Bağlantı süresinde kurulamadı: bağlantı yoluna göre olası neden ve çözüm.</summary>
    private string UnreachableHelp(string seconds) => _transport switch
    {
        AdbUsbTransport => $"USB bağlantısı {seconds} sn içinde kurulamadı ({Endpoint}). adb ilk açılışta birkaç saniye " +
            "sürebilir; yeniden deneyin. Sürerse kabloyu çıkarıp takın.",
        BluetoothTransport => $"{Endpoint} üzerinden cihaza {seconds} sn içinde ulaşılamadı. Cihazın açık ve yakında, " +
            "bilgisayarın Bluetooth'unun açık ve cihazla eşleşmiş olduğunu kontrol edin.",
        _ => $"{Endpoint} adresine {seconds} sn içinde ulaşılamadı. Cihazın açık olduğunu, IP adresinin doğru ve " +
            "bilgisayarla aynı ağda olduğunu kontrol edin.",
    };

    /// <summary>Bağlantı açıldı ama cihaz kimlik doğrulamadan kapattı: bağlantı yoluna göre olası neden ve çözüm.</summary>
    private string ClosedHelp() => _transport switch
    {
        BluetoothTransport => $"{Endpoint}: cihaz bağlantıyı açtı ama kapattı. Cihazda Ara Satış Katmanı'nın çalıştığını ve " +
            "TSM EnabledChannels'ta Bluetooth kanalının (8) açık olduğunu kontrol edin.",
        AdbUsbTransport => $"{Endpoint}: cihaz bağlantıyı açtı ama kapattı. Cihazda Ara Satış Katmanı'nın çalıştığını, TSM " +
            "EnabledChannels'ta soket kanalının (2) açık olduğunu ve portun TSM SocketPort ile aynı olduğunu kontrol edin.",
        _ => $"{Endpoint}: cihaz bağlantıyı açtı ama kapattı. Cihazda Ara Satış Katmanı'nın çalıştığını, TSM " +
            "EnabledChannels'ta soket kanalının (2) açık olduğunu ve portun SocketPort ile aynı olduğunu kontrol edin. " +
            "Cihazın Wi-Fi / Ethernet IP'sini girin; mobil veri adresinden bağlantı kabul edilmez.",
    };

    // ------------------------------------------------------------------ Bağlantı

    /// <summary>
    /// Cihaza bağlanır ve lisansı doğrular. Zaten bağlıysa bağlantıyı yeniler.
    /// </summary>
    /// <returns>Cihazın kendini tanıttığı bilgi.</returns>
    /// <exception cref="AskConnectionException">Cihaza ulaşılamadı.</exception>
    /// <exception cref="AskErrorException">
    /// Cihaz kimliği reddetti: <c>LICENSE_INVALID</c>, <c>LICENSE_EXPIRED</c>, <c>CHANNEL_DISABLED</c> ya da
    /// <c>PROTOCOL_UNSUPPORTED</c>.
    /// </exception>
    public async Task<DeviceInfo> ConnectAsync(CancellationToken cancellationToken = default)
    {
        await _connectLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _disposed) == 1)
            {
                throw new AskConnectionException(
                    "Bu AskClient kapatıldı (DisposeAsync). Yeniden bağlanmak için yeni bir AskClient oluşturun.",
                    new ObjectDisposedException(nameof(AskClient)));
            }
            await CloseConnectionAsync().ConfigureAwait(false);
            DisconnectReason = null;
            SetState(AskConnectionState.Connecting);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_options.ConnectTimeout);
            AskConnection? connection = null;
            try
            {
                var stream = await _transport.OpenAsync(timeout.Token).ConfigureAwait(false);
                connection = new AskConnection(stream, _options, Log, OnConnectionClosed);
                _connection = connection;

                // Bağlantının ilk mesajı HELLO olmalı; cihaz başka hiçbir isteği kimlik doğrulanmadan işlemez.
                var hello = new HelloMessage(ProtocolVersion, _credentials.ClientId, _credentials.LicenseKey);
                var reply = await connection.RequestAsync(hello, _options.ConnectTimeout, timeout.Token).ConfigureAwait(false);

                Device = reply.Expect(MessageTypes.HelloOk).ToDeviceInfo();
                connection.StartHeartbeat();
                // HELLO_OK ile bu satır arasında bağlantı kapandıysa "bağlı" görünmemeli.
                if (connection.IsClosed || !ReferenceEquals(Volatile.Read(ref _connection), connection))
                {
                    throw connection.CloseReason ?? new AskConnectionException("Cihaz bağlantısı kapandı.");
                }
                SetState(AskConnectionState.Connected);
                return Device;
            }
            // HELLO'nun kendi süresi ile bağlanmanın genel süresi aynıdır; hangisi önce dolarsa dolsun aynı açıklama verilir.
            catch (Exception error) when (error is OperationCanceledException or AskTimeoutException && !cancellationToken.IsCancellationRequested)
            {
                await CloseConnectionAsync().ConfigureAwait(false);
                var seconds = _options.ConnectTimeout.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
                // Süre bağlanırken mi, bağlandıktan sonra kimlik doğrulamada mı doldu: nedenleri ve çözümleri farklı.
                throw new AskConnectionException(connection is null
                    ? UnreachableHelp(seconds)
                    : $"{Endpoint} bağlantısı açıldı ama cihaz {seconds} sn içinde kimlik doğrulamaya yanıt vermedi. Portun Ara " +
                      "Satış Katmanı'nın portu (TSM SocketPort) olduğunu kontrol edin. Kısa süre önce çok sayıda hatalı lisans " +
                      "denemesi yapıldıysa cihaz yanıtı birkaç saniye geciktirir; biraz bekleyip yeniden deneyin.");
            }
            catch (AskConnectionException error) when (connection is not null)
            {
                // TCP açıldı ama cihaz hemen kapattı: çoğunlukla ASK çalışmıyor ya da port yönlendirmesi boşa düşüyor.
                await CloseConnectionAsync().ConfigureAwait(false);
                throw new AskConnectionException(ClosedHelp(), error);
            }
            catch
            {
                await CloseConnectionAsync().ConfigureAwait(false);
                throw;
            }
        }
        finally
        {
            _connectLock.Release();
        }
    }

    /// <summary>Bağlantıyı kapatır. Sürmekte olan ödeme cihazda tamamlanır; sonucunu sonra sorabilirsiniz.</summary>
    public async Task DisconnectAsync()
    {
        await _connectLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await CloseConnectionAsync().ConfigureAwait(false);
        }
        finally
        {
            _connectLock.Release();
        }
    }

    /// <inheritdoc />
    /// <remarks>Kapatılan istemci yeniden bağlanmaz; <see cref="ConnectAsync"/> <see cref="AskConnectionException"/> fırlatır.</remarks>
    public async ValueTask DisposeAsync()
    {
        Interlocked.Exchange(ref _disposed, 1);
        await DisconnectAsync().ConfigureAwait(false);
    }

    // ------------------------------------------------------------------ Ödeme

    /// <summary>Satış başlatır ve sonucu bekler. Kart okutma dahil birkaç dakika sürebilir.</summary>
    /// <param name="request">Satış bilgisi.</param>
    /// <param name="progress">Ara aşamalar (kart bekleniyor, işleniyor). Kasiyer ekranı için; boş bırakılabilir.</param>
    /// <param name="cancellationToken">
    /// Yalnızca <b>beklemeyi</b> bırakır; cihazdaki işlemi durdurmaz. Sonucu <see cref="RecoverPaymentAsync"/> ile alın.
    /// </param>
    /// <returns>İşlemin kesin sonucu. Onaylanmayan işlem de bir sonuçtur: <see cref="PaymentResult.Status"/>'a bakın.</returns>
    /// <exception cref="AskErrorException">Cihaz isteği reddetti; çekim yapılmadı.</exception>
    /// <exception cref="PaymentInterruptedException">Sonuç alınamadı; çekim yapılmış olabilir.</exception>
    /// <exception cref="ArgumentException">
    /// İstek cihazın sınırlarını aşıyor (açıklama 120 karakter, Metadata 2048 bayt, referans 100 karakter); istek gönderilmedi.
    /// </exception>
    public Task<PaymentResult> SaleAsync(
        SaleRequest request,
        IProgress<PaymentStage>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(request, nameof(request));
        return PayAsync(request.ToMessage(), progress, cancellationToken);
    }

    /// <summary>Bir satışı iptal eder. Hata ve davranış kuralları <see cref="SaleAsync"/> ile aynıdır.</summary>
    public Task<PaymentResult> VoidAsync(
        VoidRequest request,
        IProgress<PaymentStage>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(request, nameof(request));
        return PayAsync(request.ToMessage(), progress, cancellationToken);
    }

    /// <summary>İade yapar. Hata ve davranış kuralları <see cref="SaleAsync"/> ile aynıdır.</summary>
    public Task<PaymentResult> RefundAsync(
        RefundRequest request,
        IProgress<PaymentStage>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(request, nameof(request));
        return PayAsync(request.ToMessage(), progress, cancellationToken);
    }

    /// <summary>
    /// Batch dışı ön provizyon iptali: gün sonu alınmış bir ön provizyonu iptal eder. Açık batch'teki ön provizyon
    /// <see cref="VoidAsync"/> ile iptal edilir. Hata ve davranış kuralları <see cref="SaleAsync"/> ile aynıdır.
    /// </summary>
    public Task<PaymentResult> PreAuthCancelAsync(
        PreAuthCancelRequest request,
        IProgress<PaymentStage>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(request, nameof(request));
        return PayAsync(request.ToMessage(), progress, cancellationToken);
    }

    private async Task<PaymentResult> PayAsync(
        PaymentMessage message,
        IProgress<PaymentStage>? progress,
        CancellationToken cancellationToken)
    {
        var connection = RequireConnection();
        IncomingMessage reply;
        try
        {
            reply = await connection.RequestAsync(
                message,
                _options.PaymentTimeout,
                cancellationToken,
                onEvent: e =>
                {
                    var stage = WireMapping.ParseStage(e);
                    try
                    {
                        if (stage is { } known)
                        {
                            progress?.Report(known);
                        }
                    }
                    finally
                    {
                        // Uygulamanın progress işleyicisi hata verse de bildirim kaybolmaz.
                        RaisePaymentUpdated(new PaymentUpdate(stage, e.Status, e.StatusCode, e.Message));
                    }
                }).ConfigureAwait(false);
        }
        catch (Exception error) when (error is AskConnectionException or AskTimeoutException or AskProtocolException)
        {
            // Komut cihaza ulaşmış olabilir. Çağıran yeni referansla tekrar denemesin, sonucu sorsun.
            throw new PaymentInterruptedException(message.Reference, error);
        }

        try
        {
            return reply.Expect(MessageTypes.Result).ToPaymentResult();
        }
        catch (AskErrorException error) when (AskErrorCodes.IsOutcomeUncertain(error.Code))
        {
            // INTERNAL_ERROR ya da REST 504 TIMEOUT: istek cihazda işlenmiş olabilir, "çekim yok" denemez. Sonuç sorulur.
            throw new PaymentInterruptedException(message.Reference, error);
        }
    }

    // ------------------------------------------------------------------ Sorgular

    /// <summary>Beklemeli sonuç sorgusunda cihazın kabul ettiği en uzun bekleme.</summary>
    public static readonly TimeSpan MaxResultWait = TimeSpan.FromSeconds(30);

    /// <summary>Referansla bir ödemenin sonucunu bir kez sorar; işlem sürüyorsa beklemez.</summary>
    /// <exception cref="AskErrorException">
    /// <c>NOT_FOUND</c>: bu referansla işlem yok (komut cihaza hiç ulaşmamış; aynı referansla güvenle tekrar deneyebilirsiniz).
    /// <c>IN_PROGRESS</c>: işlem sürüyor.
    /// </exception>
    public async Task<PaymentResult> GetResultAsync(string reference, CancellationToken cancellationToken = default)
    {
        Guard.NotNullOrWhiteSpace(reference, nameof(reference));
        return await SendAsync(new ResultQueryMessage(reference), MessageTypes.Result, _options.RequestTimeout, WireMapping.ToPaymentResult, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Referansla bir ödemenin sonucunu sorar; işlem sürüyorsa bitmesini cihazda en çok <paramref name="wait"/> kadar bekler.
    /// </summary>
    /// <param name="reference">Ödemenin referansı.</param>
    /// <param name="wait">
    /// 0 ile 30 sn. Süre içinde işlem biterse kesin sonuç gelir; bitmezse <see cref="PaymentStatus.Pending"/> durumlu sonuç
    /// gelir (onay kodu, zaman ve hata alanları boş). <see cref="TimeSpan.Zero"/> beklemeden yanıt alır.
    /// </param>
    /// <param name="cancellationToken">Yalnızca beklemeyi bırakır.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="wait"/> 0 ile 30 sn arasında değil.</exception>
    /// <exception cref="AskErrorException"><c>NOT_FOUND</c>: bu referansla işlem yok.</exception>
    public async Task<PaymentResult> GetResultAsync(string reference, TimeSpan wait, CancellationToken cancellationToken = default)
    {
        Guard.NotNullOrWhiteSpace(reference, nameof(reference));
        if (wait < TimeSpan.Zero || wait > MaxResultWait)
        {
            throw new ArgumentOutOfRangeException(nameof(wait), wait, "Bekleme 0 ile 30 sn arasında olmalı.");
        }
        var message = new ResultQueryMessage(reference) { Wait = Math.Round(wait.TotalSeconds, 3) };
        return await SendAsync(message, MessageTypes.Result, _options.RequestTimeout + wait, WireMapping.ToPaymentResult, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Kesintiye uğramış bir ödemenin kesin sonucunu getirir. <see cref="PaymentInterruptedException"/> aldığınızda çağırın.
    /// </summary>
    /// <remarks>
    /// Gerekirse yeniden bağlanır; işlem hâlâ sürüyorsa beklemeli sonuç sorgusuyla (<see cref="AskClientOptions.RecoveryWait"/>)
    /// bitmesini bekler. Bağlantı yeniden kurulamazsa <see cref="AskClientOptions.PaymentTimeout"/> dolana ya da
    /// <paramref name="cancellationToken"/> iptal edilene kadar dener. <see cref="PaymentStatus.Pending"/> dönmez.
    /// </remarks>
    /// <exception cref="AskErrorException"><c>NOT_FOUND</c>: komut cihaza hiç ulaşmamış, çekim yok.</exception>
    public async Task<PaymentResult> RecoverPaymentAsync(string reference, CancellationToken cancellationToken = default)
    {
        Guard.NotNullOrWhiteSpace(reference, nameof(reference));
        var wait = _options.RecoveryWait < TimeSpan.Zero ? TimeSpan.Zero
            : _options.RecoveryWait > MaxResultWait ? MaxResultWait
            : _options.RecoveryWait;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_options.PaymentTimeout);
        try
        {
            while (true)
            {
                try
                {
                    // Durum "bağlı" görünse de bağlantı kapanmış olabilir: bağlantının kendisine bakılır.
                    if (_connection is not { IsClosed: false } || _state != AskConnectionState.Connected)
                    {
                        await ConnectAsync(deadline.Token).ConfigureAwait(false);
                    }
                    var result = await GetResultAsync(reference, wait, deadline.Token).ConfigureAwait(false);
                    if (!result.IsPending)
                    {
                        return result;
                    }
                    if (wait > TimeSpan.Zero)
                    {
                        continue; // Cihaz zaten bekledi; işlem sürüyor, hemen yeniden sor.
                    }
                }
                catch (AskErrorException error) when (error.Code == AskErrorCodes.InProgress)
                {
                    // İşlem sürüyor ve cihaz beklemeli sorguyu tanımıyor (eski ASK). Biraz bekleyip yeniden sor.
                }
                catch (Exception error) when (error is AskConnectionException or AskTimeoutException && Volatile.Read(ref _disposed) == 0)
                {
                    // Cihaza henüz ulaşılamıyor. Biraz bekleyip yeniden dene. Kapatılan istemci denemeyi bırakır.
                }

                await Task.Delay(_options.RecoveryPollInterval, deadline.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AskTimeoutException(
                $"'{reference}' referanslı ödemenin sonucu {_options.PaymentTimeout.TotalMinutes:0} dk içinde alınamadı. " +
                "Cihaz bağlantısını kontrol edip yeniden deneyin.");
        }
    }

    /// <summary>
    /// Cihazın durumu: kip, hizmet dışı nedeni, lisans süresi, ASK sürümü. Yeni ödeme <see cref="DeviceStatus.CanSell"/>
    /// ile anlaşılır. Ödeme sürerken de çağrılabilir.
    /// </summary>
    public async Task<DeviceStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        return await SendAsync(new SimpleMessage(MessageTypes.Status), MessageTypes.Status, _options.RequestTimeout, WireMapping.ToDeviceStatus, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Bağlantıyı sınar ve gidiş-dönüş süresini ölçer.</summary>
    public async Task<TimeSpan> PingAsync(CancellationToken cancellationToken = default)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await SendAsync(new SimpleMessage(MessageTypes.Ping), MessageTypes.Pong, _options.RequestTimeout, reply => reply, cancellationToken)
            .ConfigureAwait(false);
        return watch.Elapsed;
    }

    // ------------------------------------------------------------------ TechPOS'un ödeme dışı metotları

    /// <summary>
    /// Gün sonu (batch kapama). Bankaya bağlanır; birkaç dakika sürebilir. Ödeme sürerken <c>DEVICE_BUSY</c>, TSM'de
    /// uzaktan gün sonu kapalıysa <c>OPERATION_NOT_ALLOWED</c> alır.
    /// </summary>
    /// <param name="detailed">false: özet rapor, true: ayrıntılı rapor.</param>
    /// <param name="zNo">Bu gün sonuyla kapanacak Z raporu numarası.</param>
    /// <param name="reference">
    /// Sizin gün sonu numaranız (en çok 100 karakter); sonuçta geri döner. Yineleme anahtarı değildir: aynı referansla
    /// ikinci istek ikinci bir gün sonu başlatır.
    /// </param>
    /// <param name="cancellationToken">Yalnızca beklemeyi bırakır; cihazdaki gün sonu sürer.</param>
    public async Task<EndOfDayResult> EndOfDayAsync(
        bool detailed = false,
        string? zNo = null,
        string? reference = null,
        CancellationToken cancellationToken = default)
    {
        if (reference is { Length: > PaymentRequestBase.MaxReferenceLength })
        {
            throw new ArgumentException($"Gün sonu referansı en fazla {PaymentRequestBase.MaxReferenceLength} karakter olabilir.", nameof(reference));
        }
        var message = new EndOfDayMessage(detailed ? 1 : 0, zNo) { Reference = reference };
        return await SendAsync(message, MessageTypes.EndOfDayResult, _options.TerminalCommandTimeout, WireMapping.ToEndOfDayResult, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Son fişi cihazda yeniden yazdırır. Sonuç ve TechPOS'un yanıtı (<see cref="CommandResult.Pos"/>, fiş verisiyle) döner.</summary>
    public async Task<CommandResult> PrintLastReceiptAsync(ReceiptCopy copy = ReceiptCopy.Both, CancellationToken cancellationToken = default)
    {
        return await SendAsync(new PrintReceiptMessage((int)copy), MessageTypes.CommandResult, _options.TerminalCommandTimeout, WireMapping.ToCommandResult, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// ASK'dan geçmiş bir işlemi TechPOS'ta sorgular: işlemi kendi referansınızla gösterirsiniz, TechPOS numarasını
    /// cihaz kendi kaydından bulur. Ekran açmaz; ödeme sürerken de yanıtlanır.
    /// </summary>
    /// <param name="reference">İşlemin sizin referansınız.</param>
    /// <param name="processOrReferenceNumber">
    /// Verilirse sorgu bu TechPOS numarasıyla yapılır, sonuç alanları <paramref name="reference"/> kaydından doldurulur.
    /// </param>
    /// <param name="cancellationToken">Yalnızca beklemeyi bırakır.</param>
    /// <returns><c>RESULT</c> alanlarıyla TechPOS'un yanıtı. <see cref="PaymentResult.Printed"/> her zaman false.</returns>
    /// <exception cref="AskErrorException"><c>NOT_FOUND</c>: bu referansla kayıt yok ya da kaydın TechPOS numarası yok.</exception>
    public async Task<PaymentResult> CheckTransactionByReferenceAsync(
        string reference,
        string? processOrReferenceNumber = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNullOrWhiteSpace(reference, nameof(reference));
        var number = processOrReferenceNumber is null ? null : PosNumber(processOrReferenceNumber);
        return await SendAsync(new CheckTransactionMessage(reference, number), MessageTypes.Result, _options.RequestTimeout, WireMapping.ToPaymentResult, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// TechPOS'taki bir işlemi fişten okunan işlem numarası (6 hane) ya da RRN (12 hane) ile sorgular. ASK'dan geçmemiş
    /// işlemler (ör. cihaz menüsünden yapılan) için; ASK'dan geçen işlemi <see cref="CheckTransactionByReferenceAsync"/>
    /// ile sorun.
    /// </summary>
    /// <returns>
    /// <c>RESULT</c> alanlarıyla TechPOS'un yanıtı. Referans, işlem kimliği, tür, para birimi ve bitiş zamanı boş gelir.
    /// </returns>
    public async Task<PaymentResult> CheckTransactionAsync(string processOrReferenceNumber, CancellationToken cancellationToken = default)
    {
        Guard.NotNullOrWhiteSpace(processOrReferenceNumber, nameof(processOrReferenceNumber));
        return await SendAsync(new CheckTransactionMessage(null, PosNumber(processOrReferenceNumber)), MessageTypes.Result, _options.RequestTimeout, WireMapping.ToPaymentResult, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Cihazda tanımlı, işlem yapılabilen bankalar. Ödemeyi belirli bir bankadan geçirmek için <see cref="PaymentRequestBase.AcquirerId"/>.</summary>
    public async Task<IReadOnlyList<Acquirer>> GetAcquirersAsync(CancellationToken cancellationToken = default)
    {
        return await SendAsync(new SimpleMessage(MessageTypes.AcquirerList), MessageTypes.AcquirerList, _options.RequestTimeout, WireMapping.ToAcquirers, cancellationToken).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------ Riskli işlemler
    // Lisans açıkça listelediğinde çalışır; listelenmemişse OPERATION_NOT_ALLOWED. Her çalışma TSM'de kayıt bırakır.

    /// <summary>
    /// Elektrik kesintisinden sonra TechPOS'ta yarım kalan işlemi tamamlatır. Ekran açar; ödeme sürerken <c>DEVICE_BUSY</c>.
    /// TechPOS bir işlem yanıtı döndürürse <see cref="CommandResult.Pos"/> doludur.
    /// </summary>
    public async Task<CommandResult> PowerCutRecoveryAsync(CancellationToken cancellationToken = default)
    {
        return await SendAsync(new SimpleMessage(MessageTypes.PowerCutRecovery), MessageTypes.CommandResult, _options.TerminalCommandTimeout, WireMapping.ToCommandResult, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Cihazda TechPOS'un POS menüsünü açar; menü kapanınca sonuç döner.</summary>
    public async Task<CommandResult> OpenPosMenuAsync(CancellationToken cancellationToken = default)
    {
        return await SendAsync(new SimpleMessage(MessageTypes.OpenPosMenu), MessageTypes.CommandResult, _options.TerminalCommandTimeout, WireMapping.ToCommandResult, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Kurulum ve bakım komutu (anahtar değişimi, parametre indirme, terminal kurulumu).</summary>
    public async Task<CommandResult> RunCommandAsync(TerminalCommand command, CancellationToken cancellationToken = default)
    {
        return await SendAsync(new SimpleMessage(command.WireName()), MessageTypes.CommandResult, _options.TerminalCommandTimeout, WireMapping.ToCommandResult, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Terminal bilgisi: işyeri ve terminal no, GİB seri no, kurulum durumu. Ekran açmaz.</summary>
    public async Task<TerminalInfo> GetTerminalInfoAsync(CancellationToken cancellationToken = default)
    {
        return await SendAsync(new SimpleMessage(MessageTypes.PropertiesInfo), MessageTypes.PropertiesInfo, _options.RequestTimeout, WireMapping.ToTerminalInfo, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>TechPOS numarası 1 ile 20 karakter; fazlası cihaza gitmez.</summary>
    private static string PosNumber(string number)
    {
        var trimmed = number.Trim();
        return trimmed.Length is 0 or > PaymentRequestBase.MaxReferenceNumberLength
            ? throw new ArgumentException(
                $"İşlem no / RRN 1 ile {PaymentRequestBase.MaxReferenceNumberLength} karakter arasında olmalı.", nameof(number))
            : trimmed;
    }

    // ------------------------------------------------------------------ İç işler

    /// <summary>
    /// Ödeme dışındaki bütün istekler aynı yoldan gider: gönder, yanıtın beklenen türde olduğunu doğrula
    /// (<c>ERROR</c> ise <see cref="AskErrorException"/>), genel modele çevir.
    /// </summary>
    private async Task<T> SendAsync<T>(
        OutgoingMessage message,
        string expectedType,
        TimeSpan timeout,
        Func<IncomingMessage, T> map,
        CancellationToken cancellationToken)
    {
        var reply = await RequireConnection().RequestAsync(message, timeout, cancellationToken).ConfigureAwait(false);
        return map(reply.Expect(expectedType));
    }

    private AskConnection RequireConnection() =>
        _connection is { IsClosed: false } connection && _state == AskConnectionState.Connected
            ? connection
            : throw new AskConnectionException("Cihaza bağlı değilsiniz. Önce ConnectAsync çağırın.");

    private async Task CloseConnectionAsync()
    {
        var connection = Interlocked.Exchange(ref _connection, null);
        if (connection is not null)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
        Device = null;
        SetState(AskConnectionState.Disconnected);
    }

    /// <summary>Bağlantı kendiliğinden koptu (cihaz kapandı, ağ düştü, PING yanıtsız kaldı).</summary>
    private void OnConnectionClosed(AskConnection connection)
    {
        // Yalnızca güncel bağlantı durumu değiştirir; bizim kapattığımız eski bağlantı sessizce gider.
        if (Interlocked.CompareExchange(ref _connection, null, connection) == connection)
        {
            Device = null;
            DisconnectReason = connection.CloseReason;
            SetState(AskConnectionState.Disconnected);
        }
    }

    private void RaisePaymentUpdated(PaymentUpdate update)
    {
        try
        {
            PaymentUpdated?.Invoke(this, update);
        }
        catch (Exception)
        {
            // Uygulamanın olay işleyicisindeki bir hata ödemeyi koparmamalı.
        }
    }

    private void SetState(AskConnectionState state)
    {
        if (_state == state)
        {
            return;
        }
        _state = state;
        try
        {
            StateChanged?.Invoke(this, state);
        }
        catch (Exception)
        {
            // Uygulamanın olay işleyicisindeki bir hata bağlantıyı bozmamalı.
        }
    }

    private void Log(WireMessage message)
    {
        try
        {
            MessageLogged?.Invoke(this, message);
        }
        catch (Exception)
        {
            // Günlük dinleyicisindeki bir hata ödeme bağlantısını düşürmemeli.
        }
    }
}
