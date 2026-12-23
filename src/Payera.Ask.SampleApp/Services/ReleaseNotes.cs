// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace Payera.Ask.SampleApp.Services;

/// <summary>Sürüm notundaki bir satırın türü.</summary>
public enum NoteKind
{
    /// <summary>Ara başlık (<c>## Kütüphane</c>).</summary>
    Heading,
    /// <summary>Düz paragraf.</summary>
    Paragraph,
    /// <summary>Madde (<c>- ...</c>).</summary>
    Bullet,
}

/// <summary>Sürüm notunun bir satırı: başlık, paragraf ya da madde.</summary>
public sealed record NoteLine(NoteKind Kind, string Text)
{
    public bool IsHeading => Kind == NoteKind.Heading;
    public bool IsParagraph => Kind == NoteKind.Paragraph;
    public bool IsBullet => Kind == NoteKind.Bullet;
}

/// <summary>Satır içi parça: düz metin, <c>`kod`</c> ya da <c>**kalın**</c>.</summary>
public sealed record NoteSpan(string Text, bool IsCode = false, bool IsBold = false);

/// <summary>
/// Sürüm notunu (GitHub'daki sürümün metni; CHANGELOG.md'deki bölümün aynısı) ekranda gösterilecek satırlara böler.
/// CHANGELOG'da kullanılan Markdown yeter: maddeler, ara başlıklar, paragraflar, satır içinde kod ve kalın.
/// </summary>
public static partial class ReleaseNotes
{
    public static IReadOnlyList<NoteLine> Parse(string? markdown)
    {
        var lines = new List<NoteLine>();
        var open = false; // Son satır sürdürülebilir mi: boş satır, çizgi ya da başlık kapatır.
        foreach (var raw in (markdown ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || Rule().IsMatch(line))
            {
                open = false;
            }
            else if (Heading().Match(line) is { Success: true } heading)
            {
                lines.Add(new NoteLine(NoteKind.Heading, heading.Groups[1].Value));
                open = false;
            }
            else if (Bullet().Match(line) is { Success: true } bullet)
            {
                lines.Add(new NoteLine(NoteKind.Bullet, bullet.Groups[1].Value));
                open = true;
            }
            else if (open)
            {
                // Markdown'da alt satıra bölünmüş cümle aynı madde ya da paragrafın devamıdır.
                lines[^1] = lines[^1] with { Text = $"{lines[^1].Text} {line}" };
            }
            else
            {
                lines.Add(new NoteLine(NoteKind.Paragraph, line));
                open = true;
            }
        }
        return lines;
    }

    /// <summary>Satırı düz metin, kod ve kalın parçalarına böler; bağlantının yalnızca metni kalır.</summary>
    public static IReadOnlyList<NoteSpan> Spans(string text)
    {
        var spans = new List<NoteSpan>();
        var position = 0;
        foreach (Match match in Inline().Matches(text))
        {
            if (match.Index > position)
            {
                spans.Add(new NoteSpan(text[position..match.Index]));
            }
            spans.Add(match.Groups["code"].Success ? new NoteSpan(match.Groups["code"].Value, IsCode: true)
                : match.Groups["bold"].Success ? new NoteSpan(match.Groups["bold"].Value.Replace("`", ""), IsBold: true)
                : new NoteSpan(match.Groups["link"].Value));
            position = match.Index + match.Length;
        }
        if (position < text.Length)
        {
            spans.Add(new NoteSpan(text[position..]));
        }
        return spans;
    }

    [GeneratedRegex(@"^#{1,6}\s+(.+?)\s*#*$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^(?:[-*+]|\d+[.)])\s+(.+)$")]
    private static partial Regex Bullet();

    [GeneratedRegex(@"^(?:-{3,}|\*{3,}|_{3,})$")]
    private static partial Regex Rule();

    [GeneratedRegex(@"`(?<code>[^`]+)`|\*\*(?<bold>.+?)\*\*|\[(?<link>[^\]]+)\]\([^)\s]+\)")]
    private static partial Regex Inline();
}
