// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Diagnostics;

namespace Payera.Ask.Client.Transport;

/// <summary>
/// USB kablo ile bağlantı. Android'in <c>adb forward</c> özelliğiyle bilgisayardaki bir portu cihazdaki
/// ASK portuna yönlendirir, sonra o porta TCP ile bağlanır.
/// </summary>
/// <remarks>
/// <para>Ağ gerekmez ve ASK'nın yerel ağa açık olması gerekmez: bağlantı cihaza "kendi içinden" gelmiş sayılır.</para>
/// <para>Gerekenler: cihazda USB hata ayıklama açık olmalı ve bilgisayarda adb bulunmalı. Windows paketinde adb uygulamanın
/// yanındaki <c>platform-tools</c> klasöründe gelir; ayrıca kurmak gerekmez.</para>
/// <para>Bilgisayardaki port varsayılan olarak adb'ye seçtirilir (<c>adb forward tcp:0 tcp:9000</c>); aynı cihaz ve port için
/// açık bir yönlendirme varsa o kullanılır. Böylece bilgisayarın 9000 portu boş kalır (ör. simülatör için).</para>
/// <para>Elle yapmak isterseniz: <c>adb forward tcp:9000 tcp:9000</c>, ardından <c>new TcpTransport("127.0.0.1", 9000)</c>.</para>
/// </remarks>
/// <param name="devicePort">Cihazda ASK'nın dinlediği port.</param>
/// <param name="localPort">Bilgisayarda açılacak port. 0 (varsayılan): adb boş bir port seçer.</param>
/// <param name="adbPath">adb'nin tam yolu. Boşsa Android SDK'nın bilinen yerlerinde ve PATH'te aranır.</param>
/// <param name="deviceSerial">Birden fazla cihaz takılıysa hedef cihazın seri numarası (<c>adb devices</c> çıktısı).</param>
public sealed class AdbUsbTransport(
    int devicePort = TcpTransport.DefaultPort,
    int localPort = 0,
    string? adbPath = null,
    string? deviceSerial = null) : IAskTransport
{
    /// <inheritdoc />
    public string Description => $"USB (adb) → cihaz portu {devicePort}";

    /// <inheritdoc />
    public async Task<Stream> OpenAsync(CancellationToken cancellationToken)
    {
        var port = await ForwardPortAsync(cancellationToken).ConfigureAwait(false);
        return await new TcpTransport("127.0.0.1", port).OpenAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Cihazdaki porta yönlendirilmiş bilgisayar portunu verir; gerekirse yönlendirmeyi açar.</summary>
    private async Task<int> ForwardPortAsync(CancellationToken cancellationToken)
    {
        if (localPort != 0)
        {
            await ForwardAsync(deviceSerial, $"tcp:{localPort}", cancellationToken).ConfigureAwait(false);
            return localPort;
        }

        // Seri no verilmediyse ve tek hazır cihaz varsa o. Yoksa adb kendi hatasını verir (cihaz yok, birden fazla cihaz).
        var serial = deviceSerial is { Length: > 0 } ? deviceSerial : await SingleReadyDeviceAsync(cancellationToken).ConfigureAwait(false);
        if (serial is not null && await ExistingForwardAsync(serial, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            return existing; // Her bağlantıda yeni yönlendirme birikmesin.
        }

        var output = (await ForwardAsync(serial, "tcp:0", cancellationToken).ConfigureAwait(false)).Trim();
        return int.TryParse(output, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port) && port > 0
            ? port
            : throw new AskConnectionException($"adb port yönlendirmesi port numarası vermedi: {output}");
    }

    /// <summary><c>adb [-s seri] forward {local} tcp:{devicePort}</c>; adb'nin çıktısını döner.</summary>
    private async Task<string> ForwardAsync(string? serial, string local, CancellationToken cancellationToken)
    {
        string[] target = serial is { Length: > 0 } ? ["-s", serial] : [];
        var result = await RunAdbAsync(adbPath, [.. target, "forward", local, $"tcp:{devicePort}"], cancellationToken)
            .ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new AskConnectionException(Explain(result.Error));
        }
        return result.Output;
    }

    private async Task<string?> SingleReadyDeviceAsync(CancellationToken cancellationToken)
    {
        var ready = (await ListDevicesAsync(adbPath, cancellationToken).ConfigureAwait(false)).Where(d => d.IsReady).ToList();
        return ready.Count == 1 ? ready[0].Serial : null;
    }

    /// <summary>Bu cihazın aynı porta açık yönlendirmesi (<c>adb forward --list</c>: "seri tcp:yerel tcp:uzak").</summary>
    private async Task<int?> ExistingForwardAsync(string serial, CancellationToken cancellationToken)
    {
        var result = await RunAdbAsync(adbPath, ["forward", "--list"], cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            return null;
        }
        foreach (var line in result.Output.Split('\n'))
        {
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3 && parts[0] == serial && parts[2] == $"tcp:{devicePort}"
                && parts[1].StartsWith("tcp:", StringComparison.Ordinal)
                && int.TryParse(parts[1].Substring(4), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port))
            {
                return port;
            }
        }
        return null;
    }

    /// <summary>
    /// USB ile takılı cihazları listeler (<c>adb devices -l</c>). Birden fazla cihaz takılıysa kullanıcıya
    /// seçtirip <see cref="UsbDevice.Serial"/>'ı yapıcıdaki <c>deviceSerial</c>'a verin.
    /// </summary>
    /// <exception cref="AskConnectionException">adb bulunamadı ya da çalışmadı.</exception>
    public static async Task<IReadOnlyList<UsbDevice>> ListDevicesAsync(string? adbPath = null, CancellationToken cancellationToken = default)
    {
        var devices = await ListOnceAsync(adbPath, cancellationToken).ConfigureAwait(false);
        if (devices.Count > 0)
        {
            return devices;
        }

        // adb sunucusu bu çağrıda yeni açıldıysa USB'deki cihazı henüz görmemiş olabilir (ilk açılışta liste boş gelir).
        await Task.Delay(FirstScanDelay, cancellationToken).ConfigureAwait(false);
        return await ListOnceAsync(adbPath, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>adb sunucusunun USB'yi ilk taraması için beklenen süre.</summary>
    private static readonly TimeSpan FirstScanDelay = TimeSpan.FromMilliseconds(1500);

    private static async Task<IReadOnlyList<UsbDevice>> ListOnceAsync(string? adbPath, CancellationToken cancellationToken)
    {
        var result = await RunAdbAsync(adbPath, ["devices", "-l"], cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new AskConnectionException(Explain(result.Error));
        }

        // Satır biçimi: "123456789   device product:DAKT-50 model:DAKT_50 device:DAKT-50 transport_id:13"
        return result.Output
            .Split(['\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith("List of devices", StringComparison.Ordinal) && !line.StartsWith("*", StringComparison.Ordinal))
            .Select(line => line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length >= 2)
            .Select(parts => new UsbDevice(
                parts[0],
                parts[1],
                parts.FirstOrDefault(p => p.StartsWith("model:", StringComparison.Ordinal))?.Substring("model:".Length).Replace('_', ' ')))
            .ToList();
    }

    /// <summary>adb'yi verilen argümanlarla çalıştırır, çıktısını ve hata metnini döner.</summary>
    private static async Task<(int ExitCode, string Output, string Error)> RunAdbAsync(
        string? adbPath, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(adbPath is { Length: > 0 } ? adbPath : FindAdb())
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
#if NET8_0_OR_GREATER
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
#else
        start.AddArguments(arguments);
#endif

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("adb başlatılamadı");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new AskConnectionException(
                "adb bulunamadı: uygulama klasöründeki platform-tools\\adb.exe eksik. Uygulama paketini yeniden açın ya da " +
                "yeniden kurun. Kendi uygulamanızda Payera.Ask.Client NuGet paketi adb'yi çıktıya kendisi kopyalar.", error);
        }

        using (process)
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            limit.CancelAfter(AdbTimeout);
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(limit.Token);
                var error = process.StandardError.ReadToEndAsync(limit.Token);
                await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
                return (process.ExitCode, await output.ConfigureAwait(false), (await error.ConfigureAwait(false)).Trim());
            }
            catch (OperationCanceledException)
            {
                // Takılan adb arkada asılı kalmasın.
                try
                {
                    process.Kill();
                }
                catch (Exception kill) when (kill is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Süreç zaten bitti.
                }
                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                throw new AskConnectionException(
                    $"adb {AdbTimeout.TotalSeconds:0} sn içinde yanıt vermedi. Kabloyu çıkarıp takın; düzelmezse uygulamayı " +
                    "kapatıp açın (gerekirse Görev Yöneticisi'nden adb.exe'yi sonlandırın).");
            }
        }
    }

    /// <summary>Tek bir adb komutu için en uzun bekleme. adb sunucusunun ilk açılışı birkaç saniye sürebilir.</summary>
    private static readonly TimeSpan AdbTimeout = TimeSpan.FromSeconds(20);

    /// <summary>adb'nin İngilizce hata metnini kullanıcıya anlaşılır bir mesaja çevirir.</summary>
    private static string Explain(string adbError) => adbError switch
    {
        var e when e.Contains("no devices", StringComparison.OrdinalIgnoreCase) =>
            "USB ile bağlı cihaz bulunamadı. " + NoDeviceHelp,
        var e when e.Contains("unauthorized", StringComparison.OrdinalIgnoreCase) =>
            "Cihaz bu bilgisayara izin vermedi. " + UnauthorizedHelp,
        var e when e.Contains("more than one", StringComparison.OrdinalIgnoreCase) =>
            "Birden fazla cihaz takılı. Bağlanılacak cihazı seçin.",
        var e when e.Contains("offline", StringComparison.OrdinalIgnoreCase) =>
            "Cihaz USB'de yanıt vermiyor (offline). Kabloyu çıkarıp takın; düzelmezse cihazı yeniden başlatın.",
        var e when e.Contains("cannot bind", StringComparison.OrdinalIgnoreCase) =>
            "Bilgisayardaki yerel port başka bir uygulamada kullanılıyor. O uygulamayı kapatın ya da AdbUsbTransport'a " +
            "başka bir localPort verin.",
        var e when e.Contains("not found", StringComparison.OrdinalIgnoreCase) =>
            "Seçilen cihaz takılı değil. Cihaz listesini yenileyin.",
        _ => $"adb port yönlendirmesi başarısız: {adbError}",
    };

    /// <summary>Cihaz adb listesinde hiç yoksa yapılacaklar (Payera Launcher'lı cihazda adb servis modunda açılır).</summary>
    public const string NoDeviceHelp =
        "Cihazda USB hata ayıklama kapalı olabilir: yetkili servis menüsünde \"USB hata ayıklama (adb)\" ile açın; açıldıktan " +
        "sonra servis modundan çıkınca da açık kalır (\"USB kasa bağlantısı\"). Yalnızca şarj eden kablo veri taşımaz: " +
        "başka bir kablo ya da USB girişi deneyin.";

    /// <summary>Cihaz listede "unauthorized" görünüyorsa yapılacaklar.</summary>
    public const string UnauthorizedHelp =
        "Onay penceresi yalnızca cihaz servis modundayken çıkar: cihazda servis menüsüne girin, kabloyu çıkarıp takın ve " +
        "\"Bu bilgisayara her zaman izin ver\" seçerek onaylayın, sonra listeyi yenileyin.";

    /// <summary>
    /// adb'yi sırayla arar: ANDROID_HOME / ANDROID_SDK_ROOT, Android Studio'nun varsayılan SDK klasörü, uygulamanın
    /// kendi klasörü (yazılım evi platform-tools'u uygulamayla birlikte dağıtabilir), son olarak PATH.
    /// </summary>
    private static string FindAdb()
    {
        var executable = System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows) ? "adb.exe" : "adb";
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string?[] sdkRoots =
        [
            Environment.GetEnvironmentVariable("ANDROID_HOME"),
            Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
            System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk")
                : Path.Combine(home, "Library", "Android", "sdk"),
        ];

        var candidates = sdkRoots
            .Where(root => !string.IsNullOrWhiteSpace(root))
            .Select(root => Path.Combine(root!, "platform-tools", executable))
            .Append(Path.Combine(AppContext.BaseDirectory, executable))
            .Append(Path.Combine(AppContext.BaseDirectory, "platform-tools", executable));
        return candidates.FirstOrDefault(File.Exists) ?? FromPath(executable) ?? executable;
    }

    /// <summary>PATH'teki klasörlerde adb'yi arar (scoop, Homebrew, elle kurulum).</summary>
    private static string? FromPath(string executable) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split([Path.PathSeparator], StringSplitOptions.RemoveEmptyEntries)
            .Select(folder => folder.Trim())
            .Where(folder => folder.Length > 0)
            .Select(folder => Path.Combine(folder, executable))
            .FirstOrDefault(File.Exists);
}

/// <summary>USB ile takılı bir Android cihaz.</summary>
/// <param name="Serial">adb seri numarası; <see cref="AdbUsbTransport"/>'a verilir.</param>
/// <param name="State">adb durumu: "device" hazır, "unauthorized" cihaz ekranında onay bekliyor, "offline" yanıt vermiyor.</param>
/// <param name="Model">Cihaz modeli (ör. "DAKT 50"); adb vermezse boş.</param>
public sealed record UsbDevice(string Serial, string State, string? Model)
{
    /// <summary>Port yönlendirmeye hazır mı.</summary>
    public bool IsReady => State == "device";
}
