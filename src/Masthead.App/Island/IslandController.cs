using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Masthead.App.Platform;
using Masthead.Core.Display;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>
/// Durum makinesini bir ekrandaki pencereye bağlar. Ada birden çok ekrandaysa hepsi aynı bilgiyi gösterir;
/// yalnızca <see cref="IslandScreens.Active"/> olan açılır.
/// </summary>
internal sealed class IslandController : IDisposable
{
    // Ekranın üstünden geçen fare adayı açmasın, kenardan kısa taşma da kapatmasın.
    private static readonly TimeSpan OpenDelay = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan CloseDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>Tuş (<see cref="Passing"/>) yalnızca fare adanın üstündeyken sorulur; klavye dinlenmez.</summary>
    private static readonly TimeSpan KeyCheck = TimeSpan.FromMilliseconds(30);

    private readonly IslandStateMachine _state;
    private readonly IslandScreens _screens;
    private readonly DispatcherTimer _hoverTimer = new(DispatcherPriority.Input);
    private readonly DispatcherTimer _keyTimer = new(DispatcherPriority.Input) { Interval = KeyCheck };
    private readonly ClickThrough _through = new();
    private readonly bool _testing;

    /// <param name="testing">Gerçek imlece ve klavyeye bakılmaz, <see cref="CheckKey"/> dışarıdan çağrılır.</param>
    public IslandController(IslandStateMachine state, IslandScreens screens, IslandWindow window, ScreenInfo screen, bool testing)
    {
        (_state, _screens, Window, Screen, _testing) = (state, screens, window, screen, testing);
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            if (!_through.Active)
                SetHovered(Window.IsMouseOver, Mouse.GetPosition(Window));
        };
        _keyTimer.Tick += (_, _) =>
        {
            var (x, y) = NativeMethods.CursorPosition();
            CheckKey(Window.IsMouseOver, x, y, Passing.IsDown(), NativeMethods.IsMouseDown());
        };
        window.MouseEnter += (_, _) =>
        {
            RestartHover(OpenDelay);
            _keyTimer.IsEnabled = !_testing;
        };
        window.MouseLeave += (_, _) => RestartHover(CloseDelay);
        window.Place(screen);
        _state.Changed += Apply;
    }

    public IslandWindow Window { get; }

    public ScreenInfo Screen { get; private set; }

    /// <param name="slide">Ada bulunduğu ekrandan yukarı çıkar, yeni ekranda yukarıdan iner.</param>
    public void MoveTo(ScreenInfo screen, bool slide)
    {
        slide &= screen.Id != Screen.Id || Window.IsLeaving;
        Screen = screen;
        Window.Quick = _screens.Choice.Speed == FollowSpeed.Fast;
        if (slide && _screens.Choice.Speed != FollowSpeed.Instant)
            Window.Leave(screen);
        else
            Window.Place(screen);
    }

    public void Refresh() => Apply(_state.Current);

    private void Apply(IslandSnapshot snapshot)
    {
        var island = _screens.IslandOn(Screen);
        if (_screens.IsAnnouncing(Screen))
            snapshot = snapshot.InGame(new()); // Oyun moduna geçildiğini yazar, sonra gizlenir.
        else if (island == GameIsland.Hidden)
            snapshot = snapshot.InGame(_state.GameOptions);
        else if (island == GameIsland.Slim)
            snapshot = snapshot.Slim(_state.GameOptions);
        else if (_screens.IsExtra(this))
            snapshot = snapshot.InGame(new()); // Oyun kapandı; öteki ekrandaki ada birazdan buraya döner.
        else if (_screens.Active != this && snapshot.Elsewhere is { } closed)
            snapshot = closed;
        else if (_screens.ShowsOnlyInGame)
            snapshot = snapshot.BesideGame(_state.GameOptions);
        if (_screens.IsCovered(Screen) && _state.Lyrics.Mode == LyricsMode.WhenClear && snapshot.ClosedLyrics is not null)
            snapshot = snapshot with { ClosedLyrics = null };
        // Oyunun üstünde görünen hap fareyi ve tıklamayı oyundan almaz.
        Window.SetPassive(island != GameIsland.Normal);
        Window.SetUncaptured(_screens.IsScaled(Screen));
        Window.Apply(snapshot);
    }

    public void SetHovered(bool hovered, Point at)
    {
        if (hovered)
            _screens.Activate(this);
        else if (_screens.Active != this)
            return; // Fare öteki ekrandaki adaya geçti, açık olan artık o.
        _state.SetHovered(hovered, Window.ContentAt(at));
    }

    /// <returns>Tıklamalar ve sürüklenenler alttakine geçiyor.</returns>
    public bool CheckKey(bool over, int x, int y, bool key, bool held)
    {
        bool was = _through.Active, active = _through.Update(over, Window.ScreenArea(), x, y, key, _state.IsBusy, held);
        if (active != was)
        {
            Window.SetClickThrough(active);
            if (active && _screens.Active == this)
                _state.Close();
        }
        _keyTimer.IsEnabled = !_testing && (active || over);
        return active;
    }

    private void RestartHover(TimeSpan delay)
    {
        _hoverTimer.Stop();
        _hoverTimer.Interval = delay;
        _hoverTimer.Start();
    }

    public void Dispose()
    {
        _state.Changed -= Apply;
        _hoverTimer.Stop();
        _keyTimer.Stop();
        Window.Retire();
    }
}
