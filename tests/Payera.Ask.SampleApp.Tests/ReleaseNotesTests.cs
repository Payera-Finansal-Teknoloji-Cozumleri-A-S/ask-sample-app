// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using Payera.Ask.SampleApp.Services;

namespace Payera.Ask.SampleApp.Tests;

/// <summary>Sürüm notu (CHANGELOG.md bölümü) güncelleme penceresinde gösterilecek satırlara bölünür.</summary>
public sealed class ReleaseNotesTests
{
    [Fact]
    public void Bullets_become_separate_lines()
    {
        var lines = ReleaseNotes.Parse("- Birinci madde.\r\n- İkinci madde `kod` ile.\r\n* Üçüncü\r\n1. Dördüncü\r\n");

        Assert.Equal(
            [
                new NoteLine(NoteKind.Bullet, "Birinci madde."),
                new NoteLine(NoteKind.Bullet, "İkinci madde `kod` ile."),
                new NoteLine(NoteKind.Bullet, "Üçüncü"),
                new NoteLine(NoteKind.Bullet, "Dördüncü"),
            ],
            lines);
    }

    /// <summary>1.0.0'ın notundaki gibi: giriş paragrafı, ara başlıklar ve altlarında maddeler.</summary>
    [Fact]
    public void Paragraphs_and_headings_are_kept_in_order()
    {
        var lines = ReleaseNotes.Parse("""
            İlk sürüm. Cihazda ASK 0.2.3
            veya üstü gerekir.

            ### Kütüphane

            - .NET 8+ ve .NET Framework 4.6.2+
              (WinForms, WPF).
            ---
            Örnek uygulama (Windows ve macOS)

            - Cihaza bağlanma.
            """);

        Assert.Equal(
            [
                new NoteLine(NoteKind.Paragraph, "İlk sürüm. Cihazda ASK 0.2.3 veya üstü gerekir."),
                new NoteLine(NoteKind.Heading, "Kütüphane"),
                new NoteLine(NoteKind.Bullet, ".NET 8+ ve .NET Framework 4.6.2+ (WinForms, WPF)."),
                new NoteLine(NoteKind.Paragraph, "Örnek uygulama (Windows ve macOS)"),
                new NoteLine(NoteKind.Bullet, "Cihaza bağlanma."),
            ],
            lines);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \r\n\r\n ")]
    public void Empty_notes_have_no_lines(string? notes) =>
        Assert.Empty(ReleaseNotes.Parse(notes));

    [Fact]
    public void Inline_code_bold_and_links_are_split_into_spans()
    {
        var spans = ReleaseNotes.Spans("Yeni sabit `AskOperations.PreAuthVoid` **ASK 1.0.7** ister; bkz. [README](README.md#sürümler).");

        Assert.Equal(
            [
                new NoteSpan("Yeni sabit "),
                new NoteSpan("AskOperations.PreAuthVoid", IsCode: true),
                new NoteSpan(" "),
                new NoteSpan("ASK 1.0.7", IsBold: true),
                new NoteSpan(" ister; bkz. "),
                new NoteSpan("README"),
                new NoteSpan("."),
            ],
            spans);
    }

    [Fact]
    public void Plain_text_is_one_span()
    {
        Assert.Equal([new NoteSpan("Tutar 1.250,50 * 2 = 2.501,00")], ReleaseNotes.Spans("Tutar 1.250,50 * 2 = 2.501,00"));
        Assert.Empty(ReleaseNotes.Spans(""));
    }
}
