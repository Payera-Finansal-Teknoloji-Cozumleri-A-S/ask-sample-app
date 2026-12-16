// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;

namespace Payera.Ask.SampleApp.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Opened += (_, _) => FitToScreen();
    }

    /// <summary>
    /// Pencere ekranın kullanılabilir alanına (görev çubuğu dışı) sığmıyorsa büyütülür, sığıyorsa bu alanın ortasına
    /// alınır. Ölçekli ekranda (ör. %125'te 1920×1080) 1360×840'lık pencere alana sığmaz; ortalanınca başlık çubuğu
    /// ekranın üstünden taşar ve küçült/büyüt/kapat düğmeleri görünmez.
    /// </summary>
    private void FitToScreen()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null || WindowState != WindowState.Normal)
        {
            return;
        }
        var area = screen.WorkingArea;
        var scale = screen.Scaling;
        var frame = FrameSize ?? ClientSize;
        var width = (int)Math.Ceiling(frame.Width * scale);
        var height = (int)Math.Ceiling(frame.Height * scale);
        if (width > area.Width || height > area.Height)
        {
            WindowState = WindowState.Maximized;
            return;
        }
        Position = new PixelPoint(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2);
    }
}
