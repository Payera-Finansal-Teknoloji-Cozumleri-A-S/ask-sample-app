// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using CommunityToolkit.Mvvm.ComponentModel;
using Payera.Ask.Client;
using Payera.Ask.Client.Transport;

namespace Payera.Ask.SampleApp.Services;

/// <summary>
/// Uygulamanın tek cihaz oturumu. <see cref="AskClient"/>'ın ömrünü yönetir ve olaylarını arayüz iş parçacığına taşır.
/// </summary>
/// <remarks>
/// Kendi uygulamanızda da benzer bir sınıf önerilir: AskClient'ı uygulama boyunca tek örnek tutun,
/// her ödemede yeniden oluşturmayın.
/// </remarks>
/// <param name="onUiThread">Arayüz iş parçacığında çalıştırıcı. Avalonia'da <c>Dispatcher.UIThread.Post</c>.</param>
public sealed partial class DeviceSession(Action<Action> onUiThread) : ObservableObject
{
    private AskClient? _client;

    /// <summary>Bağlantı durumu.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConnected))]
    public partial AskConnectionState State { get; set; }

    /// <summary>Bağlı cihazın bilgisi.</summary>
    [ObservableProperty]
    public partial DeviceInfo? Device { get; set; }

    /// <summary>Bağlanılan adres.</summary>
    [ObservableProperty]
    public partial string? Endpoint { get; set; }

    public bool IsConnected => State == AskConnectionState.Connected;

    /// <summary>Ekranda bir işlem ya da sonuç kurtarma sürüyor. O sırada yeni bağlantı açılmaz.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>Bağlantı kendiliğinden koptuysa nedeni; kasiyere gösterilir.</summary>
    [ObservableProperty]
    public partial string? DisconnectReason { get; private set; }

    /// <summary>
    /// Açık bağlantıdaki son lisans reddi (LICENSE_INVALID, LICENSE_EXPIRED, CHANNEL_DISABLED). ASK lisansı her istekte
    /// denetler; bu kodlar yalnızca bağlanırken değil, herhangi bir istekte gelebilir. Bağlantı kapanmaz.
    /// </summary>
    [ObservableProperty]
    public partial string? LicenseWarning { get; private set; }

    /// <summary>Cihazın reddi lisansla ilgiliyse uyarıyı günceller; ekranlar ret yakaladıklarında çağırır.</summary>
    public void Note(AskErrorException error)
    {
        if (AskErrorCodes.IsLicenseProblem(error.Code))
        {
            LicenseWarning = $"{AskErrorCodes.Describe(error.Code)}. İstekler reddediliyor. Süre ya da kanal TSM'de düzeltilip " +
                "cihaza inince bağlantı kendiliğinden çalışır; anahtar ya da istemci kodu değiştiyse yeni değerlerle yeniden bağlanın.";
        }
    }

    /// <summary>Lisans yeniden kabul edildi (ör. durum sorgusu yanıtlandı).</summary>
    public void LicenseAccepted() => LicenseWarning = null;

    /// <summary>Bir istemci kurulmuşsa (bağlantı kopmuş olsa bile) kesilen ödemenin sonucu kurtarılabilir.</summary>
    public bool CanRecover => _client is not null;

    /// <summary>Gönderilen ve alınan her mesaj. Arayüz iş parçacığında tetiklenir.</summary>
    public event Action<WireMessage>? MessageLogged;

    /// <summary>Ödeme sürerken cihazın ara bildirimi (seçilen banka, terminal, yeni aşamalar). Arayüz iş parçacığında tetiklenir.</summary>
    public event Action<PaymentUpdate>? PaymentUpdated;

    /// <summary>
    /// Kurulu istemci. Bağlanmadan önce çağrılırsa <see cref="AskConnectionException"/> fırlatır; böylece
    /// her ekranın kütüphane hatalarını yakalayan bloğu bu durumu da kapsar.
    /// </summary>
    public AskClient Client => _client ?? throw new AskConnectionException("Cihaza bağlı değilsiniz.");

    public async Task<DeviceInfo> ConnectAsync(IAskTransport transport, AskCredentials credentials, CancellationToken cancellationToken)
    {
        await DisconnectAsync();
        DisconnectReason = null;

        var client = new AskClient(transport, credentials);
        // AskClient olayları arka planda tetikler; arayüze dokunmadan önce arayüz iş parçacığına geçiyoruz.
        client.StateChanged += (_, state) => onUiThread(() =>
        {
            if (ReferenceEquals(_client, client))
            {
                // Neden yalnızca kurulmuş bağlantı koptuğunda gösterilir; bağlanma hatasını ConnectAsync kendisi anlatır.
                var lost = State == AskConnectionState.Connected && state == AskConnectionState.Disconnected;
                State = state;
                Device = client.Device;
                DisconnectReason = lost ? client.DisconnectReason?.Message : null;
            }
        });
        client.MessageLogged += (_, message) => onUiThread(() => MessageLogged?.Invoke(message));
        client.PaymentUpdated += (_, update) => onUiThread(() => PaymentUpdated?.Invoke(update));

        _client = client;
        Endpoint = client.Endpoint;
        OnPropertyChanged(nameof(CanRecover));
        return await client.ConnectAsync(cancellationToken);
    }

    public async Task DisconnectAsync()
    {
        var client = Interlocked.Exchange(ref _client, null);
        if (client is not null)
        {
            await client.DisposeAsync();
        }
        State = AskConnectionState.Disconnected;
        Device = null;
        LicenseWarning = null;
        OnPropertyChanged(nameof(CanRecover));
    }
}
