using System.Security.Cryptography;

namespace Masthead.ClaudeCode;

/// <summary>Claude Code ile ada arasındaki gizli anahtar; ilk "Bağla"da eklentinin veri klasöründe oluşur.</summary>
public static class TokenFile
{
    private const int Length = 64;

    public static string? Read(string folder)
    {
        try
        {
            string path = Path.Combine(folder, "token");
            string? token = File.Exists(path) ? File.ReadAllText(path).Trim() : null;
            return token is { Length: Length } && token.All(char.IsAsciiHexDigit) ? token : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string Ensure(string folder)
    {
        if (Read(folder) is { } existing)
            return existing;
        Directory.CreateDirectory(folder);
        string token = RandomNumberGenerator.GetHexString(Length, lowercase: true);
        File.WriteAllText(Path.Combine(folder, "token"), token);
        return token;
    }
}
