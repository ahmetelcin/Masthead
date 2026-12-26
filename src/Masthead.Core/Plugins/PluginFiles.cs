using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Masthead.Core.Plugins;

/// <summary>
/// Eklentinin klasöründeki bütün dosyaların ortak özeti. Kapatılana kadar dosyaları açık tutar: özet alındıktan sonra,
/// eklenti çalışırken değiştirilemezler.
/// </summary>
internal sealed class PluginFiles : IDisposable
{
    private readonly List<FileStream> _open = [];

    /// <param name="folder">Eklentinin klasörü.</param>
    public PluginFiles(string folder)
    {
        try
        {
            // Gizli dosyalar da sayılır; varsayılan onları atlar.
            var all = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false };
            using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Span<byte> length = stackalloc byte[sizeof(long)];
            foreach (string name in Directory.EnumerateFiles(folder, "*", all).Select(f => Path.GetRelativePath(folder, f)).Order(StringComparer.Ordinal))
            {
                var file = new FileStream(Path.Combine(folder, name), FileMode.Open, FileAccess.Read, FileShare.Read);
                _open.Add(file);
                // Adlar ve içerikler birbirine karışmasın diye ikisinin de boyu sabittir.
                sum.AppendData(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
                BinaryPrimitives.WriteInt64LittleEndian(length, file.Length);
                sum.AppendData(length);
                sum.AppendData(SHA256.HashData(file));
            }
            Hash = Convert.ToHexString(sum.GetHashAndReset());
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public string Hash { get; }

    public void Dispose() => _open.ForEach(f => f.Dispose());
}
