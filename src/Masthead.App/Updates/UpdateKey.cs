namespace Masthead.App.Updates;

internal static class UpdateKey
{
    // Ed25519 açık anahtarı (base64). tools/MastheadSign'ın keygen komutu yazar.
    // Boşken hiçbir güncelleme doğrulanamaz; ada güncelleme aramaz.
    public const string PublicKey = "DCaREO4rtzYbOi5mvH52oOaXDG13HuCT1t5c9gD7SH0=";
}
