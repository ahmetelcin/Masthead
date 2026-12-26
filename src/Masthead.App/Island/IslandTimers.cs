using System.Windows.Threading;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Durum makinesinin tek atımlık zamanlayıcıları; ada kaç ekranda olursa olsun bir tanedir.</summary>
internal sealed class IslandTimers
{
    private static readonly TimeSpan HeldCheck = TimeSpan.FromMilliseconds(250);

    private readonly IslandStateMachine _state;
    private readonly DispatcherTimer _notificationTimer = new(), _underTimer = new();
    private readonly DispatcherTimer _heldTimer = new() { Interval = HeldCheck };
    private NotificationEntry? _timed, _timedUnder;

    public IslandTimers(IslandStateMachine state)
    {
        _state = state;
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
        _state.Changed += OnChanged;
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
    }
}
