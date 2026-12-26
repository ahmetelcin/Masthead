using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DynamicBaba.App.Platform;

/// <summary>
/// Tek bir gizli metin. Windows onu kullanıcının hesabıyla şifreler; dosya başka bilgisayarda veya hesapta açılamaz.
/// </summary>
/// <param name="path">Verilmezse yalnızca bellekte durur.</param>
internal sealed class SecretFile(string? path)
{
    public string? Read()
    {
        try
        {
            return path is not null && File.Exists(path)
                ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;
        }
    }

    /// <returns>Yazılamadıysa <c>false</c>.</returns>
    public bool Write(string? text)
    {
        if (path is null)
            return true;
        try
        {
            if (text is null)
            {
                File.Delete(path);
                return true;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return false;
        }
    }
}
