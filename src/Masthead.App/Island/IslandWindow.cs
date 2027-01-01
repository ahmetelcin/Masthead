using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Masthead.App.Logging;
using Masthead.App.Platform;
using Masthead.Core.Content;
using Masthead.Core.Display;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>
/// Sabit boyutlu saydam pencere. Haplar içinde hareket eder; tamamen saydam pikseller
/// tıklamayı Windows tarafından alttaki pencereye geçirilir.
/// </summary>
public sealed class IslandWindow : Window
{
    private readonly IslandTheme _theme;
    private readonly ContentView _view;
    private readonly IslandAnimator _animator;
    private readonly PillView _main, _mini, _side, _lyric, _bubble;
    private readonly LyricClock _clock;
    private Pages.Page? _sidePage;
    private (double Left, double Right, double Bottom) _edges;
    private IslandSnapshot? _snapshot;
    private readonly IslandInput _input;
    private readonly WheelSteps _wheel = new();
    private readonly PanelView _panel;
    private readonly BigMenu _menu;
    private readonly ShadowWindow _shadow;
    private readonly GlassWindow _glass = new();
    private ScreenInfo? _screen;
    /// <summary>Ada bu ekrana geçmek üzere yukarı çıkıyor.</summary>
    private ScreenInfo? _next;
    private bool _through, _passive, _arriving;
    private Size _lineSize;
    private nint _previousWindow;
    private NoticeView? _notice, _under;
    private ClosedView? _closed, _miniClosed;
    /// <summary>Kapalı adanın solundaki balonun simgeleri.</summary>
    private BadgeStrip? _badges;
    /// <summary>Balonun, arasındaki boşlukla birlikte kapladığı yer; balon yoksa 0.</summary>
    private double _bubbleSpace;
    private (ContentEntry? Entry, FrameworkElement? View) _compact, _miniFace;

    public IslandWindow(IslandTheme theme, IslandInput input)
    {
        _theme = theme;
        _input = input;
        _view = new ContentView(theme);
        Title = "Masthead";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        Width = theme.WindowWidth;
        Height = theme.WindowHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _animator = new IslandAnimator(ApplyFrame, OnSettled);
        _main = new PillView(_animator, theme, theme.WindowWidth / 2, -theme.ClosedHeight);
        _mini = new PillView(_animator, theme, theme.WindowWidth / 2, -theme.ClosedHeight);
        _side = new PillView(_animator, theme, theme.WindowWidth / 2, -theme.ClosedHeight);
        _lyric = new PillView(_animator, theme, theme.WindowWidth / 2, -theme.ClosedHeight);
        _bubble = new PillView(_animator, theme, theme.WindowWidth / 2, -theme.ClosedHeight);
        _clock = new LyricClock(ShowLine);
        _panel = new PanelView(_view, input, _animator);
        _menu = new BigMenu(_view, input);
        _shadow = new ShadowWindow(theme, _main, _lyric);
        // Sahibi olduğu pencerenin hep altında kalır.
        new WindowInteropHelper(this).Owner = _shadow.Handle;
        new WindowInteropHelper(_shadow).Owner = _glass.Handle;
        // Küçük hap ve ikinci menü altta: ana hapın arkasından çıkarlar.
        foreach (var pill in new[] { _mini, _side, _bubble, _lyric })
            pill.HideBehind(_main);
        Content = new Grid { Children = { _side, _mini, _bubble, _main } };
    }

