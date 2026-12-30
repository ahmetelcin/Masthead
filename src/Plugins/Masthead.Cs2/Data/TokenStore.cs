using System.Buffers.Text;
using System.Security.Cryptography;

namespace Masthead.Cs2;

/// <summary>Oyunla paylaşılan rastgele anahtar. Loga ve adaya yazılmaz.</summary>
public static class TokenStore
{
    private const int Bytes = 32, Length = 43;

    public static string LoadOrCreate(string folder)
    {
        string path = Path.Combine(folder, "token");
        if (File.Exists(path) && new FileInfo(path).Length == Length && File.ReadAllText(path) is var saved && Base64Url.IsValid(saved))
            return saved;
        string token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(Bytes));
        Directory.CreateDirectory(folder);
        File.WriteAllText(path, token);
        return token;
    }
}
