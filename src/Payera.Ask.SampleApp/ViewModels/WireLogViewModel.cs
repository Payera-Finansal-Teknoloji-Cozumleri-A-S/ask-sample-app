// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Payera.Ask.Client;
using Payera.Ask.SampleApp.Services;

namespace Payera.Ask.SampleApp.ViewModels;

/// <summary>
/// Mesaj trafiği: cihaza giden ve gelen her mesajın ham JSON'u. Kendi istemcinizi yazarken karşılaştırmak
/// ve destek talebine eklemek için; kopyalanabilir, dosyaya kaydedilebilir. Lisans anahtarı maskelenmiş gelir.
/// </summary>
public sealed partial class WireLogViewModel : ViewModelBase
{
    private const int Capacity = 2000;

    private static readonly FileFormat JsonLines = new("JSON Lines (her satır bir mesaj)", "jsonl");
    private static readonly FileFormat PlainText = new("Metin (okunur)", "txt");

    private readonly IDesktopShell _shell;
    private readonly Func<string?> _deviceSerial;

    /// <summary>Bütün mesajlar, geliş sırasıyla (eskiden yeniye). Filtre ve sıra bunun üzerinden uygulanır.</summary>
    private readonly List<WireLogEntry> _all = [];

    /// <summary>Yanıt süresi için gönderilen isteklerin zamanı (MessageId → zaman).</summary>
    private readonly Dictionary<string, DateTimeOffset> _sentAt = [];

    private CancellationTokenSource? _noticeTimer;

    public WireLogViewModel(IDesktopShell shell, Func<string?> deviceSerial)
    {
        _shell = shell;
        _deviceSerial = deviceSerial;
        Entries.CollectionChanged += (_, _) => OnCountsChanged();
    }

    /// <summary>Ekranda görünenler; varsayılan olarak oluş sırasıyla (istek, ara olaylar, sonuç alt alta).</summary>
    public ObservableCollection<WireLogEntry> Entries { get; } = [];

    public bool IsEmpty => _all.Count == 0;
    public bool HasEntries => Entries.Count > 0;
    public bool NothingMatches => _all.Count > 0 && Entries.Count == 0;

    /// <summary>"40 / 120 mesaj" ya da "120 mesaj".</summary>
    public string CountText => Entries.Count == _all.Count
        ? $"{_all.Count} mesaj"
        : $"{Entries.Count} / {_all.Count} mesaj";

    /// <summary>Kapalıyken 30 sn'de bir giden PING/PONG mesajları gizlenir.</summary>
    [ObservableProperty]
    public partial bool ShowHeartbeats { get; set; }

    /// <summary>Mesajlar girintili (okunur) JSON olarak gösterilir.</summary>
    [ObservableProperty]
    public partial bool IsPretty { get; set; } = true;

    /// <summary>Açıkken en yeni mesaj en üstte; kapalıyken (varsayılan) oluş sırasıyla, en yeni en altta.</summary>
    [ObservableProperty]
    public partial bool NewestFirst { get; set; }

    /// <summary>Tür, MessageId ya da içerikte geçen metin.</summary>
    [ObservableProperty]
    public partial string Filter { get; set; } = "";

    /// <summary>Kopyalama ve kaydetmenin kısa geri bildirimi; birkaç saniye sonra kaybolur.</summary>
    [ObservableProperty]
    public partial string? Notice { get; set; }

    public void Add(WireMessage message)
    {
        var entry = new WireLogEntry(message, LatencyOf(message));
        _all.Add(entry);
        if (_all.Count > Capacity)
        {
            var oldest = _all[0];
            _all.RemoveAt(0);
            Entries.Remove(oldest);
        }
        if (IsVisible(entry))
        {
            if (NewestFirst)
            {
                Entries.Insert(0, entry);
            }
            else
            {
                Entries.Add(entry);
            }
        }
        OnCountsChanged();
    }

    partial void OnShowHeartbeatsChanged(bool value) => Refilter();

    partial void OnNewestFirstChanged(bool value) => Refilter();

    partial void OnFilterChanged(string value) => Refilter();

    // ------------------------------------------------------------------ Komutlar