    public void Apply(IslandSnapshot snapshot)
    {
        bool wasDragging = _snapshot?.Drag is not null, wasTyping = _snapshot?.Typing == true;
        if (snapshot.Mode != _snapshot?.Mode)
            KeepOnTop();
        _snapshot = snapshot;
        if (snapshot.Typing != wasTyping)
            TakeKeyboard(snapshot.Typing);
        // Sürüklenen çubuk ağaçtan çıkarsa fareyi kaybeder; bitince son durum topluca çizilir.
        if (snapshot.Drag is not null)
            return;
        if (wasDragging)
            Mouse.Capture(null);
        if (snapshot.Menu is null)
            _menu.Stop();

        if (snapshot.Mode == IslandMode.Hidden || _next is not null)
        {
            // Gölge de ekranın dışına çıksın. Ekran değiştirirken hedef daha yukarıdadır: ada yavaşlamadan çıkar.
            double away = 3 * _theme.TopMargin + (_next is null ? 0 : Quick ? QuickBoost : LeaveBoost);
            _main.Top.Target = -_main.PillHeight.Target - away;
            _mini.Top.Target = _bubble.Top.Target = -_theme.ClosedHeight - away;
            _side.Top.Target = -_side.PillHeight.Target - away;
            _lyric.Top.Target = -_lyric.PillHeight.Target - away;
            _clock.Set(null);
        }
        else
        {
            if (!IsVisible)
            {
                _shadow.Show();
                Show();
            }
            // Oyun da "her zaman üstte" olabilir.
            if (_passive)
                NativeMethods.SetWindowPos(new WindowInteropHelper(this).Handle, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            SetTheme(snapshot);
            var size = ShowMain(snapshot);
            var mini = snapshot.Mode is IslandMode.Split or IslandMode.Notification ? snapshot.Mini : null;
            double miniWidth = mini is null ? 0 : ShowMini(snapshot, mini).Width, center = _theme.WindowWidth / 2;
            double mainCenter = mini is null ? center : center - (_theme.PillGap + miniWidth) / 2;

            _main.SetDots(snapshot.Sensors, snapshot.Mode == IslandMode.Expanded);
            _main.Top.Target = _mini.Top.Target = _bubble.Top.Target = _theme.TopMargin;
            _main.PillWidth.Target = size.Width;
            _main.PillHeight.Target = size.Height;
            _main.CenterX.Target = mainCenter;

            // Küçük hap, büyüğün sağ ucunun içinden çıkar ve oraya döner.
            _mini.PillWidth.Target = miniWidth;
            _mini.PillHeight.Target = mini is null ? 0 : _theme.ClosedHeight;
            _mini.CenterX.Target = mini is null
                ? mainCenter + size.Width / 2 - _theme.ClosedHeight / 2
                : mainCenter + size.Width / 2 + _theme.PillGap + miniWidth / 2;
            _edges = (mainCenter - size.Width / 2, mainCenter + size.Width / 2 + (mini is null ? 0 : _theme.PillGap + miniWidth),
                _theme.TopMargin + size.Height);
            ShowBubble(snapshot);
            ShowSide(snapshot);
        }
        _animator.Start();
    }

    private const double SeenThrough = 0.15, LeaveBoost = 160, QuickBoost = 520, QuickStart = 0.07;

    /// <summary>Ekran değiştirirken hızlı çıkar ve inişe hızla başlar.</summary>
    public bool Quick { get; set; }

    /// <summary>Tıklamalar alttaki pencereye geçer, ada soluklaşır.</summary>
    public void SetClickThrough(bool on)
    {
        _through = on;
        PassClicks();
        Opacity = _shadow.Opacity = _glass.Opacity = on ? SeenThrough : 1;
    }

    /// <summary>Ada soluklaşmadan tıklamaları alttakine geçirir.</summary>
    public void SetPassive(bool on)
    {
        if (_passive == on)
            return;
        _passive = on;
        PassClicks();
    }

    private bool _uncaptured;

    /// <summary>Oyunu büyüten program ekranı kopyalar; ada o görüntüye girerse büyütülmüş hâli ikinci kez, başka yerde görünürdü.</summary>
    public void SetUncaptured(bool on)
    {
        if (_uncaptured == on)
            return;
        _uncaptured = on;
        foreach (nint window in new[] { new WindowInteropHelper(this).Handle, _shadow.Handle, _glass.Handle })
            NativeMethods.SetUncaptured(window, on);
    }

    private void PassClicks()
    {
        nint handle = new WindowInteropHelper(this).Handle;
        nint style = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE,
            _through || _passive ? style | NativeMethods.WS_EX_TRANSPARENT : style & ~NativeMethods.WS_EX_TRANSPARENT);
    }

