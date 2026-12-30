using System.Text.RegularExpressions;

namespace Masthead.Sensor;

/// <summary>PawnIO'nun kaldırıcısının Windows'un sürücü deposunda bıraktığı paket.</summary>
internal static class DriverPackage
{
    // Türkçe Windows'ta I ile i ancak böyle eş sayılır.
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>Yönetici yetkisiyle silineceği için hem adı hem içeriği uymalı; Windows'un kendi sürücüleri <c>oem</c> ile başlamaz.</summary>
    /// <param name="name">Paketin <c>Windows\INF</c> içindeki adı.</param>
    /// <param name="inf">Dosyanın içeriği.</param>
    public static bool IsPawn(string name, string inf) =>
        IsAdded(name) && Regex.IsMatch(inf, @"(?<![\w.-])PawnIO\.sys(?![\w.-])", Options);

    private static bool IsAdded(string name) => Regex.IsMatch(name, @"^oem\d+\.inf\z", Options);

    /// <summary>PawnIO hizmetinin bağlı olduğu paketler.</summary>
    /// <param name="owners">Hizmet kaydının <c>Owners</c> değeri.</param>
    /// <param name="folder"><c>Windows\INF</c>.</param>
    public static string[] Find(object? owners, string folder)
    {
        string[] names = owners switch { string[] many => many, string one => [one], _ => [] };
        return [.. names.Where(name => IsAdded(name)
            && File.Exists(Path.Combine(folder, name)) && IsPawn(name, File.ReadAllText(Path.Combine(folder, name))))];
    }
}
