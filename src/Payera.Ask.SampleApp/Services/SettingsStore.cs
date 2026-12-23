// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Payera.Ask.Client.Transport;

namespace Payera.Ask.SampleApp.Services;

/// <summary>Cihaza hangi yoldan bağlanılacağı.</summary>
public enum ConnectionKind
{
    /// <summary>Wi-Fi ya da kablolu yerel ağ.</summary>
    Lan,
    /// <summary>USB kablo (adb port yönlendirmesi).</summary>
    Usb,
    /// <summary>Bluetooth seri port profili (eşleşmiş cihazın seri portu).</summary>
    Bluetooth,
    /// <summary>ASK'nın yerel REST kanalı (HTTP).</summary>
    Rest,
}

/// <summary>Bağlantı ayarları. Lisans anahtarı burada değil, şifreli olarak <see cref="LicenseKeyStore"/>'da tutulur.</summary>
public sealed record ConnectionSettings
{
    public ConnectionKind Kind { get; init; } = ConnectionKind.Lan;
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; } = TcpTransport.DefaultPort;
    public string ClientId { get; init; } = "dev";

    /// <summary>
    /// Lisans anahtarı bu bilgisayarda saklansın mı ("Lisans anahtarını kaydet"). Baştan açıktır. 1.0.3 ve öncesi baştan
    /// kapalı olan seçimi <c>RememberLicenseKey</c> adıyla yazardı; kullanıcının seçimi sayılmadığı için okunmaz.
    /// </summary>
    public bool KeepLicenseKey { get; init; } = true;

    /// <summary>USB'de hedef cihazın seri numarası. Tek cihaz takılıysa boş bırakılabilir.</summary>
    public string? DeviceSerial { get; init; }

    /// <summary>Bluetooth'ta eşleşmiş cihazın seri portu (Windows: giden COM portu, macOS: /dev/cu.*).</summary>
    public string? BluetoothPort { get; init; }

    /// <summary>REST kanalının portu (TSM <c>RestPort</c>).</summary>
    public int RestPort { get; init; } = RestTransport.DefaultPort;

    /// <summary>Ayarlara göre cihaza giden yolu kurar. Yeni bir yol (ör. Bluetooth) eklemek buraya bir satırdır.</summary>
    public IAskTransport CreateTransport() => Kind switch
    {
        // Bilgisayardaki port adb'ye bırakılır: 127.0.0.1:9000 simülatöre boş kalır.
        ConnectionKind.Usb => new AdbUsbTransport(devicePort: Port, deviceSerial: DeviceSerial),
        ConnectionKind.Bluetooth => new BluetoothTransport(BluetoothPort ?? ""),
        ConnectionKind.Rest => new RestTransport(Host, RestPort),
        _ => new TcpTransport(Host, Port),
    };
}

/// <summary>Ayarları kullanıcı klasöründe JSON olarak saklar (Windows: %AppData%, macOS: ~/.config).</summary>
/// <param name="folder">Ayarların klasörü; verilmezse kullanıcı klasörü.</param>
public sealed class SettingsStore(string? folder = null)
{
    internal static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Payera", "AskSampleApp");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string _path = Path.Combine(folder ?? DefaultFolder, "settings.json");

    public ConnectionSettings Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<ConnectionSettings>(File.ReadAllText(_path), Json) ?? new()
                : new();
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            return new(); // Bozuk ya da okunamayan ayar dosyası uygulamayı durdurmaz.
        }
    }

    public void Save(ConnectionSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(settings, Json));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Ayarın kaydedilememesi bağlantıyı engellemez.
        }
    }
}

/// <summary>
/// Lisans anahtarını yalnızca bu bilgisayarın bu kullanıcısı için saklar. Windows'ta anahtar kullanıcı hesabına bağlı
/// şifrelenir (DPAPI): dosya başka bir hesaba ya da bilgisayara kopyalansa da açılmaz. macOS ve Linux'ta dosyayı yalnızca
/// kullanıcı okuyabilir. Kendi uygulamanızda da anahtarı düz metin olarak yazmayın.
/// </summary>
/// <param name="folder">Anahtarın klasörü; verilmezse kullanıcı klasörü.</param>
public sealed class LicenseKeyStore(string? folder = null)
{
    // Aynı hesaptaki başka bir uygulamanın DPAPI ile yazdığı veriyle karışmasın.
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Payera.Ask.SampleApp/LicenseKey");

    private readonly string _path = Path.Combine(folder ?? SettingsStore.DefaultFolder, "license.key");

    /// <summary>Kayıtlı bir anahtar var mı (açılabilir olması gerekmez).</summary>
    public bool Exists => File.Exists(_path);

    /// <summary>Kayıtlı anahtar; yoksa ya da açılamıyorsa (başka hesap, bozuk dosya) <c>null</c>.</summary>
    public string? Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return null;
            }
            var stored = File.ReadAllBytes(_path);
            var plain = OperatingSystem.IsWindows()
                ? ProtectedData.Unprotect(stored, Entropy, DataProtectionScope.CurrentUser)
                : stored;
            var key = Encoding.UTF8.GetString(plain);
            return key.Length == 0 ? null : key;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;
        }
    }

    /// <summary>Anahtarı yazar; boş anahtar kaydı siler. Yazılamadıysa <c>false</c>.</summary>
    public bool Save(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            Delete();
            return true;
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var plain = Encoding.UTF8.GetBytes(key);
            if (OperatingSystem.IsWindows())
            {
                File.WriteAllBytes(_path, ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser));
            }
            else
            {
                // Dosya önce yalnızca kullanıcıya açık oluşturulur, sonra yazılır.
                using var stream = new FileStream(_path, new FileStreamOptions
                {
                    Mode = FileMode.Create,
                    Access = FileAccess.Write,
                    UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                });
                stream.Write(plain);
                File.SetUnixFileMode(_path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            // Anahtarın kaydedilememesi bağlantıyı engellemez; ekranda söylenir, bir sonraki açılışta yeniden girilir.
            return false;
        }
    }

    public void Delete()
    {
        try
        {
            File.Delete(_path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
