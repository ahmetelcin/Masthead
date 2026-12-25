using System.IO;
using DynamicBaba.App.Logging;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Platform;

/// <summary>Kullanıcı tercihleri dosyası. Okunamayan veya bozuk dosya varsayılanlarla devam eder.</summary>
public sealed class SettingsFile(string path)
{
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DynamicBaba", "settings.json");

    private string? _saved;

    /// <returns>Dosya yoksa veya bozuksa <c>null</c>.</returns>
    public IslandSettings? Load()
    {
        try
        {
            if (!File.Exists(path))
                return null;
            string json = File.ReadAllText(path);
            if (IslandSettings.Parse(json) is { } settings)
            {
                _saved = json;
                return settings;
            }
            FileLog.Write("settings", "Ayar dosyası bozuk, varsayılanlar kullanılıyor");
            File.Copy(path, path + ".bozuk", overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("settings", "Ayarlar okunamadı", e);
        }
        return null;
    }

    public void Save(IslandSettings settings)
    {
        string json = settings.Serialize();
        if (json == _saved)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Yazarken kapanırsa eski dosya sağlam kalsın.
            string temp = path + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, path, overwrite: true);
            _saved = json;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("settings", "Ayarlar kaydedilemedi", e);
        }
    }
}
