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
            if (path is null || !File.Exists(path))
                return null;
            byte[] saved = File.ReadAllBytes(path);
            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(saved, null, DataProtectionScope.CurrentUser));
            }
            catch (CryptographicException)
            {
                // Bir sonraki kayıt üstüne yazacak; açılamayan dosya elde kalsın.
                File.WriteAllBytes(path + ".bozuk", saved);
                return null;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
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
            // Yazarken kapanırsa eski dosya sağlam kalsın.
            File.WriteAllBytes(path + ".tmp", ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser));
            File.Move(path + ".tmp", path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return false;
        }
    }
}
