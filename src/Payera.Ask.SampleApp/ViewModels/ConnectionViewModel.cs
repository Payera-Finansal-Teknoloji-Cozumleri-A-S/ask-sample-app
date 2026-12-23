// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Payera.Ask.Client;
using Payera.Ask.Client.Discovery;
using Payera.Ask.Client.Transport;
using Payera.Ask.SampleApp.Services;

namespace Payera.Ask.SampleApp.ViewModels;

/// <summary>Sol panel: bağlı değilken bağlantı ayarları, bağlıyken cihaz özeti.</summary>
public sealed partial class ConnectionViewModel : ViewModelBase
{
    private readonly SettingsStore _settings;

    private readonly LicenseKeyStore _licenseKeys;

    public ConnectionViewModel(DeviceSession session, SettingsStore settings, LicenseKeyStore licenseKeys)
    {
        Session = session;
        _settings = settings;
        _licenseKeys = licenseKeys;

        var saved = settings.Load();
        // Kapalı bir yol kayıtlıysa Wi-Fi / Ethernet'e dönülür.
        Kind = IsOffered(saved.Kind) ? saved.Kind : ConnectionKind.Lan;
        Host = saved.Host;
        Port = saved.Port;
        RestPort = saved.RestPort;
        ClientId = saved.ClientId;
        RememberLicenseKey = saved.KeepLicenseKey;
        LicenseKey = saved.KeepLicenseKey ? licenseKeys.Load() ?? "" : "";
        if (RememberLicenseKey && LicenseKey.Length == 0 && licenseKeys.Exists)
        {
            LicenseKeyNote = "Kayıtlı lisans anahtarı açılamadı. Anahtarı yeniden girin.";
        }
        _savedSerial = saved.DeviceSerial;
        _savedBluetoothPort = saved.BluetoothPort;

        Session.PropertyChanged += OnSessionChanged;
        RefreshForKind();
        _loaded = true;
    }

    /// <summary>Kayıtlı ayarlar yüklendi; bundan sonraki değişiklikler kaydedilir.</summary>
    private readonly bool _loaded;

    private readonly string? _savedBluetoothPort;

    private readonly string? _savedSerial;

    public DeviceSession Session { get; }

    // --- Ayarlar ---

    /// <summary>Cihaza giden yol: Wi-Fi / Ethernet, USB kablo, Bluetooth ya da yerel REST.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLan), nameof(IsUsb), nameof(IsBluetooth), nameof(IsRest), nameof(ShowHost))]
    public partial ConnectionKind Kind { get; set; }

    partial void OnKindChanged(ConnectionKind value) => RefreshForKind();

    // Segment düğmeleri için: her biri seçilince türü değiştirir.
    public bool IsLan { get => Kind == ConnectionKind.Lan; set { if (value) Kind = ConnectionKind.Lan; } }
    public bool IsUsb { get => Kind == ConnectionKind.Usb; set { if (value) Kind = ConnectionKind.Usb; } }
    public bool IsBluetooth { get => Kind == ConnectionKind.Bluetooth; set { if (value) Kind = ConnectionKind.Bluetooth; } }
    public bool IsRest { get => Kind == ConnectionKind.Rest; set { if (value) Kind = ConnectionKind.Rest; } }

    /// <summary>
    /// Bluetooth ve REST cihazda doğrulanana kadar ekranda sunulmaz. Kütüphanedeki taşıma sınıfları
    /// (BluetoothTransport, RestTransport) durur; açmak için bu iki değeri true yapın.
    /// </summary>
    public static bool BluetoothOffered => false;
    public static bool RestOffered => false;

    /// <summary>Segmentler iki satırdır; Bluetooth ve REST kapalıyken tek satır.</summary>
    public static int KindRows => BluetoothOffered || RestOffered ? 2 : 1;

    private static bool IsOffered(ConnectionKind kind) => kind switch
    {
        ConnectionKind.Bluetooth => BluetoothOffered,
        ConnectionKind.Rest => RestOffered,
        _ => true,
    };

    /// <summary>IP adresi Wi-Fi / Ethernet ve REST'te sorulur.</summary>
    public bool ShowHost => Kind is ConnectionKind.Lan or ConnectionKind.Rest;

    /// <summary>USB'ye geçilince takılı cihazlar, Bluetooth'a geçilince seri portlar listelenir.</summary>
    private void RefreshForKind()
    {
        if (Kind == ConnectionKind.Usb)
        {
            _ = RefreshDevicesAsync();
        }
        else if (Kind == ConnectionKind.Bluetooth)
        {
            RefreshBluetoothPorts();
        }
    }

