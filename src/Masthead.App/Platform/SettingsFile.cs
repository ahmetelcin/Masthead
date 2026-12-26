using System.IO;
using Masthead.App.Logging;
using Masthead.Core.State;

namespace Masthead.App.Platform;

/// <summary>Kullanıcı tercihleri dosyası. Okunamayan veya bozuk dosya varsayılanlarla devam eder.</summary>
public sealed class SettingsFile(string path)
{
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Masthead", "settings.json");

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
            FileLog.Write("settings", "The settings file is broken, using defaults");
            File.Copy(path, path + ".bozuk", overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("settings", "Couldn't read the settings", e);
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
            FileLog.Write("settings", "Couldn't save the settings", e);
        }
    }
}
