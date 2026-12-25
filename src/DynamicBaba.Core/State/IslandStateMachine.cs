using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.State;

public enum IslandMode { Hidden, Closed, Split, Notification, Expanded }

[Flags]
public enum HideReasons { None = 0, User = 1, Fullscreen = 2 }

public sealed record NotificationEntry(ContentKey Key, IslandContent Content, TimeSpan Duration, long ReceivedAt = 0);

/// <param name="Contents">Önce haplara girebilen etkinlikler, sonra boşta içeriği (saat), en son yalnızca panelde duranlar.</param>
/// <param name="Drag">Sürüklenen denetim. Doluyken görünüm yeniden kurulmamalı, boşalınca fare bırakılmalı.</param>
public sealed record IslandSnapshot(
    IslandMode Mode,
    IReadOnlyList<ContentEntry> Contents,
    NotificationEntry? Notification,
    ControlRef? Drag = null,
    int ContentPage = 0,
    bool ShowsNotificationPage = false)
{
    public ContentEntry? Main => Contents.Count > 0 && !Contents[0].Content.PanelOnly ? Contents[0] : null;
    public ContentEntry? Mini => Mode == IslandMode.Split ? Contents[1] : null;

    /// <summary>Açık panelde görünen sayfa.</summary>
    public ContentEntry? Page =>
        ShowsNotificationPage && Notification is { } n ? new ContentEntry(n.Key, n.Content, n.ReceivedAt)
        : ContentPage < Contents.Count ? Contents[ContentPage] : null;

    /// <summary>Okunmamış bildirim, içeriklerin önünde ayrı bir sayfadır.</summary>
    public int PageCount => Contents.Count + (Notification is null ? 0 : 1);
    public int PageIndex => Notification is null ? ContentPage : ShowsNotificationPage ? 0 : ContentPage + 1;
}

/// <summary>
/// Girdileri tek bir duruma indirger. Öncelik: gizli, açık, bildirim, bölünmüş, kapalı.
/// Zamanlayıcı ve arayüz bilmez; yalnızca arayüz thread'inden kullanılır.
/// </summary>
/// <param name="idle">Yalnızca başka içerik yokken ana hapta duran içerik; küçük hapa hiç geçmez.</param>
public sealed class IslandStateMachine(ContentOrder order, TimeProvider? time = null, ContentKey? idle = null)
{
    /// <summary>Uzun süren tam ekrandan sonra bildirim yağmuru olmasın diye en eskiler düşer.</summary>
    public const int MaxPendingNotifications = 5;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Dictionary<ContentKey, ContentEntry> _contents = [];
    private readonly List<NotificationEntry> _pending = [];
    private NotificationEntry? _notification;
    private HideReasons _hidden;
    private bool _hovered, _pinned, _notificationSkipped, _wasExpanded;
    /// <summary>Kullanıcının son geçtiği sayfa; içeriği geçici olarak kalksa da hatırlanır.</summary>
    private ContentKey? _page;
    private readonly HeldValues _held = new(time ?? TimeProvider.System);
    private DragSession? _drag;

    /// <param name="Content">Sürükleme başladığındaki içerik.</param>
    private sealed record DragSession(ControlRef Control, IslandContent Content, double? LastSent = null);

    public IslandSnapshot Current { get; private set; } = new(IslandMode.Closed, [], null);

    public event Action<IslandSnapshot>? Changed;

    public event Action<bool>? PanelChanged;

    public event Action<ContentKey, string, double>? SliderChanged;

    public event Action<ContentKey, TimeSpan>? Seeked;

    /// <summary>Doluyken <see cref="ReleaseHeld"/> düzenli çağrılmalı.</summary>
    public bool HasHeldValues => _held.Any;

    public HideReasons Hidden => _hidden;

    private bool IsOpen => _hovered || _pinned || _drag is not null;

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

    /// <summary>Açık panelde sayfa değiştirir; uçlarda durur.</summary>
    public void ScrollPage(int steps)
    {
        if (Current.Mode != IslandMode.Expanded || _drag is not null || Current.Contents.Count == 0)
            return;
        int index = Math.Clamp(Current.PageIndex + steps, 0, Current.PageCount - 1);
        if (index == Current.PageIndex)
            return;
        int first = Current.Notification is null ? 0 : 1;
        _notificationSkipped = index >= first;
        if (index >= first)
            _page = Current.Contents[index - first].Key;
        Update();
    }

