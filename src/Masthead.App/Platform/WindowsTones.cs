using System.IO;
using System.Text.Json;
using Masthead.App.Logging;
using Microsoft.Win32;

namespace Masthead.App.Platform;

/// <summary>
/// Windows'un standart bildirim seslerini "Yok" yapar ve geri koyar. Arama ve alarm seslerine, kendi sesini
/// çalan uygulamalara dokunmaz. Eski sesler önce dosyaya yazılır ki ada çökse de sonraki açılışta geri gelsin.
/// </summary>
internal static class WindowsTones
{
    private static readonly string[] Events = ["Notification.Default", "Notification.IM", "Notification.Mail", "Notification.Reminder", "Notification.SMS"];

    private static readonly Lock Gate = new();
    private static string? _backup;
    private static bool _silent, _closed;

    /// <summary>Önceki çalışmadan kalan sesleri geri koyar.</summary>
    /// <param name="backup">Eski seslerin saklandığı dosya; <c>null</c> ise Windows'a hiç dokunulmaz.</param>
    public static void Start(string? backup)
    {
        lock (Gate)
        {
            _backup = backup;
            Restore();
        }
    }

    /// <returns>Windows'un bildirim sesi şu an çalmıyor; ada kendi sesini çalabilir.</returns>
    public static bool Set(bool silent)
    {
        lock (Gate)
        {
            if (_backup is null || _closed)
                return false;
            if (silent && !_silent)
                _silent = Silence();
            else if (!silent && _silent)
                Restore();
            return _silent;
        }
    }

    /// <summary>Sesleri geri koyar ve bir daha susturmaz. Ada kapanırken veya çökerken çağrılır.</summary>
    public static void Release()
    {
        lock (Gate)
        {
            _closed = true;
            Restore();
        }
    }

    public static void Reopen()
    {
        lock (Gate)
            _closed = false;
    }

    private static bool Silence()
    {
        try
        {
            var saved = Saved();
            foreach (string name in Events)
            {
                // Kullanıcının zaten "Yok" yaptığı ses öyle kalır.
                if (Read(name) is { Length: > 0 } sound)
                    saved[name] = sound;
            }
            File.WriteAllText(_backup!, JsonSerializer.Serialize(saved));
            foreach (string name in saved.Keys)
                Write(name, "");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            FileLog.Write("tones", $"Couldn't silence the Windows notification sound: {e.Message}");
            Restore();
            return false;
        }
    }

    private static void Restore()
    {
        _silent = false;
        if (_backup is null || !File.Exists(_backup))
            return;
        try
        {
            foreach (var (name, sound) in Saved())
            {
                // Bu arada kullanıcı başka ses seçtiyse onunki kalır.
                if (Events.Contains(name) && Read(name) is "")
                    Write(name, sound);
            }
            File.Delete(_backup);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            FileLog.Write("tones", $"Couldn't restore the Windows notification sound: {e.Message}");
        }
    }

    private static Dictionary<string, string> Saved()
    {
        try
        {
            return File.Exists(_backup) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_backup)) ?? [] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string Path(string name) => $@"AppEvents\Schemes\Apps\.Default\{name}\.Current";

    private static string? Read(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Path(name));
        return key?.GetValue(null, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
    }

    private static void Write(string name, string sound)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Path(name), writable: true);
        key?.SetValue(null, sound, sound.Contains('%', StringComparison.Ordinal) ? RegistryValueKind.ExpandString : RegistryValueKind.String);
    }
}