    /// <summary>Hapların ekranda kapladığı yer (fiziksel piksel).</summary>
    public PixelRect ScreenArea()
    {
        var area = Rect.Union(Rect.Union(Rect.Union(_main.Bounds, _mini.Bounds), _side.Bounds), _bubble.Bounds);
        Point from = PointToScreen(area.TopLeft), to = PointToScreen(area.BottomRight);
        return new((int)from.X, (int)from.Y, (int)to.X, (int)to.Y);
    }

    /// <summary>Kapalı adada bu noktadaki hapın içeriği.</summary>
    public ContentKey? ContentAt(Point at) => _snapshot switch
    {
        { Mode: IslandMode.Split or IslandMode.Notification, Mini: { } mini } when _mini.Bounds.Contains(at) => mini.Key,
        { Mode: IslandMode.Closed or IslandMode.Split } when _bubble.Bounds.Contains(at) && _badges?.KeyAt(at.X - _bubble.Bounds.Left) is { } badge => badge,
        { ClosedLyrics: { } song } when _lyric.Bounds.Contains(at) => song.Key,
        { Mode: IslandMode.Closed or IslandMode.Split } s => s.Main?.Key,
        _ => null,
    };

    /// <summary>Kapalı adanın solundaki balon. Ada yerinde kalır; balon sol ucunun içinden çıkar ve oraya döner.</summary>
    private void ShowBubble(IslandSnapshot snapshot)
    {
        double width = 0;
        if (snapshot.Mode is IslandMode.Closed or IslandMode.Split && snapshot.Badges.Count > 0)
        {
            if (_badges?.TrySet(snapshot.Badges) != true)
                _badges = new BadgeStrip(_view, snapshot.Badges, _theme.ClosedHeight);
            width = _bubble.Fresh().Show(_badges, _badges).Width;
        }
        _bubbleSpace = width > 0 ? _theme.PillGap + width : 0;
        _bubble.PillWidth.Target = width;
        _bubble.PillHeight.Target = width > 0 ? _theme.ClosedHeight : 0;
        _bubble.CenterX.Target = width > 0 ? _edges.Left - _theme.PillGap - width / 2 : _edges.Left + _theme.ClosedHeight / 2;
    }

    /// <summary>İkinci menü (açıkken) ve söz hapı (kapalıyken). Sözün satırını saat yazar.</summary>
    private void ShowSide(IslandSnapshot snapshot)
    {
        // Yazılan kutu, arada gelen mesajla veya silinen bildirimle kaybolmasın.
        if (snapshot.Typing)
            return;
        var companion = snapshot.Companion;
        if (snapshot.Under is { } under)
        {
            if (_under?.TryUpdate(under.Content) != true)
                _under = new NoticeView(_view, under.Content);
            Attach(_side, _side.Fresh().Show((IslandMode.Notification, under.Key), _under.Root), LyricsPlace.Below);
        }
        else if (companion is { Content.Lyrics: null })
        {
            if (_sidePage?.TryUpdate(companion) != true)
            {
                _sidePage = Pages.Page.Create(companion, _view, _input);
                if (companion.Content.Sliders?.Count is { } count)
                    _sidePage.Root.Height = 32 * (count <= 2 ? count : (count + 1) / 2);
                // Sütunlar üstteki sayfayla aynı hizada dursun.
                _sidePage.Root.Margin = new Thickness(_theme.PagePadding, 12, _theme.PanelWidth - _theme.PagePadding - _theme.PageWidth, 12);
            }
            Attach(_side, _side.Fresh().Show(companion.Key, _sidePage.Root), LyricsPlace.Below);
        }
        else if (companion is null)
        {
            Retract(_side);
        }
        if (snapshot.ClosedLyrics is null)
            Retract(_lyric);
        _clock.Set(snapshot.ClosedLyrics ?? (companion is { Content.Lyrics: not null } ? companion : null));
    }

