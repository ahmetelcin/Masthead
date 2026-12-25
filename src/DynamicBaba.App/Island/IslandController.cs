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
    private readonly DispatcherTimer _notificationTimer = new();
    private readonly DispatcherTimer _heldTimer = new() { Interval = HeldCheck };
    private NotificationEntry? _timed;

    public IslandController(IslandStateMachine state, IslandWindow window)
    {
        _state = state;
        _window = window;
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            _state.SetHovered(_window.IsMouseOver);
        };
        _notificationTimer.Tick += (_, _) =>
        {
            _notificationTimer.Stop();
            _state.NotificationExpired();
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

    private void OnChanged(IslandSnapshot snapshot)
    {
        // Süre yalnızca bildirim gerçekten görünürken işler.
        var visible = snapshot.Mode == IslandMode.Notification ? snapshot.Notification : null;
        if (!ReferenceEquals(visible, _timed))
        {
            _timed = visible;
            _notificationTimer.Stop();
            if (visible is not null)
            {
                _notificationTimer.Interval = visible.Duration;
                _notificationTimer.Start();
            }
        }
        if (_state.HasHeldValues)
            _heldTimer.Start();
        _window.Apply(snapshot);
    }
}
