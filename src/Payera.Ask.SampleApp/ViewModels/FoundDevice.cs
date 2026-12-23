// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using CommunityToolkit.Mvvm.Input;
using Payera.Ask.Client.Discovery;

namespace Payera.Ask.SampleApp.ViewModels;

/// <summary>Ağda bulunan bir cihazın listedeki satırı. Basınca IP ve port bağlantı formuna yazılır.</summary>
public sealed class FoundDevice(DiscoveredDevice device, Action<DiscoveredDevice> use)
{
    public DiscoveredDevice Device { get; } = device;

    public string Title { get; } = TitleOf(device);

    public string Detail { get; } = $"{device.Host}:{device.SocketPort}" + (device.AskVersion is { } version ? $"  ·  ASK {version}" : "");

    public IRelayCommand UseCommand { get; } = new RelayCommand(() => use(device));

    /// <summary>Model ve seri numarası; ikisi de yoksa IP adresi.</summary>
    public static string TitleOf(DiscoveredDevice device) => (device.Model, device.Serial) switch
    {
        ({ } model, { } serial) => $"{model} {serial}",
        (null, { } serial) => serial,
        ({ } model, null) => model,
        _ => device.Host,
    };
}
