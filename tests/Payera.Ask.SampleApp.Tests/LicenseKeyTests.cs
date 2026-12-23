// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using Payera.Ask.SampleApp.Services;
using Payera.Ask.SampleApp.ViewModels;

namespace Payera.Ask.SampleApp.Tests;

/// <summary>"Lisans anahtarını kaydet": anahtar uygulama kapanıp açılınca geri gelir. Testler geçici bir klasörde çalışır.</summary>
public sealed class LicenseKeyTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), $"ask-license-{Guid.NewGuid():N}")).FullName;

    private string SettingsFile => Path.Combine(_folder, "settings.json");

    private string KeyFile => Path.Combine(_folder, "license.key");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Uygulamanın yeni bir açılışı.</summary>
    private ConnectionViewModel Open() =>
        new(new DeviceSession(action => action()), new SettingsStore(_folder), new LicenseKeyStore(_folder));

    [Fact]
    public void Key_comes_back_on_the_next_start_without_touching_the_checkbox()
    {
        Open().LicenseKey = "anahtar-1";

        var next = Open();

        Assert.True(next.RememberLicenseKey);
        Assert.Equal("anahtar-1", next.LicenseKey);
    }

    [Fact]
    public void The_old_default_does_not_keep_the_checkbox_off()
    {
        // 1.0.3 her bağlanışta kapalı seçimi yazardı.
        File.WriteAllText(SettingsFile, """{"Host":"192.168.1.50","ClientId":"kasa","RememberLicenseKey":false}""");

        var app = Open();

        Assert.True(app.RememberLicenseKey);
        Assert.Equal(("192.168.1.50", "kasa"), (app.Host, app.ClientId));
    }

    [Fact]
    public void A_key_saved_by_an_older_version_is_loaded()
    {
        File.WriteAllText(SettingsFile, """{"RememberLicenseKey":true}""");
        Assert.True(new LicenseKeyStore(_folder).Save("eski-anahtar"));

        Assert.Equal("eski-anahtar", Open().LicenseKey);
    }

    [Fact]
    public void Unchecking_deletes_the_key_and_is_remembered()
    {
        var app = Open();
        app.LicenseKey = "anahtar-1";
        app.RememberLicenseKey = false;

        var next = Open();

        Assert.False(File.Exists(KeyFile));
        Assert.False(next.RememberLicenseKey);
        Assert.Equal("", next.LicenseKey);
    }

    [Fact]
    public void An_unreadable_key_file_is_explained()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // Yalnızca Windows'ta dosya hesaba bağlı şifrelidir.
        }
        File.WriteAllBytes(KeyFile, [1, 2, 3]);

        var app = Open();
        Assert.Contains("açılamadı", app.LicenseKeyNote);

        app.LicenseKey = "yeni";
        Assert.Null(app.LicenseKeyNote);
        Assert.Equal("yeni", Open().LicenseKey);
    }

    [Fact]
    public void A_failed_save_is_reported()
    {
        Directory.CreateDirectory(KeyFile); // Dosyanın yerinde klasör var: yazılamaz.

        var app = Open();
        app.LicenseKey = "anahtar-1";

        Assert.Contains("kaydedilemedi", app.LicenseKeyNote);
    }
}
