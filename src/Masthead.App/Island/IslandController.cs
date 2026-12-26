using System.Windows.Input;
using System.Windows.Threading;
using Masthead.App.Platform;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Durum makinesini pencereye ve tek atımlık zamanlayıcılara bağlar.</summary>
public sealed class IslandController
{
    // Ekranın üstünden geçen fare adayı açmasın, kenardan kısa taşma da kapatmasın.
    private static readonly TimeSpan OpenDelay = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan CloseDelay = TimeSpan.FromMilliseconds(250);

    private static readonly TimeSpan HeldCheck = TimeSpan.FromMilliseconds(250);

    /// <summary>Ctrl yalnızca fare adanın üstündeyken sorulur; klavye dinlenmez.</summary>
    private static readonly TimeSpan KeyCheck = TimeSpan.FromMilliseconds(30);

    private readonly IslandStateMachine _state;
    private readonly IslandWindow _window;
    private readonly DispatcherTimer _hoverTimer = new(DispatcherPriority.Input);
    private readonly DispatcherTimer _notificationTimer = new(), _underTimer = new();
    private readonly DispatcherTimer _keyTimer = new(DispatcherPriority.Input) { Interval = KeyCheck };
    private readonly ClickThrough _through = new();
    private readonly DispatcherTimer _heldTimer = new() { Interval = HeldCheck };
    private NotificationEntry? _timed, _timedUnder;

    public IslandController(IslandStateMachine state, IslandWindow window)
    {
        _state = state;
        _window = window;
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            if (_through.Active)
                return;
            _state.SetHovered(_window.IsMouseOver, _window.ContentAt(Mouse.GetPosition(_window)));
        };
        _notificationTimer.Tick += (_, _) =>
        {
            _notificationTimer.Stop();
            _state.NotificationExpired();
        };
        _underTimer.Tick += (_, _) =>
        {
            _underTimer.Stop();
            _state.UnderExpired();
        };
        _heldTimer.Tick += (_, _) =>
        {
            _state.ReleaseHeld();
            _heldTimer.IsEnabled = _state.HasHeldValues;
        };
        _keyTimer.Tick += (_, _) =>
        {
            var (x, y) = NativeMethods.CursorPosition();
            CheckKey(_window.IsMouseOver, x, y, NativeMethods.IsCtrlDown(), NativeMethods.IsMouseDown());
        };
        _window.MouseEnter += (_, _) =>
        {
            RestartHover(OpenDelay);
            _keyTimer.IsEnabled = !Testing;
        };
        _window.MouseLeave += (_, _) => RestartHover(CloseDelay);
        _state.Changed += OnChanged;
        _window.Apply(_state.Current);
    }

    /// <summary>Deneme kipi: gerçek imlece ve klavyeye bakılmaz, <see cref="CheckKey"/> dışarıdan çağrılır.</summary>
    public bool Testing { get; init; }

    /// <returns>Tıklamalar ve sürüklenenler alttakine geçiyor.</returns>
    public bool CheckKey(bool over, int x, int y, bool key, bool held)
    {
        bool was = _through.Active, active = _through.Update(over, _window.ScreenArea(), x, y, key, _state.IsBusy, held);
        if (active != was)
        {
            _window.SetClickThrough(active);
            if (active)
                _state.Close();
        }
        _keyTimer.IsEnabled = !Testing && (active || over);
        return active;
    }

    private void RestartHover(TimeSpan delay)
    {
        _hoverTimer.Stop();
        _hoverTimer.Interval = delay;
        _hoverTimer.Start();
    }

    private static void Restart(DispatcherTimer timer, ref NotificationEntry? timed, NotificationEntry? visible)
    {
        if (ReferenceEquals(visible, timed))
            return;
        timed = visible;
        timer.Stop();
        if (visible is null)
            return;
        timer.Interval = visible.Duration;
        timer.Start();
    }

    private void OnChanged(IslandSnapshot snapshot)
    {
        // Süre yalnızca bildirim gerçekten görünürken işler.
        var visible = snapshot.Mode == IslandMode.Notification ? snapshot.Notification : null;
        Restart(_notificationTimer, ref _timed, visible);
        Restart(_underTimer, ref _timedUnder, snapshot.Under);
        if (_state.HasHeldValues)
            _heldTimer.Start();
        _window.Apply(snapshot);
    }
}
