// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

namespace Payera.Ask.Client.Tests;

public sealed class MoneyTests
{
    [Theory]
    [InlineData("125.50", 12550)]
    [InlineData("0.01", 1)]
    [InlineData("1000", 100000)]
    public void Lira_is_converted_to_kurus(string lira, long kurus) =>
        Assert.Equal(kurus, Money.FromLira(decimal.Parse(lira, System.Globalization.CultureInfo.InvariantCulture)).MinorUnits);

    [Fact]
    public void Fractions_of_a_kurus_are_rejected() =>
        Assert.Throws<ArgumentException>(() => Money.FromLira(1.005m));

    [Fact]
    public void Formats_in_turkish() =>
        Assert.Equal("1.250,50 TL", Money.FromKurus(125050).ToString());
}