    /// <summary>Görünen mesajları, eskiden yeniye, okunur metin olarak panoya koyar.</summary>
    [RelayCommand(CanExecute = nameof(HasEntries))]
    private async Task CopyAllAsync()
    {
        if (Entries.Count == 0)
        {
            return;
        }
        await _shell.CopyTextAsync(ToText(Visible()));
        Show($"{Entries.Count} mesaj panoya kopyalandı.");
    }

    /// <summary>Tek mesajın JSON'unu (biçimli gösterim açıksa girintili) panoya koyar.</summary>
    [RelayCommand]
    private async Task CopyEntryAsync(WireLogEntry? entry)
    {
        if (entry is null)
        {
            return;
        }
        await _shell.CopyTextAsync(IsPretty ? entry.PrettyJson : entry.Json);
        Show($"{entry.Type} mesajı panoya kopyalandı.");
    }

    /// <summary>Görünen mesajları dosyaya kaydeder: JSON Lines (araçlarla işlenir) ya da okunur metin.</summary>
    [RelayCommand(CanExecute = nameof(HasEntries))]
    private async Task ExportAsync()
    {
        if (Entries.Count == 0)
        {
            return;
        }
        var entries = Visible();
        var serial = _deviceSerial() is { Length: > 0 } s ? $"-{s}" : "";
        var name = $"ask-mesaj-trafigi{serial}-{DateTime.Now:yyyyMMdd-HHmmss}";
        var path = await _shell.SaveTextAsync(
            "Mesaj trafiğini kaydet",
            name,
            [JsonLines, PlainText],
            format => format == JsonLines ? ToJsonLines(entries) : ToText(entries));
        if (path is not null)
        {
            Show($"{entries.Count} mesaj kaydedildi: {path}");
        }
    }

    [RelayCommand]
    private void Clear()
    {
        _all.Clear();
        _sentAt.Clear();
        Entries.Clear();
        OnCountsChanged();
    }

    // ------------------------------------------------------------------ Dışa aktarma biçimleri

    /// <summary>Her satır bir mesaj: <c>{"Time":"...","Direction":"Sent","Message":{...}}</c>. Eskiden yeniye.</summary>
    internal static string ToJsonLines(IEnumerable<WireLogEntry> entries)
    {
        var builder = new StringBuilder();
        foreach (var entry in entries)
        {
            var line = new JsonObject
            {
                ["Time"] = entry.Timestamp.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture),
                ["Direction"] = entry.IsSent ? "Sent" : "Received",
                ["Message"] = entry.Node?.DeepClone() ?? JsonValue.Create(entry.Json),
            };
            builder.Append(line.ToJsonString(WireLogEntry.Compact)).Append('\n');
        }
        return builder.ToString();
    }

    /// <summary>Okunur metin: başlık, sonra her mesaj için zaman, yön, tür ve girintili JSON.</summary>
    internal string ToText(IReadOnlyList<WireLogEntry> entries)
    {
        var builder = new StringBuilder()
            .AppendLine($"Payera ASK Örnek Uygulama {ProductInfo.Version} · mesaj trafiği")
            .AppendLine($"Cihaz: {_deviceSerial() ?? "-"} · Kaydedildi: {DateTime.Now:yyyy-MM-dd HH:mm:ss} · {entries.Count} mesaj")
            .AppendLine(new string('-', 72));
        foreach (var entry in entries)
        {
            builder.Append(entry.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
                .Append("  ").Append(entry.IsSent ? "HSU → ASK" : "ASK → HSU")
                .Append("  ").Append(entry.Type);
            if (entry.MessageId is { } id)
            {
                builder.Append("  #").Append(id);
            }
            if (entry.Latency is { } latency)
            {
                builder.Append("  (").Append(latency).Append(')');
            }
            builder.AppendLine().AppendLine(entry.PrettyJson).AppendLine();
        }
        return builder.ToString();
    }

    // ------------------------------------------------------------------ Yardımcılar

    /// <summary>Görünenler eskiden yeniye (kayıt ve kopyada olaylar oluş sırasıyla okunur).</summary>
    private List<WireLogEntry> Visible() => _all.Where(IsVisible).ToList();

    private void Refilter()
    {
        Entries.Clear();
        foreach (var entry in NewestFirst ? Enumerable.Reverse(_all).Where(IsVisible) : _all.Where(IsVisible))
        {
            Entries.Add(entry);
        }
        OnCountsChanged();
    }

    private bool IsVisible(WireLogEntry entry) =>
        (ShowHeartbeats || !entry.IsHeartbeat) &&
        (string.IsNullOrWhiteSpace(Filter) || entry.Matches(Filter.Trim()));

    /// <summary>Gelen mesajın, aynı MessageId ile giden istekten bu yana geçen süresi.</summary>
    private string? LatencyOf(WireMessage message)
    {
        var id = WireLogEntry.ReadMessageId(message.Json);
        if (id is null)
        {
            return null;
        }
        if (message.Direction == WireDirection.Sent)
        {
            _sentAt[id] = message.Timestamp;
            if (_sentAt.Count > Capacity)
            {
                _sentAt.Remove(_sentAt.MinBy(p => p.Value).Key);
            }
            return null;
        }
        if (!_sentAt.TryGetValue(id, out var sent))
        {
            return null;
        }
        var elapsed = message.Timestamp - sent;
        return elapsed.TotalSeconds < 1
            ? $"{elapsed.TotalMilliseconds:0} ms"
            : $"{elapsed.TotalSeconds.ToString("0.0", CultureInfo.GetCultureInfo("tr-TR"))} sn";
    }

    private void OnCountsChanged()
    {
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasEntries));
        OnPropertyChanged(nameof(NothingMatches));
        OnPropertyChanged(nameof(CountText));
        CopyAllCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Geri bildirimi gösterir ve birkaç saniye sonra kaldırır.</summary>
    private async void Show(string text)
    {
        _noticeTimer?.Cancel();
        var timer = _noticeTimer = new CancellationTokenSource();
        Notice = text;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(4), timer.Token);
            Notice = null;
        }
        catch (TaskCanceledException)
        {
            // Yeni bir bildirim geldi; onu o kaldıracak.
        }
    }
}

