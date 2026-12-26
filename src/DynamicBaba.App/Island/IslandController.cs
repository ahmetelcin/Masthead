using System.Windows.Input;
using System.Windows.Threading;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island;

/// <summary>Durum makinesini pencereye ve tek atımlık zamanlayıcılara bağlar.</summary>
public sealed class IslandController
{
    // Ekranın üstünden geçen fare adayı açmasın, kenardan kısa taşma da kapatmasın.
    private static readonly TimeSpan OpenDelay = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan CloseDelay = TimeSpan.FromMilliseconds(250);

    private static readonly TimeSpan HeldCheck = TimeSpan.FromMilliseconds(250);

    private readonly IslandStateMachine _state;
    private readonly IslandWindow _window;
    private readonly DispatcherTimer _hoverTimer = new(DispatcherPriority.Input);
    private readonly DispatcherTimer _notificationTimer = new(), _underTimer = new();
    private readonly DispatcherTimer _heldTimer = new() { Interval = HeldCheck };
    private NotificationEntry? _timed, _timedUnder;

    public IslandController(IslandStateMachine state, IslandWindow window)
    {
        _state = state;
        _window = window;
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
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
        _window.MouseEnter += (_, _) => RestartHover(OpenDelay);
        _window.MouseLeave += (_, _) => RestartHover(CloseDelay);
        _state.Changed += OnChanged;
        _window.Apply(_state.Current);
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