    /// <summary>
    /// Ada normalde etkin pencere olmaz. Yazarken olur, bitince klavye önceki pencereye geri verilir.
    /// </summary>
    private void TakeKeyboard(bool take)
    {
        nint handle = new WindowInteropHelper(this).Handle;
        nint style = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE);
        if (take)
        {
            _previousWindow = NativeMethods.GetForegroundWindow();
            NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE, style & ~NativeMethods.WS_EX_NOACTIVATE);
            Activate();
            return;
        }
        Keyboard.ClearFocus();
        NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE, style | NativeMethods.WS_EX_NOACTIVATE);
        // Kullanıcı kendisi başka pencereye geçtiyse oraya karışılmaz.
        if (NativeMethods.GetForegroundWindow() == handle && _previousWindow != 0)
            NativeMethods.SetForegroundWindow(_previousWindow);
    }

    /// <summary>Deneme kipi: yanıt kutusuna tıklanmış gibi.</summary>
    public void FocusReply() => (_snapshot?.Menu is null ? (_sidePage as Pages.DetailPage)?.Reply : _menu.Reply)?.Focus();

    private void ShowLine(int index)
    {
        if (_snapshot is not { } snapshot || (snapshot.ClosedLyrics ?? snapshot.Companion) is not { Content.Lyrics: { } lyrics })
            return;
        var place = snapshot.LyricsPlace;
        bool below = place == LyricsPlace.Below;
        var pill = snapshot.ClosedLyrics is null ? _side : _lyric;
        var identity = (lyrics, index, below);
        pill.Fresh();
        Size size;
        if (pill == _side)
        {
            size = below ? new(_theme.PanelWidth, _theme.LyricsHeight) : new(_theme.LyricsSideWidth, _theme.PanelHeight);
            if (!pill.Content.IsShown(identity))
                pill.Content.Show(identity, LyricsView.Panel(_view, lyrics, index, size));
        }
        else
        {
            if (!pill.Content.IsShown(identity))
                _lineSize = pill.Content.Show(identity, LyricsView.Pill(_view, lyrics, index,
                    below ? _theme.LyricPillWidth : _theme.LyricPillSideWidth, _theme.LyricPillHeight));
            size = _lineSize;
        }
        Attach(pill, size, place);
        _animator.Start();
    }

    /// <summary>Hapı ana hapın altına veya yanına koyar; kapalıysa oradan büyüyerek çıkar.</summary>
    private void Attach(PillView pill, Size size, LyricsPlace place)
    {
        pill.PillWidth.Target = size.Width;
        pill.PillHeight.Target = size.Height;
        (pill.CenterX.Target, pill.Top.Target) = place switch
        {
            LyricsPlace.Left => (_edges.Left - _bubbleSpace - _theme.SideGap - size.Width / 2, SideTop(size)),
            LyricsPlace.Right => (_edges.Right + _theme.SideGap + size.Width / 2, SideTop(size)),
            _ => ((_edges.Left + _edges.Right) / 2, _edges.Bottom + _theme.SideGap),
        };
    }

    private double SideTop(Size size) => _theme.TopMargin + Math.Max(0, _edges.Bottom - _theme.TopMargin - size.Height) / 2;

    private void Retract(PillView pill)
    {
        pill.PillWidth.Target = pill.PillHeight.Target = 0;
        pill.CenterX.Target = _main.CenterX.Target;
        pill.Top.Target = _theme.TopMargin + _theme.ClosedHeight / 2;
    }

    /// <summary>Şarkı varken adanın her yeri kapağın rengini alır; hangi sayfada olduğu fark etmez.</summary>
    private void SetTheme(IslandSnapshot snapshot)
    {
        var color = _view.ColorOf(snapshot.Song?.Content.Icon);
        _view.SetTheme(color);
        foreach (var pill in new[] { _main, _mini, _side, _lyric, _bubble })
            pill.SetTint(color);
    }

    private Size ShowMain(IslandSnapshot snapshot)
    {
        switch (snapshot.Mode)
        {
            case IslandMode.Expanded when snapshot.Menu is not null:
                // Pencereden ayrı duran öğe yerleşmez: menü önce yerine konur, yoksa kapanırken açık olan sayfanın boyuyla ölçülür.
                if (PresentationSource.FromVisual(_menu.Root) is null)
                    _main.Content.Show(nameof(BigMenu), _menu.Root, fromTop: true);
                _menu.Update(snapshot);
                return _main.Content.Show(nameof(BigMenu), _menu.Root, fromTop: true);
            case IslandMode.Expanded:
                _panel.Update(snapshot);
                return _main.Content.Show(IslandMode.Expanded, _panel.Root);
            case IslandMode.Notification:
                var notice = snapshot.Notification!;
                if (_notice is null || !_notice.TryUpdate(notice.Content))
                    _notice = new NoticeView(_view, notice.Content);
                return _main.Content.Show((IslandMode.Notification, notice.Key), _notice.Root);
            default:
                if (snapshot.Face is { } face)
                {
                    // Şarkı değişince yeni ad eskisinin yerine zıplamasın, geçiş yapsın.
                    return Show(_main, (snapshot.Main?.Key, snapshot.Main?.Content.Layout == IslandLayout.Media ? snapshot.Main.Content.Title : null), ref _closed, face);
                }
                return Show(_main, snapshot.Main?.Key ?? default, ref _compact, snapshot.Main,
                    () => _view.Compact(snapshot.Main?.Content, snapshot.Main?.ReceivedAt ?? 0));
        }
    }

    private Size ShowMini(IslandSnapshot snapshot, ContentEntry mini)
    {
        _mini.Fresh();
        return snapshot.MiniFace is { } face
            ? Show(_mini, mini.Key, ref _miniClosed, face)
            : Show(_mini, mini.Key, ref _miniFace, mini, () => _view.Mini(mini.Content, mini.ReceivedAt));
    }

    private Size Show(PillView pill, object identity, ref ClosedView? closed, ClosedFace face)
    {
        bool resized = false;
        if (closed is null || !pill.Content.IsShown(identity) || !closed.TryUpdate(face, out resized))
        {
            closed = new ClosedView(_view, face);
            resized = true;
        }
        return pill.Content.Show(identity, closed.Root, resized);
    }

    /// <summary>Görünüm aynı kalacaksa eldekini kullanır; hap boşuna yeniden kurulmaz.</summary>
    private static Size Show(PillView pill, object identity, ref (ContentEntry? Entry, FrameworkElement? View) face,
        ContentEntry? entry, Func<FrameworkElement> create)
    {
        bool changed = face.View is null || !ContentView.LooksSame(face.Entry, entry);
        if (changed)
            face = (entry, create());
        return pill.Content.Show(identity, face.View!, changed);
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        // Kaydırıcının üstündeyken de sayfa değişir; değer yalnızca sürükleyerek değişir.
        e.Handled = true;
        // Uzun yazının üstündeyken yazı kayar.
        for (var over = e.OriginalSource as DependencyObject; over is Visual; over = VisualTreeHelper.GetParent(over))
        {
            if (over is LongText text && text.Wheel(e.Delta))
                return;
        }
        bool home = _snapshot?.Menu is { Page: null };
        if (home && _menu.Wheel(e.Delta))
            return;
        if (_wheel.Add(e.Delta) is not 0 and var steps)
            (home ? _input.ScrollHome : _input.ScrollPage)(steps);
    }

    private void ApplyFrame()
    {
        _panel.ApplyFrame();
        _main.ApplyFrame();
        _mini.ApplyFrame();
        _bubble.ApplyFrame();
        _side.ApplyFrame();
        _lyric.ApplyFrame();
        _shadow.Follow(_main, _mini, _side, _lyric, _bubble);
        _glass.Follow(IsVisible && Looks.Current.Alpha < 1, _main, _mini, _side, _lyric, _bubble);
        // Yayın tamamen durması beklenmez: gözden çıkar çıkmaz geçilir.
        if (_next is not null && IsOut(_main) && IsOut(_mini) && IsOut(_side) && IsOut(_lyric) && IsOut(_bubble))
            Arrive();
    }

    private bool IsOut(PillView pill) => pill.Top.Value + pill.PillHeight.Value <= -_theme.TopMargin;

    public bool IsLeaving => _next is not null;

    /// <summary>Ada yukarı çıkar, sonra öteki ekranda yukarıdan iner. Görünmüyorsa hemen geçer.</summary>
    public void Leave(ScreenInfo next)
    {
        if (!IsVisible || _snapshot is not { Mode: not IslandMode.Hidden } snapshot)
        {
            Place(next);
            return;
        }
        // Yoldan geri dönüldüyse olduğu ekranda yeniden iner.
        _next = next.Id == _screen?.Id ? null : next;
        if (_next is null)
            _screen = next;
        Apply(snapshot);
    }

    /// <summary>Pencereler taşınmadan önce boş kareleri çizilmiş olmalı; yoksa yeni ekranda bir an eski gölge görünür.</summary>
    private void Arrive()
    {
        if (_arriving)
            return;
        _arriving = true;
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            _arriving = false;
            // Beklerken vazgeçilmiş veya hemen yerleştirilmiş olabilir.
            if (_next is not { } next)
                return;
            Place(next);
            foreach (var pill in new[] { _main, _mini, _side, _lyric, _bubble })
                pill.Top.SnapTo(-pill.PillHeight.Value - 2 * _theme.TopMargin);
            if (_snapshot is not { } snapshot)
                return;
            Apply(snapshot);
            if (Quick && !Motion.Reduced)
            {
                foreach (var pill in new[] { _main, _mini, _side, _lyric, _bubble })
                    pill.Top.Advance(QuickStart);
            }
        });
    }

    private void OnSettled()
    {
        if (_next is not null)
            Arrive();
        // Kapanan hapın düğmeleri ekran okuyucuda görünmeye devam etmesin.
        foreach (var pill in new[] { _mini, _side, _lyric, _bubble })
            pill.Fresh();
        if (_snapshot?.Mode == IslandMode.Hidden)
        {
            Hide();
            _shadow.Hide();
            _glass.Follow(false);
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!;
        nint style = NativeMethods.GetWindowLongPtr(source.Handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLongPtr(source.Handle, NativeMethods.GWL_EXSTYLE,
            style | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);
        source.AddHook(WndProc);
        Place();
    }

    public void KeepOnTop()
    {
        if (IsVisible)
            NativeMethods.KeepOnTop(new WindowInteropHelper(this).Handle);
    }

    /// <summary>Ekranlar takıldı, çıkarıldı veya ayarları değişti.</summary>
    public event Action? DisplayChanged;

    public void Place(ScreenInfo screen)
    {
        (_screen, _next) = (screen, null);
        new WindowInteropHelper(this).EnsureHandle();
        Place();
    }

    /// <summary>Bu ekranda artık ada yok.</summary>
    public void Retire()
    {
        _clock.Set(null);
        _menu.Stop();
        _next = null;
        _animator.Stop();
        Hide();
        Close();
        _shadow.Close();
        _glass.Dispose();
    }

    private void Place()
    {
        if (_screen is null)
            return;
        var target = IslandPlacement.TopCenter(_screen.Bounds, _screen.Scale, _theme.WindowWidth, _theme.WindowHeight);
        _glass.Place(target, _screen.Scale);
        _shadow.Place(target);
        NativeMethods.SetWindowPos(new WindowInteropHelper(this).Handle, NativeMethods.HWND_TOPMOST,
            target.Left, target.Top, target.Width, target.Height, NativeMethods.SWP_NOACTIVATE);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            handled = true;
            return NativeMethods.MA_NOACTIVATE;
        }
        // WPF kendi boyutlandırmasını bitirdikten sonra yerleştir.
        if (msg == NativeMethods.WM_DPICHANGED)
            Dispatcher.BeginInvoke(() => Place());
        if (msg == NativeMethods.WM_DISPLAYCHANGE)
            Dispatcher.BeginInvoke(() => DisplayChanged?.Invoke());
        return 0;
    }
}
