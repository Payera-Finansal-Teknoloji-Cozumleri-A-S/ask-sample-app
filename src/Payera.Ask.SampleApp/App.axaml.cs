// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Payera.Ask.SampleApp.Services;
using Payera.Ask.SampleApp.ViewModels;
using Payera.Ask.SampleApp.Views;

namespace Payera.Ask.SampleApp;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // Tema normalde işletim sistemini izler. ASK_THEME=Light ya da Dark ile zorlanabilir (ekran görüntüsü için).
        RequestedThemeVariant = Environment.GetEnvironmentVariable("ASK_THEME") switch
        {
            "Light" => ThemeVariant.Light,
            "Dark" => ThemeVariant.Dark,
            _ => RequestedThemeVariant,
        };

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Nesneler tek yerde kurulur (composition root); DI çerçevesine gerek yok.
            var session = new DeviceSession(action => Dispatcher.UIThread.Post(action));
            var window = new MainWindow();
            var main = new MainViewModel(session, new SettingsStore(), new AvaloniaShell(() => window));
            window.DataContext = main;
            desktop.MainWindow = window;
            // Pencere açılınca yeni sürüm aranır; varsa güncelleme penceresi ana pencerenin üstünde sorar.
            window.Opened += (_, _) => _ = main.Update.WatchAsync();
            desktop.ShutdownRequested += async (_, _) => await session.DisconnectAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
