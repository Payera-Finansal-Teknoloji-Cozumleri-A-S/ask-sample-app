// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

namespace Payera.Ask.Client.Tests;

/// <summary>Ürün kimliğinin Directory.Build.props'tan derlemeye doğru taşındığını doğrular.</summary>
public sealed class ProductInfoTests
{
    [Fact]
    public void Version_is_major_minor_patch() =>
        Assert.Matches(@"^\d+\.\d+\.\d+$", ProductInfo.Version);

    [Fact]
    public void Company_is_embedded() =>
        Assert.Equal("PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş.", ProductInfo.Company);
}
