// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Payera.Ask.SampleApp.Views;

public partial class TerminalOpsView : UserControl
{
    public TerminalOpsView()
    {
        InitializeComponent();
        // Sonuç kutusu listenin altındadır; belirince sol menü onu görünür alana kaydırır.
        ShowWhenVisible(NoticeBox);
    }

    private static void ShowWhenVisible(Control control) => control.PropertyChanged += (_, e) =>
    {
        if (e.Property == IsVisibleProperty && control.IsVisible)
        {
            Dispatcher.UIThread.Post(() => control.BringIntoView(), DispatcherPriority.Loaded);
        }
    };
}
