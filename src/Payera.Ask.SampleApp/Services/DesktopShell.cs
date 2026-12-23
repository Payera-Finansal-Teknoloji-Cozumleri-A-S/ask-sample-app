// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Payera.Ask.SampleApp.ViewModels;
using Payera.Ask.SampleApp.Views;

namespace Payera.Ask.SampleApp.Services;

/// <summary>Kaydedilebilecek bir dosya türü: görünen ad ve uzantı (noktasız, ör. "jsonl").</summary>
public sealed record FileFormat(string Name, string Extension);

/// <summary>
/// Pano, dosya kaydetme, tarayıcı ve güncelleme penceresi. Görünüm modelleri Avalonia'yı tanımadan bu arayüzü
/// kullanır; böylece başka bir arayüz çatısına taşınırken yalnızca bu sınıf yeniden yazılır.
/// </summary>
public interface IDesktopShell
{
    /// <summary>Metni panoya koyar.</summary>
    Task CopyTextAsync(string text);

    /// <summary>
    /// Kaydetme penceresini açar; kullanıcı bir dosya seçerse seçtiği türün içeriğini yazar.
    /// </summary>
    /// <returns>Kaydedilen dosyanın yolu (ya da adı); vazgeçildiyse null.</returns>
    Task<string?> SaveTextAsync(string title, string suggestedName, IReadOnlyList<FileFormat> formats, Func<FileFormat, string> content);

    /// <summary>Adresi bilgisayarın varsayılan tarayıcısında açar.</summary>
    Task OpenUrlAsync(string url);

    /// <summary>Güncelleme penceresini ana pencerenin üstünde kipli (modal) açar; pencere kapanınca döner.</summary>
    Task ShowUpdateAsync(UpdateViewModel update);

    /// <summary>Uygulamayı kapatır.</summary>
    void Exit();
}

/// <summary>Avalonia karşılığı: pencerenin panosunu ve dosya seçicisini kullanır.</summary>
public sealed class AvaloniaShell(Func<TopLevel?> topLevel) : IDesktopShell
{
    public async Task CopyTextAsync(string text)
    {
        if (topLevel()?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    public async Task<string?> SaveTextAsync(string title, string suggestedName, IReadOnlyList<FileFormat> formats, Func<FileFormat, string> content)
    {
        if (topLevel()?.StorageProvider is not { } storage)
        {
            return null;
        }

        var types = formats.Select(f => new FilePickerFileType(f.Name) { Patterns = [$"*.{f.Extension}"] }).ToList();
        var result = await storage.SaveFilePickerWithResultAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = formats[0].Extension,
            FileTypeChoices = types,
            SuggestedFileType = types[0],
            ShowOverwritePrompt = true,
        });
        if (result.File is not { } file)
        {
            return null;
        }

        // Tür önce seçilen filtreden, yoksa dosyanın uzantısından anlaşılır.
        var format = formats.FirstOrDefault(f => f.Name == result.SelectedFileType?.Name)
            ?? formats.FirstOrDefault(f => file.Name.EndsWith($".{f.Extension}", StringComparison.OrdinalIgnoreCase))
            ?? formats[0];
        await using (var stream = await file.OpenWriteAsync())
        {
            // Var olan daha uzun bir dosyanın üzerine yazılırken eski içerik sonda kalmasın.
            if (stream.CanSeek)
            {
                stream.SetLength(0);
            }
            await using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
            await writer.WriteAsync(content(format));
        }
        return file.TryGetLocalPath() ?? file.Name;
    }

    public async Task OpenUrlAsync(string url)
    {
        if (topLevel()?.Launcher is { } launcher && Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            await launcher.LaunchUriAsync(uri);
        }
    }

    public async Task ShowUpdateAsync(UpdateViewModel update)
    {
        if (topLevel() is Window owner)
        {
            await new UpdateWindow { DataContext = update }.ShowDialog(owner);
        }
    }

    public void Exit()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }
}
