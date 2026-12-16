// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace Payera.Ask.SampleApp;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Tutar alanlarında Türkçe biçim: 1.250,50
        var turkish = CultureInfo.GetCultureInfo("tr-TR");
        CultureInfo.DefaultThreadCurrentCulture = turkish;
        CultureInfo.DefaultThreadCurrentUICulture = turkish;

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Görsel tasarımcı (IDE önizlemesi) da bu metodu kullanır; silmeyin.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            // Uygulamaya gömülü IBM Plex Sans (OFL lisanslı, Assets/Fonts). Açılır listeler ve ipuçları da bunu kullanır.
            .With(new FontManagerOptions { DefaultFamilyName = "avares://AskSampleApp/Assets/Fonts#IBM Plex Sans" })
            .LogToTrace();
}
