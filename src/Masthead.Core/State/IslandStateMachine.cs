using Masthead.Core.Content;
using Masthead.Core.Updates;

namespace Masthead.Core.State;

public enum IslandMode { Hidden, Closed, Split, Notification, Expanded }

[Flags]
public enum HideReasons { None = 0, User = 1, Fullscreen = 2 }

/// <param name="Transient">Ses göstergesi gibi: sonradan anlamı kalmaz, sıraya girmez.</param>
public sealed record NotificationEntry(ContentKey Key, IslandContent Content, TimeSpan Duration, long ReceivedAt = 0, bool Transient = false);

/// <param name="Song">Rengi bütün adaya yayılan şarkı; önce çalan.</param>
/// <param name="Contents">Küçük adadaki sayfalar, kullanıcının sırasıyla. Başka sayfaya katılanlar ayrıca yer almaz.</param>
/// <param name="Main">Ana hap: ilk etkinlik, etkinlik yoksa boşta içeriği (saat).</param>
/// <param name="Mini">Küçük hap: bölünmüşken ikinci etkinlik, bildirim varken ana etkinlik.</param>
/// <param name="Face">Ana hapın bölümleri; müzik dışında bir etkinlik gösteriliyorsa <c>null</c>.</param>
/// <param name="MiniFace">Küçük hap müzikse bölümleri.</param>
/// <param name="Companion">Açık sayfanın altındaki ikinci menü.</param>
/// <param name="ClosedLyrics">Ada kapalıyken sözü ayrı hapta gösterilecek şarkı.</param>
/// <param name="Under">Bildirimin altındaki hapta duran kısa gösterge; ör. bildirim varken değişen ses.</param>
/// <param name="Typing">Kullanıcı ikinci menüdeki kutuya yazıyor; o menü değişmemeli.</param>
/// <param name="Menu">Büyük menü açıksa içindekiler; doluyken küçük panel görünmez.</param>
/// <param name="Sensors">Bir programın o an kullandığı mikrofon ve kamera.</param>
/// <param name="Drag">Sürüklenen denetim. Doluyken görünüm yeniden kurulmamalı, boşalınca fare bırakılmalı.</param>
public sealed record IslandSnapshot(
    IslandMode Mode,
    IReadOnlyList<ContentEntry> Contents,
    NotificationEntry? Notification,
    ContentEntry? Main = null,
    ContentEntry? Mini = null,
    ControlRef? Drag = null,
    int ContentPage = 0,
    bool ShowsNotificationPage = false,
    ClosedFace? Face = null,
    ClosedFace? MiniFace = null,
    ContentEntry? Companion = null,
    ContentEntry? ClosedLyrics = null,
    LyricsPlace LyricsPlace = LyricsPlace.Below,
    NotificationEntry? Under = null,
    bool Typing = false,
    IslandMenu? Menu = null,
    ContentEntry? Song = null,
    SensorUse Sensors = SensorUse.None)
{
    /// <summary>Ada açıkken, öteki ekranlardaki kapalı adalar.</summary>
    public IslandSnapshot? Elsewhere { get; init; }

    /// <summary>Bildirim varken, onu göstermeyecek adalar.</summary>
    public IslandSnapshot? Unnoticed { get; init; }

    /// <summary>Kapalı adanın solundaki simgeler.</summary>
    public IReadOnlyList<IslandBadge> Badges { get; init; } = [];

    /// <summary>Oyunun ekranında görünenler burada gösterilmez.</summary>
    public IslandSnapshot BesideGame(GameOptions allowed)
    {
        if (Mode != IslandMode.Notification || Notification is not { } main)
            return this;
        var under = Under is { } level && !allowed.Shows(level) ? level : null;
        return !allowed.Shows(main) ? this with { Under = under }
            : under is not null ? this with { Notification = under, Under = null }
            : Unnoticed ?? this;
    }

    /// <summary>Tam ekran oyun olan ekrandaki ada: yalnızca izin verilen bildirim, tek hapta; yoksa gizli.</summary>
    public IslandSnapshot InGame(GameOptions allowed)
    {
        var notice = Mode != IslandMode.Notification ? null
            : Under is { } under && allowed.Shows(under) ? under
            : Notification is { } main && allowed.Shows(main) ? main : null;
        return this with
        {
            Mode = notice is null ? IslandMode.Hidden : IslandMode.Notification, Notification = notice ?? Notification,
            Under = null, Mini = null, MiniFace = null, Companion = null, ClosedLyrics = null, Drag = null, Typing = false, Menu = null,
        };
    }

    /// <summary>Oyunun ekranında sade duran ada: kapalı hâli, üstünde yalnızca izin verilen bildirim.</summary>
    public IslandSnapshot Slim(GameOptions allowed)
    {
        var closed = Elsewhere ?? this;
        if (closed.Mode == IslandMode.Notification)
            closed = closed.InGame(allowed) is { Mode: IslandMode.Notification } notice ? notice : closed.Unnoticed ?? closed;
        return closed with { ClosedLyrics = null };
    }

    /// <summary>Açık panelde görünen sayfa.</summary>
    public ContentEntry? Page =>
        ShowsNotificationPage && Notification is { } n ? new ContentEntry(n.Key, n.Content, n.ReceivedAt)
        : ContentPage < Contents.Count ? Contents[ContentPage] : null;

    /// <summary>Okunmamış bildirim, içeriklerin önünde ayrı bir sayfadır.</summary>
    public int PageCount => Contents.Count + (Notification is null ? 0 : 1);
    /// <summary>Uçtan öteki uca geçilirken çevrilen yön (aşağı 1, yukarı -1); yoksa 0.</summary>
    public int Turn { get; init; }

    public int PageIndex => Notification is null ? ContentPage : ShowsNotificationPage ? 0 : ContentPage + 1;
}

