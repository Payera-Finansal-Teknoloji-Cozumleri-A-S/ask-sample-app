// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Threading;
using Payera.Ask.SampleApp.ViewModels;

namespace Payera.Ask.SampleApp.Views;

public partial class WireLogView : UserControl
{
    private WireLogViewModel? _model;

    public WireLogView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_model is not null)
            {
                _model.Entries.CollectionChanged -= OnEntriesChanged;
            }
            _model = DataContext as WireLogViewModel;
            if (_model is not null)
            {
                _model.Entries.CollectionChanged += OnEntriesChanged;
            }
        };
    }

    /// <summary>
    /// Oluş sırasıyla gösterilirken yeni mesaj en alta eklenir: kullanıcı zaten en alttaysa görünüm onu izler.
    /// Yukarıda eski bir mesajı okuyorsa yerinden oynatılmaz.
    /// </summary>
    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || _model is not { NewestFirst: false })
        {
            return;
        }
        var atBottom = Scroller.Offset.Y + Scroller.Viewport.Height >= Scroller.Extent.Height - 40;
        if (atBottom)
        {
            Dispatcher.UIThread.Post(Scroller.ScrollToEnd, DispatcherPriority.Background);
        }
    }
}