    /// <returns>Denetim artık yoksa veya sürüklenemiyorsa <c>false</c>.</returns>
    public bool BeginDrag(ControlRef control)
    {
        if (_drag is not null || _hidden != HideReasons.None || !IsOpen
            || !_contents.TryGetValue(control.Key, out var entry))
            return false;
        var session = new DragSession(control, entry.Content);
        if (!CanContinue(session))
            return false;
        _drag = session;
        _held.Drop(control);
        Update();
        return true;
    }

    /// <summary>Kaydırıcıda her adım modüle gider; süre çubuğunda yalnızca bırakılan konum gider.</summary>
    public void MoveDrag(double value)
    {
        if (_drag is not { Control.SliderId: { } slider } drag || drag.LastSent == value)
            return;
        _drag = drag with { LastSent = value };
        SliderChanged?.Invoke(drag.Control.Key, slider, value);
    }

    public void EndDrag(double value)
    {
        MoveDrag(value);
        if (_drag is not { } drag)
            return;
        _held.Hold(drag.Control, value, drag.Content);
        if (drag is { Control.SliderId: null, Content.Timeline: { } timeline })
            Seeked?.Invoke(drag.Control.Key, timeline.Duration * value);
        StopDrag();
    }

    /// <summary>Bırakılmadan biten sürükleme. Süre çubuğunda modüle hiçbir şey gitmez.</summary>
    public void CancelDrag()
    {
        if (_drag is not null)
            StopDrag();
    }

    private void StopDrag()
    {
        _drag = null;
        // Ada yalnızca sürükleme yüzünden açık kaldıysa şimdi kapanır.
        if (!IsOpen)
            _notification = null;
        Update();
    }

    private bool CanContinue(DragSession drag)
    {
        if (!_contents.TryGetValue(drag.Control.Key, out var entry))
            return false;
        return drag.Control.SliderId is { } slider
            ? HeldValues.Slider(entry.Content, slider) is not null
            // Aynı içerikte şarkı değişirse konum yeni şarkıya uygulanmamalı.
            : drag.Content.Timeline is { } timeline && entry.Content.Timeline is { CanSeek: true }
                && HeldValues.IsSameTrack(drag.Content.Title, timeline, entry.Content);
    }

    public void ReleaseHeld()
    {
        if (_held.Release(_contents))
            Update();
    }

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
        {
            _hovered = _pinned = false;
            _drag = null;
        }
        Update();
    }

    public void Move(ContentKey key, int index)
    {
        order.Move(_contents.Keys, key, index);
        Update();
    }

    private void Update()
    {
        if (_drag is { } drag && !CanContinue(drag))
            _drag = null;
        _held.Release(_contents);

        // Açıkken veya gizliyken gelen bildirimler sırada bekler.
        if (_hidden == HideReasons.None && !IsOpen && _notification is null && _pending.Count > 0)
        {
            _notification = _pending[0];
            _notificationSkipped = false;
            _pending.RemoveAt(0);
        }

        var sorted = order.Sort(_contents.Keys).OrderBy(Rank).Select(k => _held.Overlay(_contents[k])).ToArray();
        int activities = sorted.Count(e => Rank(e.Key) == 0);

        var mode = _hidden != HideReasons.None ? IslandMode.Hidden
            : IsOpen ? IslandMode.Expanded
            : _notification is not null ? IslandMode.Notification
            : activities > 1 ? IslandMode.Split
            : IslandMode.Closed;

        Current = new IslandSnapshot(mode, sorted, _notification, _drag?.Control,
            Math.Max(0, Array.FindIndex(sorted, e => e.Key == _page)), _notification is not null && !_notificationSkipped);
        Changed?.Invoke(Current);

        bool expanded = mode == IslandMode.Expanded;
        if (expanded == _wasExpanded)
            return;
        _wasExpanded = expanded;
        PanelChanged?.Invoke(expanded);
    }

    private int Rank(ContentKey key) => _contents[key].Content.PanelOnly ? 2 : key == idle ? 1 : 0;
}