/// <summary>Günlükteki bir mesaj.</summary>
public sealed class WireLogEntry
{
    internal static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private string? _pretty;

    public WireLogEntry(WireMessage message, string? latency = null)
    {
        Timestamp = message.Timestamp;
        IsSent = message.Direction == WireDirection.Sent;
        Json = message.Json;
        Latency = latency;
        try
        {
            Node = JsonNode.Parse(message.Json) as JsonObject;
        }
        catch (JsonException)
        {
            Node = null;
        }
        Type = Node?["Type"]?.GetValueKind() == JsonValueKind.String ? Node["Type"]!.GetValue<string>() : "?";
        MessageId = Node?["MessageId"]?.GetValueKind() == JsonValueKind.String ? Node["MessageId"]!.GetValue<string>() : null;
    }

    public DateTimeOffset Timestamp { get; }
    public string Time => Timestamp.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
    public bool IsSent { get; }
    public string Direction => IsSent ? "Giden" : "Gelen";
    public string Type { get; }
    public string? MessageId { get; }
    public string MessageIdText => MessageId is null ? "" : $"#{MessageId}";

    /// <summary>Gelen yanıtın, isteğin gidişinden bu yana süresi (ör. "84 ms"); yoksa boş.</summary>
    public string? Latency { get; }
    public bool HasLatency => Latency is not null;

    /// <summary>Teldeki haliyle tek satır JSON.</summary>
    public string Json { get; }

    /// <summary>Girintili JSON; ilk istendiğinde üretilir.</summary>
    public string PrettyJson => _pretty ??= Node?.ToJsonString(Indented) ?? Json;

    internal JsonObject? Node { get; }

    public bool IsHeartbeat => Type is "PING" or "PONG";

    internal bool Matches(string text) =>
        Type.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        (MessageId?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false) ||
        Json.Contains(text, StringComparison.OrdinalIgnoreCase);

    internal static string? ReadMessageId(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty("MessageId", out var id) && id.ValueKind == JsonValueKind.String
                ? id.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
