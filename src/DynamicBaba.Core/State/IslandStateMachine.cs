using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.State;

public enum IslandMode { Hidden, Closed, Split, Notification, Expanded }

[Flags]
public enum HideReasons { None = 0, User = 1, Fullscreen = 2 }

public sealed record NotificationEntry(ContentKey Key, IslandContent Content, TimeSpan Duration, long ReceivedAt = 0);

/// <param name="Contents">Adanın sırasına göre dizilmiş içerikler: [0] ana hap, [1] küçük hap.</param>
public sealed record IslandSnapshot(
    IslandMode Mode,
    IReadOnlyList<ContentEntry> Contents,
    NotificationEntry? Notification)
{
    public ContentEntry? Main => Contents.Count > 0 ? Contents[0] : null;
    public ContentEntry? Mini => Contents.Count > 1 ? Contents[1] : null;
}

/// <summary>
/// Girdileri tek bir duruma indirger. Öncelik: gizli, açık, bildirim, bölünmüş, kapalı.
/// Zamanlayıcı ve arayüz bilmez; yalnızca arayüz thread'inden kullanılır.
/// </summary>
public sealed class IslandStateMachine(ContentOrder order, TimeProvider? time = null)
{
    /// <summary>Uzun süren tam ekrandan sonra bildirim yağmuru olmasın diye en eskiler düşer.</summary>
    public const int MaxPendingNotifications = 5;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Dictionary<ContentKey, ContentEntry> _contents = [];
    private readonly List<NotificationEntry> _pending = [];
    private NotificationEntry? _notification;
    private HideReasons _hidden;
    private bool _hovered, _pinned;

    public IslandSnapshot Current { get; private set; } = new(IslandMode.Closed, [], null);

    public event Action<IslandSnapshot>? Changed;

    public HideReasons Hidden => _hidden;

    private bool IsOpen => _hovered || _pinned;

    public void Publish(ContentKey key, IslandContent content) =>
        Publish(new ContentEntry(key, content, _time.GetTimestamp()));

    public void Publish(ContentEntry entry)
    {
        _contents[entry.Key] = entry;
        Update();
    }

    public void Remove(ContentKey key)
    {
        if (_contents.Remove(key))
            Update();
    }

    /// <summary>Kapatılan modülün içeriklerini ve bildirimlerini siler.</summary>
    public void RemoveModule(string moduleId)
    {
        foreach (var key in _contents.Keys.Where(k => k.ModuleId == moduleId).ToArray())
            _contents.Remove(key);
        _pending.RemoveAll(n => n.Key.ModuleId == moduleId);
        if (_notification?.Key.ModuleId == moduleId)
            _notification = null;
        Update();
    }

    public void Notify(NotificationEntry notification)
    {
        _pending.Add(notification);
        if (_pending.Count > MaxPendingNotifications)
            _pending.RemoveAt(0);
        Update();
    }

    public void NotificationExpired()
    {
        _notification = null;
        Update();
    }

    public void SetHovered(bool hovered) => SetOpen(hovered, _pinned);

    /// <summary>Fareden bağımsız olarak adayı açık tutar veya bırakır.</summary>
    public void TogglePinned() => SetOpen(_hovered, !_pinned);

    private void SetOpen(bool hovered, bool pinned)
    {
        bool wasOpen = IsOpen;
        _hovered = hovered;
        _pinned = pinned;
        if (wasOpen == IsOpen)
            return;
        // Açık görünümde duran bildirim okunmuştur, kapanınca yeniden gösterilmez.
        if (wasOpen)
            _notification = null;
        Update();
    }

    public void SetHidden(HideReasons reason, bool hidden)
    {
        var next = hidden ? _hidden | reason : _hidden & ~reason;
        if (next == _hidden)
            return;
        _hidden = next;
        if (hidden)
            _hovered = _pinned = false;
        Update();
    }

    public void Move(ContentKey key, int index)
    {
        order.Move(_contents.Keys, key, index);
        Update();
    }

    private void Update()
    {
        // Açıkken veya gizliyken gelen bildirimler sırada bekler.
        if (_hidden == HideReasons.None && !IsOpen && _notification is null && _pending.Count > 0)
        {
            _notification = _pending[0];
            _pending.RemoveAt(0);
        }

        var mode = _hidden != HideReasons.None ? IslandMode.Hidden
            : IsOpen ? IslandMode.Expanded
            : _notification is not null ? IslandMode.Notification
            : _contents.Count > 1 ? IslandMode.Split
            : IslandMode.Closed;

        var sorted = order.Sort(_contents.Keys).Select(k => _contents[k]).ToArray();
        Current = new IslandSnapshot(mode, sorted, _notification);
        Changed?.Invoke(Current);
    }
}