/// <param name="Key">Üstüne gelinince açılan sayfa.</param>
/// <param name="Progress">Simgenin çevresindeki halka.</param>
public sealed record IslandBadge(ContentKey Key, IslandIcon Icon, double? Progress = null);

/// <summary>
/// Girdileri tek bir duruma indirger. Öncelik: gizli, açık, bildirim, bölünmüş, kapalı.
/// Zamanlayıcı ve arayüz bilmez; yalnızca arayüz thread'inden kullanılır.
/// </summary>
/// <param name="idle">Yalnızca başka içerik yokken ana hapta duran içerik; küçük hapa hiç geçmez.</param>
public sealed class IslandStateMachine(
    ContentOrder order, TimeProvider? time = null, ContentKey? idle = null, ContentKey? page = null,
    ClosedLayouts? layouts = null, LyricsSettings? lyrics = null, PageChoices? choices = null, HomeScreens? homes = null)
{
    /// <summary>Uzun süren tam ekrandan sonra bildirim yağmuru olmasın diye en eskiler düşer.</summary>
    public const int MaxPendingNotifications = 5;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Dictionary<ContentKey, ContentEntry> _contents = [];
    private readonly List<NotificationEntry> _pending = [];
    private NotificationEntry? _notification, _under;
    /// <summary>Ada oyun yüzünden gizliyken görünen; öteki bildirimlerin sırasını bozmaz.</summary>
    private NotificationEntry? _inGame;
    private HideReasons _hidden;
    private bool _hovered, _pinned, _notificationSkipped, _wasExpanded, _covered, _typing, _menuOpen;
    private int _turn;
    /// <summary>Büyük menüde seçili program; ana sayfada <c>null</c>.</summary>
    private ContentKey? _menuPage;
    /// <summary>Son açık kalan ana ekran.</summary>
    private string? _home;
    /// <summary>Kullanıcının son geçtiği sayfa; içeriği geçici olarak kalksa da hatırlanır.</summary>
    private ContentKey? _page = page;
    /// <summary>Üstüne gelinen hapın veya çalan şarkının açtığı sayfa; kullanıcı gezinince veya panel kapanınca unutulur, hatırlanan sayfayı bozmaz.</summary>
    private ContentKey? _opened;
    /// <summary>Fare adayı açarken hangi içeriğin üstündeydi?</summary>
    private ContentKey? _over;
    /// <summary>Adanın üstünde tutulan dosyanın bırakılacağı sayfa.</summary>
    private ContentKey? _dropTo;
    private readonly HeldValues _held = new(time ?? TimeProvider.System);
    private DragSession? _drag;
    private UpdateOffer? _offer;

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

    /// <summary>Oyun sırasında da görünecekler.</summary>
    public GameOptions GameOptions { get; private set; } = new();

    public event Action? GameOptionsChanged;

    public void SetGameOptions(GameOptions notices)
    {
        if (notices == GameOptions)
            return;
        GameOptions = notices;
        GameOptionsChanged?.Invoke();
        Update();
    }

    /// <summary>Kaydedilecek sıra; yayında olmayan içerikler de içindedir.</summary>
    public IReadOnlyList<ContentKey> Order => order.Known;

    /// <summary>Ada açıkken kurulan eklentinin sayfaları.</summary>
    public void AddPages(IEnumerable<ContentKey> pages)
    {
        order.Add(pages);
        PagesChanged?.Invoke();
    }

    public ContentKey? LastPage => _page;

    /// <summary>Büyük menüde duyurulan yeni sürüm; <c>null</c> ise yok.</summary>
    public void SetUpdate(UpdateOffer? offer)
    {
        if (offer == _offer)
            return;
        _offer = offer;
        Update();
    }

    /// <summary>Kapalı adanın bölümleri.</summary>
    public ClosedLayouts Layouts { get; private set; } = layouts ?? ClosedLayouts.Default;

    public event Action? LayoutsChanged;

    public LyricsSettings Lyrics { get; private set; } = lyrics ?? LyricsSettings.Default;

    public event Action? LyricsChanged;

    /// <summary>O an gösterilebilen bütün sayfalar, menülerde gizlenenler dahil.</summary>
    public IReadOnlyList<ContentEntry> Available { get; private set; } = [];

    /// <summary>Verilen düzen o anki bilgilerle kapalı adada nasıl görünürdü?</summary>
    public ClosedFace Preview(ClosedLayout layout) => ClosedSlots.Build(layout, [.. _contents.Values.Where(e => !IsReplaced(e.Key))], Current.Song?.Content);

    public PageChoices Choices { get; private set; } = choices ?? PageChoices.Default;

    /// <summary>Kullanıcının dizdiği ana ekranlar.</summary>
    public HomeScreens Homes { get; private set; } = homes ?? HomeScreens.Default;

    public void SetHomes(HomeScreens value)
    {
        if (value == Homes)
            return;
        Homes = value;
        PagesChanged?.Invoke();
        Update();
    }

    /// <summary>Görünen sayfalar veya sıraları ayarlardan değişti.</summary>
    public event Action? PagesChanged;

    public void SetChoices(PageChoices value)
    {
        if (value == Choices)
            return;
        Choices = value;
        PagesChanged?.Invoke();
        Update();
    }

    public void SetLyrics(LyricsSettings value)
    {
        if (value == Lyrics)
            return;
        Lyrics = value;
        LyricsChanged?.Invoke();
        Update();
    }

    /// <summary>Kapalı adanın çevresinde bir pencere var.</summary>
    public void SetCovered(bool covered)
    {
        if (covered == _covered)
            return;
        _covered = covered;
        Update();
    }

    public void SetLayouts(ClosedLayouts value)
    {
        if (value == Layouts)
            return;
        Layouts = value;
        LayoutsChanged?.Invoke();
        Update();
    }

    /// <summary>Kullanıcı yazıyor veya bir çubuğu sürüklüyor.</summary>
    public bool IsBusy => _typing || _drag is not null;

    private bool IsOpen => _hovered || _pinned || _typing || _drag is not null || _dropTo is not null;

    public void Publish(ContentKey key, IslandContent content) =>
        Publish(new ContentEntry(key, content, _time.GetTimestamp()));

    public void Publish(ContentEntry entry)
    {
        _contents[entry.Key] = entry;
        Update();
    }

    /// <summary>İçeriği ve aynı kimlikli bildirimi kaldırır.</summary>
    public void Remove(ContentKey key)
    {
        bool withdrawn = _pending.RemoveAll(n => n.Key == key) > 0;
        if (_notification?.Key == key)
        {
            _notification = null;
            withdrawn = true;
        }
        if (_inGame?.Key == key)
        {
            _inGame = null;
            withdrawn = true;
        }
        if (_under?.Key == key)
        {
            _under = null;
            withdrawn = true;
        }
        if (_contents.Remove(key) || withdrawn)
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
        if (_under?.Key.ModuleId == moduleId)
            _under = null;
        if (_inGame?.Key.ModuleId == moduleId)
            _inGame = null;
        Update();
    }

    /// <param name="transient">Hemen görünemeyecekse atılır; ses göstergesi gibi sonradan anlamı kalmayanlar için.</param>
    /// <param name="dropWhenHidden">Ada gizliyken gelirse sıraya girmez; başka yerde duran bildirimler için.</param>
    public void Notify(NotificationEntry notification, bool transient = false, bool dropWhenHidden = false)
    {
        if (IsReplaced(notification.Key))
            return;
        if (_hidden == HideReasons.Fullscreen && notification with { Transient = transient } is var shown && GameOptions.Shows(shown))
        {
            _inGame = shown;
            Update();
            return;
        }
        if ((transient || dropWhenHidden) && _hidden != HideReasons.None || transient && IsOpen)
            return;
        if (transient)
        {
            // Göstergeler sıra beklemez: bildirim varsa altında, yoksa onun yerinde görünür.
            notification = notification with { Transient = true };
            if (_notification is { Transient: false } || _pending.Count > 0)
                _under = notification;
            else
                _notification = notification;
            Update();
            return;
        }
        _pending.RemoveAll(n => n.Key == notification.Key);
        _pending.Add(notification);
        if (_pending.Count > MaxPendingNotifications)
            _pending.RemoveAt(0);
        Update();
    }

    public void NotificationExpired()
    {
        if (_inGame is not null)
            _inGame = null;
        else
            _notification = null;
        Update();
    }

    public void UnderExpired()
    {
        _under = null;
        Update();
    }

    /// <param name="over">Farenin üstünde durduğu hapın içeriği; ada onun sayfasıyla açılır.</param>
    public void SetHovered(bool hovered, ContentKey? over = null)
    {
        if (hovered && _hidden != HideReasons.None)
            return;
        if (hovered && !IsOpen)
        {
            // Saat her zaman durur; onun üstüne gelmek bir seçim sayılmaz, hatırlanan sayfa açılır.
            _over = over == idle ? null : over;
            // Bildirimin yanındaki küçük hapa gelen, bildirimi değil o hapı istiyordur.
            if (_over is not null && Current is { Mode: IslandMode.Notification, Mini: { } mini } && mini.Key == _over)
                _notificationSkipped = true;
        }
        SetOpen(hovered, _pinned);
    }

    /// <summary>Dosya sürüklenirken fare olayları gelmez; ada bırakılacak sayfayla açılır ve açık kalır.</summary>
    /// <param name="target">Sürükleme bitince <c>null</c>.</param>
    public void SetDropping(ContentKey? target)
    {
        if (target == _dropTo || target is not null && _hidden != HideReasons.None)
            return;
        bool wasOpen = IsOpen;
        _dropTo = target;
        if (target is not null)
            _menuOpen = false;
        if (wasOpen && !IsOpen)
            _notification = null;
        Update();
    }

    /// <summary>Fareden bağımsız olarak adayı açık tutar veya bırakır.</summary>
    public void TogglePinned() => SetOpen(_hovered, !_pinned);

    /// <summary>Klavye kısayolu: ada tamamen kaybolur, yeniden basınca gelir.</summary>
    public void ToggleHidden() => SetHidden(HideReasons.User, !_hidden.HasFlag(HideReasons.User));

    /// <summary>Yazarken ada, fare uzaklaşsa da açık kalır ve sayfa değişmez.</summary>
    public void SetTyping(bool typing)
    {
        if (typing == _typing || typing && Current.Mode != IslandMode.Expanded)
            return;
        bool wasOpen = IsOpen;
        _typing = typing;
        if (wasOpen && !IsOpen)
            _notification = null;
        Update();
    }

    /// <summary>Açık adayı büyük menüye çevirir veya menüde sayfa değiştirir. Ada kapanınca menü de kapanır.</summary>
    /// <param name="page">Gösterilecek program veya ana ekran; <c>null</c> son açık kalan ana ekran.</param>
    public void OpenMenu(ContentKey? page = null)
    {
        if (Current.Mode != IslandMode.Expanded || _typing || _drag is not null)
            return;
        _menuOpen = true;
        bool home = page?.ModuleId == HomeLayout.ModuleId;
        if (home)
            _home = page!.Value.ContentId;
        _menuPage = home ? null : page;
        Update();
    }

    /// <summary>Büyük menünün ana sayfasında yandaki ana ekrana geçer; uçta durur.</summary>
    public void ScrollHome(int steps)
    {
        if (Current.Menu is { Page: null, Homes.Count: > 1 } menu && Math.Clamp(menu.Home + steps, 0, menu.Homes.Count - 1) is var next && next != menu.Home)
            OpenMenu(menu.Homes[next].Key);
    }

    /// <summary>Açık panelde sayfa değiştirir. Hızlı çevirince uçta durur; uçtayken bir adım daha öteki uca geçirir.</summary>
    public void ScrollPage(int steps)
    {
        if (Current.Mode != IslandMode.Expanded || _menuOpen || _typing || _drag is not null || Current.Contents.Count == 0)
            return;
        int last = Current.PageCount - 1, index = Math.Clamp(Current.PageIndex + steps, 0, last);
        bool wraps = index == Current.PageIndex && steps != 0;
        if (wraps)
            index = steps > 0 ? 0 : last;
        if (index == Current.PageIndex)
            return;
        int first = Current.Notification is null ? 0 : 1;
        _notificationSkipped = index >= first;
        if (index >= first)
        {
            _page = Current.Contents[index - first].Key;
            _opened = null;
        }
        _turn = wraps ? Math.Sign(steps) : 0;
        Update();
        _turn = 0;
    }

    /// <summary>Görünen sayfayı sırada taşır; uçlarda durur. Bildirim sayfası taşınamaz.</summary>
    /// <returns>Gerçekten taşındığı adım.</returns>
    public int MovePage(int steps)
    {
        if (Current.Mode != IslandMode.Expanded || _menuOpen || Current.ShowsNotificationPage || _typing || _drag is not null || Current.Contents.Count == 0)
            return 0;
        int from = Current.ContentPage, to = Math.Clamp(from + steps, 0, Current.Contents.Count - 1);
        if (to == from)
            return 0;
        _page = Current.Contents[from].Key;
        _opened = null;
        Move(_page.Value, to);
        return to - from;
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

    /// <summary>Paneli kapatır; fare yeniden gelince açılır.</summary>
    public void Close()
    {
        _typing = false;
        _drag = null;
        SetOpen(hovered: false, pinned: false);
        Update();
    }

    public void SetHidden(HideReasons reason, bool hidden)
    {
        var next = hidden ? _hidden | reason : _hidden & ~reason;
        if (next == _hidden)
            return;
        _hidden = next;
        _inGame = null;
        if (hidden)
        {
            _hovered = _pinned = _typing = false;
            _drag = null;
            _dropTo = null;
        }
        Update();
    }

    public void Move(ContentKey key, int index)
    {
        order.Move(Current.Contents.Select(c => c.Key), key, index);
        Update();
    }

    /// <summary>O an yayında olmayanları da içeren bir listede taşır.</summary>
    /// <param name="list">Kullanıcının gördüğü liste.</param>
    public void Move(IReadOnlyList<ContentKey> list, ContentKey key, int index)
    {
        order.Move(list, key, index);
        PagesChanged?.Invoke();
        Update();
    }

    private void Update()
    {
        if (_drag is { } drag && !CanContinue(drag))
            _drag = null;
        _held.Release(_contents);

        // Açıkken veya gizliyken gelen bildirimler sırada bekler.
        bool closed = _hidden == HideReasons.None && !IsOpen;
        // Aynı bildirimin yenisi görünenin yerine hemen geçer; düğmeler hep görünen mesaja ait olsun.
        // Yalnızca yazarken bekler, yoksa yazı başka mesajın altında kalırdı.
        if (!_typing && _pending.Find(n => n.Key == _notification?.Key) is { } newer)
        {
            _pending.Remove(newer);
            _notification = newer;
        }
        if (closed && _notification is null or { Transient: true } && _pending.Count > 0)
        {
            _under = _notification ?? _under;
            _notification = _pending[0];
            _notificationSkipped = false;
            _pending.RemoveAt(0);
        }

        if (!closed)
            _under = null;
        else if (_notification is null)
            (_notification, _under) = (_under, null);

        var sorted = order.Sort(_contents.Keys.Where(k => !IsReplaced(k) && !IsWaiting(k)), Rank).Select(k => _held.Overlay(_contents[k])).ToArray();
        var activities = sorted.Where(e => Rank(e.Key) == 0).Take(2).ToArray();
        var main = activities.Length > 0 ? activities[0] : Array.Find(sorted, e => e.Key == idle && !e.Content.PanelOnly);

        var mode = _hidden != HideReasons.None ? _inGame is null ? IslandMode.Hidden : IslandMode.Notification
            : IsOpen ? IslandMode.Expanded
            : _notification is not null ? IslandMode.Notification
            : activities.Length > 1 ? IslandMode.Split
            : IslandMode.Closed;

        // Panel, üstüne gelinen hapın sayfasıyla açılır; belli değilse çalan şarkınınkiyle. Yoksa hatırlanan sayfa, o da yoksa ana hapta görünen gelir.
        var all = Pages(sorted);
        Available = all;
        var pages = Array.FindAll(all, e => Choices.Shows(PageMenu.Small, e.Key) && !e.Content.Setup);
        // Hepsi gizliyse ada boş açılmasın.
        if (pages.Length == 0)
            pages = [.. all.OrderByDescending(e => e.Key == idle).Take(1)];
        // Bildirimin sayfası zaten varsa ada onunla açılır, bildirim ayrıca sayfa olmaz.
        ContentKey? told = Array.Find(pages, e => e.Key == _notification?.Content.Opens)?.Key;
        if (mode != IslandMode.Expanded)
            _opened = _over = null;
        else if (!_wasExpanded)
            _opened = (Array.Find(pages, e => e.Key == _over) ?? Array.Find(pages, e => e.Key == told) ?? Array.Find(pages, e => e.Content is { Layout: IslandLayout.Media, Playing: true }))?.Key;
        if (_dropTo is not null && Array.Find(all, e => e.Key == _dropTo) is { } shelf)
        {
            // Gizlenmiş sayfa da bırakırken görünür; bıraktıktan sonra o sayfada kalınır.
            if (!pages.Contains(shelf))
                pages = [.. pages, shelf];
            _opened = _dropTo;
        }
        int page = _opened is null ? -1 : Array.FindIndex(pages, e => e.Key == _opened);
        if (page < 0)
            page = Array.FindIndex(pages, e => e.Key == _page);
        if (page < 0)
            page = Math.Max(0, Array.FindIndex(pages, e => e.Key == main?.Key));
        // Bildirim gelince müzik kaybolmaz, yandaki küçük hapa geçer.
        var mini = mode == IslandMode.Split ? activities[1] : mode == IslandMode.Notification ? activities.FirstOrDefault() : null;
        var song = main?.Content is { Layout: IslandLayout.Media } media ? media : null;
        var face = activities.Length > 0 && song is null ? null
            : ClosedSlots.Build(song is null ? Layouts.Idle : Layouts.Music, sorted, song);
        bool showsNotification = _notification is not null && !_notificationSkipped && _dropTo is null && told is null;
        if (mode != IslandMode.Expanded)
            (_menuOpen, _menuPage) = (false, null);
        var menu = _menuOpen ? IslandMenu.Create(all, Choices, _menuPage, Homes, _home) with { Update = _offer } : null;
        // Büyük menünün ana sayfasında sözler ve sesler zaten kartlardadır.
        var shown = mode != IslandMode.Expanded ? null
            : menu is not null ? menu.Page
            : showsNotification ? new ContentEntry(_notification!.Key, _notification.Content, _notification.ReceivedAt)
            : pages.ElementAtOrDefault(page);
        var companion = shown is null ? null
            : Lyrics.Mode != LyricsMode.Off && shown.Content is { Lyrics: not null, Timeline: not null } ? shown
            : Companion(sorted, shown.Key);
        // Büyük menüde ek içerik ayrı menüde değil, sayfanın içindedir.
        if (menu is not null)
            (menu, companion) = (menu with { Extra = companion }, null);
        bool lyricsAllowed = (Lyrics.Mode == LyricsMode.Always || (Lyrics.Mode == LyricsMode.WhenClear && !_covered));
        // Altta tek hap durur; ses değişirken söz kısa süre yerini ona bırakır.
        lyricsAllowed &= _under is null || Lyrics.Place != LyricsPlace.Below;
        var sung = lyricsAllowed ? Array.Find(activities, e => e.Content is { Playing: true, Lyrics: not null, Timeline: not null }) : null;
        Current = new IslandSnapshot(mode, pages, _inGame ?? (mode == IslandMode.Expanded && told is not null ? null : _notification), main, mini,
            _drag?.Control, page, showsNotification, face,
            mini?.Content is { Layout: IslandLayout.Media } small ? ClosedSlots.Mini(small) : null,
            companion, mode is IslandMode.Hidden or IslandMode.Expanded ? null : sung, Lyrics.Place, _under, _typing, menu,
            Array.FindAll(all, e => e.Content.Layout == IslandLayout.Media).OrderByDescending(e => e.Content.Playing).FirstOrDefault(),
            _contents.Values.Aggregate(SensorUse.None, (sum, e) => sum | e.Content.Sensors)) { Turn = _turn, Badges = Badges(sorted) };
        if (_inGame is not null)
            Current = Current.InGame(GameOptions);
        if (mode == IslandMode.Expanded || mode == IslandMode.Notification && _inGame is null)
        {
            var second = activities.ElementAtOrDefault(1);
            var closedOne = Current with
            {
                Mode = second is null ? IslandMode.Closed : IslandMode.Split, Notification = null, Under = null, Mini = second,
                MiniFace = second?.Content is { Layout: IslandLayout.Media } waiting ? ClosedSlots.Mini(waiting) : null,
                Drag = null, ShowsNotificationPage = false, Companion = null, ClosedLyrics = sung, Typing = false, Menu = null,
            };
            Current = mode == IslandMode.Expanded ? Current with { Elsewhere = closedOne } : Current with { Unnoticed = closedOne };
        }
        Changed?.Invoke(Current);

        bool expanded = mode == IslandMode.Expanded;
        if (expanded == _wasExpanded)
            return;
        _wasExpanded = expanded;
        PanelChanged?.Invoke(expanded);
    }

    public const int MaxBadges = 3;

    private static IslandBadge[] Badges(ContentEntry[] sorted) =>
        [.. sorted.Where(e => e.Content.Badge is not null).Take(MaxBadges).Select(e => new IslandBadge(e.Key, e.Content.Badge!, e.Content.BadgeProgress))];

    /// <summary>Eşlik ettiği içerik başka sayfaya katıldıysa ikinci menü o sayfada görünür.</summary>
    private static ContentEntry? Companion(ContentEntry[] sorted, ContentKey page) => Array.Find(sorted, e =>
        e.Content.CompanionOf is { } target && (target == page
            || Array.Find(sorted, t => t.Key == target)?.Content.JoinTo == page
            || Array.Find(sorted, t => t.Key == page)?.Content.Replaces == target));

    private static ContentEntry[] Pages(ContentEntry[] sorted)
    {
        bool Joins(ContentEntry e) => e.Content.JoinTo is { } target && target != e.Key && Array.Exists(sorted, t => t.Key == target);
        return [.. sorted.Where(e => e.Content.CompanionOf is null && !Joins(e)).Select(e =>
        {
            IslandRow[] added = e.Content.Layout == IslandLayout.Summary ? ClosedSlots.Summary(sorted)
                : [.. sorted.Where(j => j.Content.JoinTo == e.Key && Joins(j)).SelectMany(j => j.Content.Rows ?? [])];
            return added.Length == 0 ? e : e with { Content = e.Content with { Rows = [.. e.Content.Rows ?? [], .. added] } };
        })];
    }

    /// <summary>Başka bir ikinci menünün yerine geçen menü, kullanıcı onu açana kadar bekler.</summary>
    private bool IsWaiting(ContentKey key) => _contents[key].Content is { CompanionOf: not null, Replaces: { } replaced } && !_contents.ContainsKey(replaced);

    private bool IsReplaced(ContentKey key) => _contents.Values.Any(e => e.Content.Replaces == key && e.Key != key);

    /// <summary>Etkinlik, boşta içeriği, yalnızca panelde duran.</summary>
    private int Rank(ContentKey key) => _contents[key].Content.PanelOnly ? 2 : key == idle ? 1 : 0;
}
