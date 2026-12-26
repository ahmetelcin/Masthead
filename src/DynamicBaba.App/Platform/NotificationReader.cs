using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Notifications;
using Microsoft.Win32;
using Windows.ApplicationModel;
using Windows.Storage.Streams;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace DynamicBaba.App.Platform;

/// <summary>Bildirim merkezindeki bildirimleri okur, siler ve açar. Aynı anda tek işte kullanılmalı.</summary>
internal sealed class NotificationReader : IDisposable
{
    private const string ToastBinding = "ToastGeneric";
    private const int MaxReplies = 100;

    private sealed record Entry(AppNotice Notice, Action? Open, IReadOnlyList<Action> Buttons, Func<string, bool>? Reply);

    private readonly UserNotificationListener _listener = UserNotificationListener.Current;
    private readonly ToastStore? _store = ToastStore.Open();
    private readonly ToastActivator _activator = new();
    private readonly Dictionary<string, IslandIcon?> _icons = [];
    private Dictionary<uint, Entry> _entries = [];
    /// <summary>Kullanıcı yazarken Windows'tan kalkan bildirim de yanıtlanabilsin.</summary>
    private readonly Dictionary<uint, Func<string, bool>> _replies = [];

    /// <summary>Değişiklik ucuza sorulabiliyor; yoksa liste arada bir baştan okunmalı.</summary>
    public bool CanWatch => _store is not null;

    public bool Changed() => _store?.Changed() ?? true;

    public IReadOnlyList<RecentToast> Recent(TimeSpan age) => _store?.Recent(age) ?? [];

    public async Task<bool> RequestAccessAsync()
    {
        if (_listener.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed)
            return true;
        // İzin sorusu yalnızca arayüz thread'inden açılabilir.
        var answer = await Application.Current.Dispatcher.InvokeAsync(() => _listener.RequestAccessAsync().AsTask()).Task.Unwrap();
        return answer == UserNotificationListenerAccessStatus.Allowed;
    }

    public async Task<IReadOnlyList<AppNotice>> ReadAsync()
    {
        var next = new Dictionary<uint, Entry>();
        foreach (var n in await _listener.GetNotificationsAsync(NotificationKinds.Toast).OnPool())
        {
            // Okunmuş bildirim değişmez; yenisi yeni numarayla gelir.
            if (_entries.TryGetValue(n.Id, out var known) || (known = Read(n)) is not null)
                next[n.Id] = known;
        }
        _entries = next;
        if (_replies.Count > MaxReplies)
            _replies.Clear();
        foreach (var (id, entry) in next)
        {
            if (entry.Reply is not null)
                _replies[id] = entry.Reply;
        }
        return [.. next.Values.Select(e => e.Notice)];
    }

    /// <summary>Bildirimi Windows'un listesinden de siler.</summary>
    public void Remove(uint id)
    {
        try
        {
            _listener.RemoveNotification(id);
        }
        catch (Exception e) when (e is COMException or ArgumentException)
        {
            // Bu arada kendiliğinden kalkmış.
        }
    }

    public void Open(uint id) => _entries.GetValueOrDefault(id)?.Open?.Invoke();

    public void Press(uint id, int button)
    {
        if (_entries.TryGetValue(id, out var entry) && button >= 0 && button < entry.Buttons.Count)
            entry.Buttons[button]();
    }

    /// <returns>Uygulama yazıyı almadıysa <c>false</c>.</returns>
    public bool Reply(uint id, string text) => _replies.TryGetValue(id, out var send) && send(text);

    private Entry? Read(UserNotification source)
    {
        IReadOnlyList<string> lines;
        AppInfo? info = null;
        string name = "", appId = "";
        try
        {
            lines = [.. source.Notification.Visual.GetBinding(ToastBinding)?.GetTextElements().Select(t => t.Text.Trim()).Where(t => t.Length > 0) ?? []];
        }
        catch (COMException)
        {
            return null; // Okurken silinmiş.
        }
        try
        {
            info = source.AppInfo;
            appId = info.AppUserModelId;
            name = info.DisplayInfo.DisplayName;
        }
        catch (Exception) // AppInfo kaydı bozuk uygulamalarda çok farklı hatalar verir.
        {
            // Uygulamanın kimliği veritabanından bilinir.
        }

        var stored = _store?.Read(source.Id);
        if (stored is { AppId.Length: > 0 } s)
            appId = s.AppId;
        if (name.Length == 0)
            name = RegistryValue(appId, "DisplayName") ?? ShellApp.Describe(appId).Name;
        if (!_icons.TryGetValue(appId, out var icon))
            _icons[appId] = icon = ReadIcon(appId, info);

        string? package = PackageFolder(info);
        var toast = stored is { } t ? ToastXml.Parse(t.Xml) : ToastXml.Empty;
        var open = _activator.Resolve(appId, toast.Launch, package);
        var buttons = toast.Buttons.Select(b => (b.Label, Press: _activator.Resolve(appId, b, package))).Where(b => b.Press is not null).ToArray();
        var reply = _activator.Resolve(appId, toast.Reply, package);
        return new Entry(
            new AppNotice(source.Id, new NoticeApp(appId, name), lines.Count > 0 ? lines[0] : "", string.Join(" ", lines.Skip(1)), source.CreationTime,
                icon, open is not null, [.. buttons.Select(b => b.Label)], reply is null ? null : toast.Reply!.Placeholder,
                toast.PlaysStandardSound && !IsSilenced(appId)),
            open, [.. buttons.Select(b => b.Press!)], reply);
    }

    /// <summary>Windows ayarlarında bu uygulamanın bildirim sesi kapatılmış.</summary>
    private static bool IsSilenced(string appId)
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\{appId}");
        return key?.GetValue("SoundFile") is "";
    }

    private static string? PackageFolder(AppInfo? info)
    {
        try
        {
            return info?.Package?.InstalledLocation.Path;
        }
        catch (Exception) // Paketsiz uygulamada Windows sürümüne göre farklı hatalar verir.
        {
            return null;
        }
    }

    private static IslandIcon? ReadIcon(string appId, AppInfo? info)
    {
        byte[]? png = ShellApp.Exists(appId) ? ShellApp.Describe(appId).Icon : null;
        try
        {
            if (png is null && RegistryValue(appId, "IconUri") is { } file && Path.IsPathFullyQualified(file) && File.Exists(file))
                png = File.ReadAllBytes(file);
            if (png is null && info?.DisplayInfo.GetLogo(new Windows.Foundation.Size(48, 48)) is { } logo)
                png = ReadLogo(logo);
        }
        catch (Exception) // Aynı nedenle.
        {
            // Simgesi okunamayan uygulama zil ile gösterilir.
        }
        png ??= ShellApp.Describe(appId).Icon;
        return png is null ? null : new IslandIcon(Png: png);
    }

    private static byte[] ReadLogo(RandomAccessStreamReference logo)
    {
        using var stream = logo.OpenReadAsync().OnPool().GetAwaiter().GetResult();
        using var bytes = new MemoryStream();
        stream.AsStreamForRead().CopyTo(bytes);
        return bytes.ToArray();
    }

    private static string? RegistryValue(string appId, string name)
    {
        using var key = Registry.ClassesRoot.OpenSubKey($@"AppUserModelId\{appId}");
        return key?.GetValue(name) is string { Length: > 0 } value ? value : null;
    }

    public void Dispose() => _store?.Dispose();
}