    [ObservableProperty]
    public partial int RestPort { get; set; }

    /// <summary>Bilgisayardaki seri portlar; eşleşmiş Bluetooth cihazının portu bunlardan biridir.</summary>
    public ObservableCollection<string> BluetoothPorts { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BluetoothHint))]
    public partial string? SelectedBluetoothPort { get; set; }

    public string BluetoothHint => BluetoothPorts.Count == 0
        ? "Seri port yok. Cihazla bir kez eşleşin: cihazda servis menüsünden Android ayarlarına girip Bluetooth'ta cihazı görünür yapın, bilgisayardan eşleşin, sonra yenileyin."
        : "Windows: Bluetooth ayarları → Diğer Bluetooth seçenekleri → COM bağlantı noktaları → cihazın \"Giden\" portu. macOS: /dev/cu.<cihaz adı>.";

    /// <summary>Seri portları yeniden listeler; önceki seçimi (yoksa kayıtlı portu) korur.</summary>
    [RelayCommand]
    private void RefreshBluetoothPorts()
    {
        var keep = SelectedBluetoothPort ?? _savedBluetoothPort;
        BluetoothPorts.Clear();
        foreach (var port in BluetoothTransport.ListPorts())
        {
            BluetoothPorts.Add(port);
        }
        SelectedBluetoothPort = BluetoothPorts.FirstOrDefault(p => string.Equals(p, keep, StringComparison.OrdinalIgnoreCase))
            ?? BluetoothPorts.LastOrDefault();
        OnPropertyChanged(nameof(BluetoothHint));
    }

    /// <summary>USB ile takılı cihazlar. Birden fazlaysa kullanıcı seçer.</summary>
    public ObservableCollection<UsbDevice> UsbDevices { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsbDeviceHint))]
    public partial UsbDevice? SelectedUsbDevice { get; set; }

    /// <summary>Seçili cihaz hakkında kısa not (izin bekliyor, takılı cihaz yok...).</summary>
    public string? UsbDeviceHint => (UsbDevices.Count, SelectedUsbDevice) switch
    {
        (0, _) => "Takılı cihaz yok. " + AdbUsbTransport.NoDeviceHelp,
        (_, { State: "unauthorized" }) => "Cihaz bu bilgisayara izin vermedi. " + AdbUsbTransport.UnauthorizedHelp,
        (_, { IsReady: false } device) => $"Cihaz yanıt vermiyor ({device.State}).",
        _ => null,
    };

    /// <summary>adb ile takılı cihazları yeniden listeler; önceki seçimi (yoksa kayıtlı cihazı) korur.</summary>
    [RelayCommand]
    private async Task RefreshDevicesAsync()
    {
        var keep = SelectedUsbDevice?.Serial ?? _savedSerial;
        try
        {
            var devices = await AdbUsbTransport.ListDevicesAsync();
            UsbDevices.Clear();
            foreach (var device in devices)
            {
                UsbDevices.Add(device);
            }
            SelectedUsbDevice = devices.FirstOrDefault(d => d.Serial == keep) ?? devices.FirstOrDefault(d => d.IsReady) ?? devices.FirstOrDefault();
            Error = null;
        }
        catch (AskException error)
        {
            UsbDevices.Clear();
            SelectedUsbDevice = null;
            Error = error.Message;
        }
        OnPropertyChanged(nameof(UsbDeviceHint));
    }

    [ObservableProperty]
    public partial string Host { get; set; } = "";

    // ------------------------------------------------------------------ Ağda cihaz bulma

    /// <summary>Son aramada bulunan cihazlar; birine basınca IP ve port dolar.</summary>
    public ObservableCollection<FoundDevice> FoundDevices { get; } = [];

    public bool HasFoundDevices => FoundDevices.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiscoverText))]
    [NotifyCanExecuteChangedFor(nameof(DiscoverCommand))]
    public partial bool IsDiscovering { get; set; }

    public string DiscoverText => IsDiscovering ? "Aranıyor…" : "Ağda bul";

    /// <summary>Aramanın sonucu ya da seçilen cihaz.</summary>
    [ObservableProperty]
    public partial string? DiscoveryStatus { get; set; }

    private bool CanDiscover() => !IsDiscovering && Session.State == AskConnectionState.Disconnected;

    /// <summary>
    /// Aynı ağdaki ASK'lı cihazları arar (<see cref="AskDiscovery"/>, UDP 9001). Tek cihaz bulunursa IP ve port hemen
    /// dolar; birden fazlaysa liste çıkar.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanDiscover))]
    private async Task DiscoverAsync()
    {
        IsDiscovering = true;
        DiscoveryStatus = null;
        FoundDevices.Clear();
        OnPropertyChanged(nameof(HasFoundDevices));
        try
        {
            var devices = await AskDiscovery.DiscoverAsync();
            foreach (var device in devices)
            {
                FoundDevices.Add(new FoundDevice(device, Use));
            }
            OnPropertyChanged(nameof(HasFoundDevices));
            switch (devices.Count)
            {
                case 0:
                    DiscoveryStatus = "Yanıt veren cihaz yok. Cihaz bu bilgisayarla aynı ağda mı, TSM'de SocketLanEnabled açık mı, " +
                                      "ASK 1.0.4 ya da üstü mü? IP adresini cihazın servis menüsünden okuyup elle de girebilirsiniz.";
                    break;
                case 1 when CanConnect():
                    Use(devices[0]);
                    break;
                case 1:
                    DiscoveryStatus = "1 cihaz bulundu."; // Arama sürerken bağlanıldı: formdaki adres değişmez.
                    break;
                case > 1 when devices.Where(d => d.Serial is not null).GroupBy(d => d.Serial).Any(g => g.Count() > 1):
                    DiscoveryStatus = "Aynı seri numarası birden çok adresten yanıt verdi. Cihazın servis menüsündeki IP adresiyle aynı olanı seçin.";
                    break;
                default:
                    DiscoveryStatus = $"{devices.Count} cihaz bulundu; bağlanmak istediğinizi seçin.";
                    break;
            }
        }
        finally
        {
            IsDiscovering = false;
        }
    }

    private void Use(DiscoveredDevice device)
    {
        Host = device.Host;
        Port = device.SocketPort;
        DiscoveryStatus = $"{FoundDevice.TitleOf(device)} seçildi: {device.Host}:{device.SocketPort}. Lisans bilgilerinizle bağlanın.";
    }

    [ObservableProperty]
    public partial int Port { get; set; }

    [ObservableProperty]
    public partial string ClientId { get; set; } = "";

    /// <summary>
    /// İstemci kodu yazıldığı anda kaydedilir: uygulama bağlanmadan kapansa da bir sonraki açılışta son değer gelir.
    /// Lisans anahtarı burada saklanmaz (bkz. <see cref="LicenseKeyStore"/>); kendi uygulamanızda işletim sisteminin gizli deposunda tutun.
    /// </summary>
    partial void OnClientIdChanged(string value)
    {
        if (!_loaded)
        {
            return; // Yapıcı kayıtlı değeri yüklüyor.
        }
        var saved = _settings.Load();
        _settings.Save(saved with { ClientId = value.Trim() });
    }

    /// <summary>
    /// Payera'dan alınan lisans anahtarı. "Lisans anahtarını kaydet" seçiliyse bu bilgisayarda şifreli saklanır
    /// (<see cref="LicenseKeyStore"/>) ve açılışta gelir; seçili değilse her açılışta boştur.
    /// </summary>
    [ObservableProperty]
    public partial string LicenseKey { get; set; } = "";

    partial void OnLicenseKeyChanged(string value)
    {
        if (_loaded && RememberLicenseKey)
        {
            SaveLicenseKey();
        }
    }

    /// <summary>Anahtar kaydedilemediğinde ya da kayıtlı anahtar açılamadığında kullanıcıya gösterilen açıklama.</summary>
    [ObservableProperty]
    public partial string? LicenseKeyNote { get; private set; }

    private void SaveLicenseKey() => LicenseKeyNote = _licenseKeys.Save(LicenseKey.Trim())
        ? null
        : "Lisans anahtarı bu bilgisayara kaydedilemedi. Bir sonraki açılışta yeniden girmeniz gerekecek.";

    /// <summary>Lisans anahtarı bu bilgisayarda saklansın mı. Kapatılınca kayıtlı anahtar silinir.</summary>
    [ObservableProperty]
    public partial bool RememberLicenseKey { get; set; }

    partial void OnRememberLicenseKeyChanged(bool value)
    {
        if (!_loaded)
        {
            return; // Yapıcı kayıtlı değeri yüklüyor.
        }
        if (value)
        {
            SaveLicenseKey();
        }
        else
        {
            _licenseKeys.Delete();
            LicenseKeyNote = null;
        }
        _settings.Save(_settings.Load() with { KeepLicenseKey = value });
    }

    /// <summary>
    /// Lisans anahtarı açık metin mi görünüyor (göz düğmesi). Bağlanınca yeniden gizlenir. Maske bu değerden çıkar
    /// (<see cref="LicenseKeyMask"/>): kutunun kendi "göster" durumu odak değişince kendiliğinden kapanır ve düğmeyle
    /// ayrışırdı.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LicenseKeyToggleText), nameof(LicenseKeyMask))]
    public partial bool IsLicenseKeyVisible { get; set; }

    /// <summary>Lisans kutusunun maske karakteri: görünürken yok (<c>\0</c>), gizliyken nokta.</summary>
    public char LicenseKeyMask => IsLicenseKeyVisible ? '\0' : '•';

    public string LicenseKeyToggleText => IsLicenseKeyVisible ? "Lisans anahtarını gizle" : "Lisans anahtarını göster";

    [RelayCommand]
    private void ToggleLicenseKey() => IsLicenseKeyVisible = !IsLicenseKeyVisible;

    // --- Durum ---

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsReady), nameof(IsNotReady), nameof(ModeText), nameof(LicenseText), nameof(AppVersionText), nameof(PaymentSerialText))]
    public partial DeviceStatus? Status { get; set; }

    /// <summary>Yeni ödeme alınır mı: <see cref="DeviceStatus.CanSell"/> (Available ve Busy değil).</summary>
    public string StatusText => Status switch
    {
        null => "-",
        { CanSell: true } => "Ödeme almaya hazır",
        { Mode: DeviceMode.SecurityLock } => "Güvenlik kilidinde",
        { Mode: DeviceMode.OutOfService } => "Hizmet dışı",
        { PosConnected: false } => "Ödeme uygulaması kapalı",
        { Busy: true } => "Meşgul, işlem sürüyor",
        _ => "Ödeme alamıyor",
    };

    public bool IsReady => Status is { CanSell: true };
    public bool IsNotReady => Status is not null && !IsReady;

    /// <summary>Cihazın kipi ve hizmet dışı nedeni (STATUS.Mode, OutOfServiceReason).</summary>
    public string ModeText => Status?.Text() ?? "-";

    /// <summary>Bu bağlantıdaki lisansın bitişi ve kalan günü (STATUS.License).</summary>
    public string LicenseText => Status?.License.Text() ?? "-";

    /// <summary>Cihazdaki ASK'nın sürümü (STATUS.AppVersion). Bu uygulamanın sürümü değildir.</summary>
    public string AppVersionText => Status?.AppVersion ?? "-";

    /// <summary>Cihazın ödeme seri numarası (STATUS.PaymentSerialNo); TSM'de tanımlı değilse "-".</summary>
    public string PaymentSerialText => Status?.PaymentSerialNo ?? "-";

    /// <summary>Açık bağlantıda gelen lisans reddi; lisans yeniden kabul edilince kaybolur.</summary>
    public string? LicenseWarning => Session.LicenseWarning;

    [ObservableProperty]
    public partial string? PingText { get; set; }

    public string StateText => Session.State.Text();

    public bool IsConnecting => Session.State == AskConnectionState.Connecting;

    /// <summary>Bağlı değilken ayar formu, bağlıyken cihaz özeti görünür.</summary>
    public bool ShowForm => !Session.IsConnected;

    public string SerialText => Session.Device?.DeviceSerial ?? "-";

    public string ProtocolText => Session.Device is { } device ? $"v{device.ProtocolVersion}" : "-";

    public string OperationsText => Session.Device is { } device ? Display.Operations(device.Operations) : "-";

    // --- Komutlar ---

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        Error = null;
        Status = null;
        PingText = null;

        var settings = new ConnectionSettings
        {
            Kind = Kind,
            Host = Host.Trim(),
            Port = Port,
            RestPort = RestPort,
            BluetoothPort = SelectedBluetoothPort,
            ClientId = ClientId.Trim(),
            KeepLicenseKey = RememberLicenseKey,
            DeviceSerial = SelectedUsbDevice?.Serial,
        };
        _settings.Save(settings);
        if (RememberLicenseKey)
        {
            SaveLicenseKey();
        }

        try
        {
            await Session.ConnectAsync(settings.CreateTransport(), new AskCredentials(settings.ClientId, LicenseKey.Trim()), CancellationToken.None);
            IsLicenseKeyVisible = false;
            await RefreshAsync();
        }
        catch (AskErrorException error) when (AskErrorCodes.IsLicenseProblem(error.Code))
        {
            // Cihaz TSM'den lisans aldıysa yalnızca orada tanımlı istemci kodu ve anahtar geçer.
            Error = error.Code switch
            {
                AskErrorCodes.LicenseExpired => "Lisansın süresi dolmuş. Payera'dan yeni lisans isteyin.",
                AskErrorCodes.ChannelDisabled => $"Lisans bu kanalı kapsamıyor (kanal {ChannelCode}: Wi-Fi / USB 2, Bluetooth 8, " +
                    "REST 6). TSM'de lisansın Channels listesine ekletin.",
                _ => "Lisans geçerli değil: istemci kodu ya da anahtar cihazdaki lisansla uyuşmuyor, lisans kaldırılmış ya da " +
                    "başlangıç tarihi gelmemiş. Lisans TSM'de yeni tanımlandıysa cihazda servis menüsünden \"Parametre güncelle\" yapın.",
            };
        }
        catch (AskErrorException error) when (error.Code == AskErrorCodes.ProtocolUnsupported)
        {
            Error = "Cihaz protokol 2'yi desteklemiyor: cihazdaki ASK çok eski ya da port başka bir servise ait. ASK'yı " +
                "güncelleyin, portu kontrol edin.";
        }
        catch (AskException error)
        {
            Error = error.Message;
        }
        catch (ArgumentException error)
        {
            // Ayarlardan taşıma kurulamadı (ör. seçili port yok).
            Error = error.Message;
        }
    }

    private bool CanConnect() => Session.State == AskConnectionState.Disconnected && !Session.IsBusy;

    /// <summary>Seçili bağlantı yolunun ASK kanal kodu (lisansın Channels listesindeki değer).</summary>
    private int ChannelCode => Kind switch
    {
        ConnectionKind.Bluetooth => 8,
        ConnectionKind.Rest => 6,
        _ => 2,
    };

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private async Task DisconnectAsync()
    {
        await Session.DisconnectAsync();
        Status = null;
        PingText = null;
    }

    /// <summary>Cihaz durumunu ve gecikmeyi birlikte yeniler.</summary>
    [RelayCommand(CanExecute = nameof(IsConnected))]
    private async Task RefreshAsync()
    {
        try
        {
            Status = await Session.Client.GetStatusAsync();
            Session.LicenseAccepted();
            PingText = $"{(await Session.Client.PingAsync()).TotalMilliseconds:0} ms";
            Error = null;
        }
        catch (AskErrorException error)
        {
            // Lisans her istekte denetlenir: durum sorgusu da LICENSE_EXPIRED ya da CHANNEL_DISABLED alabilir.
            // Lisans reddi ayrı uyarıda (LicenseWarning) görünür; aynı metin iki kez yazılmaz.
            Session.Note(error);
            Error = AskErrorCodes.IsLicenseProblem(error.Code) ? null
                : error.Code == AskErrorCodes.OperationNotAllowed ? "Durum sorgusuna (STATUS) lisansınız izin vermiyor."
                : Display.Explain(error).Title;
        }
        catch (AskException error)
        {
            Error = error.Message;
        }
    }

    private bool IsConnected() => Session.IsConnected;

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DeviceSession.LicenseWarning))
        {
            OnPropertyChanged(nameof(LicenseWarning));
        }
        if (e.PropertyName == nameof(DeviceSession.IsBusy))
        {
            ConnectCommand.NotifyCanExecuteChanged();
        }
        if (e.PropertyName == nameof(DeviceSession.DisconnectReason) && Session.DisconnectReason is { } reason)
        {
            // Bağlantı kendiliğinden koptu: kasiyer nedenini görsün (başka kasa bağlandı, cihaz kapandı...).
            Error = reason;
        }
        if (e.PropertyName is nameof(DeviceSession.State) or nameof(DeviceSession.Device))
        {
            OnPropertyChanged(nameof(StateText));
            OnPropertyChanged(nameof(IsConnecting));
            OnPropertyChanged(nameof(OperationsText));
            OnPropertyChanged(nameof(ShowForm));
            OnPropertyChanged(nameof(SerialText));
            OnPropertyChanged(nameof(ProtocolText));
            ConnectCommand.NotifyCanExecuteChanged();
            DisconnectCommand.NotifyCanExecuteChanged();
            RefreshCommand.NotifyCanExecuteChanged();
            DiscoverCommand.NotifyCanExecuteChanged();
            if (!Session.IsConnected)
            {
                Status = null;
            }
        }
    }
}
