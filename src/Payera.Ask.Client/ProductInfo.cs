// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Reflection;

namespace Payera.Ask.Client;

/// <summary>
/// Ürün kimliği: sürüm, ürün adı, şirket. Değerler <c>Directory.Build.props</c>'tan
/// derleme sırasında gelir; burada elle yazılmaz.
/// </summary>
/// <example>
/// <code>
/// Console.WriteLine($"{ProductInfo.Product} {ProductInfo.Version}");
/// // Payera ASK Örnek Harici Satış Uygulaması 1.0.0
/// </code>
/// </example>
public static class ProductInfo
{
    private static readonly Assembly Assembly = typeof(ProductInfo).Assembly;

    /// <summary>Sürüm. Örnek: <c>1.0.0</c>.</summary>
    public static string Version { get; } =
        Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>Ürün adı.</summary>
    public static string Product { get; } =
        Assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? "Payera ASK";

    /// <summary>Ürünün sahibi şirket.</summary>
    public static string Company { get; } =
        Assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? "";

    /// <summary>Telif metni.</summary>
    public static string Copyright { get; } =
        Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? "";

    /// <summary>
    /// Sürümlerin yayımlandığı depo (GitHub). Yeni sürümler ve sürüm notları bu adresin <c>/releases</c> sayfasındadır.
    /// </summary>
    public static string RepositoryUrl { get; } =
        Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "RepositoryUrl")?.Value ?? "";
}
