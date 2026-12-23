// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

namespace Payera.Ask.Client;

/// <summary>
/// Entegratör kimliği. Payera'nın size verdiği istemci kimliği ve lisans anahtarı.
/// Cihaz, bağlantının ilk mesajında (<c>HELLO</c>) bunları doğrular.
/// </summary>
/// <param name="ClientId">İstemci kimliği. Örnek: <c>acme-pos</c>.</param>
/// <param name="LicenseKey">Lisans anahtarı. Günlüklere yazılmaz.</param>
public sealed record AskCredentials(string ClientId, string LicenseKey)
{
    /// <summary>Lisans anahtarı yanlışlıkla günlüğe düşmesin diye gizlenir.</summary>
    public override string ToString() => $"AskCredentials {{ ClientId = {ClientId}, LicenseKey = *** }}";
}
