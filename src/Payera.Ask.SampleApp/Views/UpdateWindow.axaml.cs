// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Payera.Ask.SampleApp.Services;
using Payera.Ask.SampleApp.ViewModels;

namespace Payera.Ask.SampleApp.Views;

public partial class UpdateWindow : Window
{
    private UpdateViewModel? _update;

    public UpdateWindow()
    {
        InitializeComponent();
    }

    // "Daha sonra" ve "Kapat" pencereyi görünüm modeli üzerinden kapatır.
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Detach();
        _update = DataContext as UpdateViewModel;
        if (_update is not null)
        {
            _update.CloseRequested += Close;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        Detach();
        base.OnClosed(e);
    }

    private void Detach()
    {
        if (_update is not null)
        {
            _update.CloseRequested -= Close;
            _update = null;
        }
    }
}

/// <summary>
/// Sürüm notu satırını yazı parçalarına çevirir: <c>`kod`</c> eş aralıklı, <c>**kalın**</c> kalın yazılır
/// (<see cref="ReleaseNotes.Spans"/>). Kullanım: <c>&lt;TextBlock views:NoteText.Markdown="{Binding Text}" /&gt;</c>.
/// </summary>
public sealed class NoteText : AvaloniaObject
{
    public static readonly AttachedProperty<string?> MarkdownProperty =
        AvaloniaProperty.RegisterAttached<NoteText, TextBlock, string?>("Markdown");

    static NoteText()
    {
        MarkdownProperty.Changed.AddClassHandler<TextBlock>((block, change) =>
        {
            var inlines = new InlineCollection();
            foreach (var span in ReleaseNotes.Spans(change.NewValue as string ?? ""))
            {
                var run = new Run(span.Text);
                // Görünümleri App.axaml'daki "Run.code" ve "Run.strong" stilleri verir.
                run.Classes.Set("code", span.IsCode);
                run.Classes.Set("strong", span.IsBold);
                inlines.Add(run);
            }
            block.Inlines = inlines;
        });
    }

    public static string? GetMarkdown(TextBlock block) => block.GetValue(MarkdownProperty);

    public static void SetMarkdown(TextBlock block, string? value) => block.SetValue(MarkdownProperty, value);
}
