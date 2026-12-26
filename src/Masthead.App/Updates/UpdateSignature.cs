using System.IO;
using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace Masthead.App.Updates;

internal enum UpdateCheck { Valid, WrongHash, BadSignature }

/// <summary>
/// İndirilen exe'nin özeti ve imzası. .NET'te Ed25519 yoktur. İmza dosyanın SHA-256 özetini kapsar;
/// büyük dosya belleğe alınmaz.
/// </summary>
internal static class UpdateSignature
{
    /// <summary>Aynı anahtarla başka amaçla atılmış bir imza güncelleme yerine geçemesin.</summary>
    private const string Domain = "masthead-update-v1\n";

    public static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    public static byte[] MessageFor(string hash) => Encoding.UTF8.GetBytes(Domain + hash);

    /// <param name="hashText">Yayınlanan <c>.sha256</c> dosyası: özet ve dosyanın adı.</param>
    public static UpdateCheck Verify(string exe, string hashText, string signature, string publicKey)
    {
        string hash = HashFile(exe);
        if (!string.Equals(hash, hashText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(), StringComparison.OrdinalIgnoreCase))
            return UpdateCheck.WrongHash;
        try
        {
            var signer = new Ed25519Signer();
            signer.Init(false, new Ed25519PublicKeyParameters(Convert.FromBase64String(publicKey)));
            byte[] message = MessageFor(hash);
            signer.BlockUpdate(message, 0, message.Length);
            return signer.VerifySignature(Convert.FromBase64String(signature.Trim())) ? UpdateCheck.Valid : UpdateCheck.BadSignature;
        }
        catch (Exception e) when (e is FormatException or ArgumentException)
        {
            return UpdateCheck.BadSignature;
        }
    }
}
