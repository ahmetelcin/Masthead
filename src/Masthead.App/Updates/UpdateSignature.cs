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
    private const string Domain = "masthead-update-v1\n", PluginDomain = "masthead-plugins-v1\n";

    public static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    public static byte[] MessageFor(string hash) => Encoding.UTF8.GetBytes(Domain + hash);

    public static byte[] MessageForPlugins(byte[] catalog) => Encoding.UTF8.GetBytes(PluginDomain + Convert.ToHexStringLower(SHA256.HashData(catalog)));

    /// <summary>Mağazanın eklenti listesi; paketlerin özetleri onun içindedir.</summary>
    public static bool VerifyPlugins(byte[] catalog, string signature, string publicKey) => IsSigned(MessageForPlugins(catalog), signature, publicKey);

    /// <param name="hashText">Yayınlanan <c>.sha256</c> dosyası: özet ve dosyanın adı.</param>
    public static UpdateCheck Verify(string exe, string hashText, string signature, string publicKey)
    {
        string hash = HashFile(exe);
        if (!string.Equals(hash, hashText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(), StringComparison.OrdinalIgnoreCase))
            return UpdateCheck.WrongHash;
        return IsSigned(MessageFor(hash), signature, publicKey) ? UpdateCheck.Valid : UpdateCheck.BadSignature;
    }

    public static byte[] JoinPlugins(byte[] catalog, string signature) => [.. Encoding.ASCII.GetBytes(signature.Trim() + "\n"), .. catalog];

    /// <returns>İmzası tutan liste; tutmazsa <c>null</c>.</returns>
    public static byte[]? OpenPlugins(byte[] file, string publicKey)
    {
        int end = Array.IndexOf(file, (byte)'\n');
        return end is > 0 and < 200 && file[(end + 1)..] is var catalog && VerifyPlugins(catalog, Encoding.ASCII.GetString(file, 0, end), publicKey) ? catalog : null;
    }

    private static bool IsSigned(byte[] message, string signature, string publicKey)
    {
        try
        {
            var signer = new Ed25519Signer();
            signer.Init(false, new Ed25519PublicKeyParameters(Convert.FromBase64String(publicKey)));
            signer.BlockUpdate(message, 0, message.Length);
            return signer.VerifySignature(Convert.FromBase64String(signature.Trim()));
        }
        catch (Exception e) when (e is FormatException or ArgumentException)
        {
            return false;
        }
    }
}
