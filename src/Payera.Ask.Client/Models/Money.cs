// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Globalization;

namespace Payera.Ask.Client;

/// <summary>
/// Para tutarı. Cihaza her zaman en küçük birimle (kuruş) gider; kayan nokta hatası olmaz.
/// </summary>
/// <example>
/// <code>
/// Money.FromLira(125.50m)   // 12550 kuruş
/// Money.FromKurus(12550)    // aynı tutar
/// </code>
/// </example>
/// <param name="MinorUnits">En küçük birim (TL için kuruş).</param>
/// <param name="CurrencyCode">ISO 4217 sayısal para birimi kodu. TL: <c>949</c>.</param>
public readonly record struct Money(long MinorUnits, string CurrencyCode)
{
    /// <summary>Türk lirasının ISO 4217 sayısal kodu.</summary>
    public const string TurkishLira = "949";

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Kuruş cinsinden TL tutarı.</summary>
    public static Money FromKurus(long kurus) => new(kurus, TurkishLira);

    /// <summary>TL tutarı. Kuruştan küçük basamak kabul edilmez (125.505 hatadır).</summary>
    /// <exception cref="ArgumentException">Tutarda ikiden fazla ondalık basamak var.</exception>
    public static Money FromLira(decimal lira)
    {
        var kurus = lira * 100;
        if (kurus != decimal.Truncate(kurus))
        {
            throw new ArgumentException($"Tutar en fazla iki ondalık basamak içerebilir: {lira}", nameof(lira));
        }
        return FromKurus(decimal.ToInt64(kurus));
    }

    /// <summary>Ana birim cinsinden değer (TL).</summary>
    public decimal Major => MinorUnits / 100m;

    /// <summary>Örnek: <c>1.250,50 TL</c>.</summary>
    public override string ToString() =>
        CurrencyCode is null or TurkishLira
            ? Major.ToString("N2", Turkish) + " TL"
            : Major.ToString("N2", Turkish) + $" ({CurrencyCode})";
}
