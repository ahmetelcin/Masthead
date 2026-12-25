using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island;

/// <summary>
/// Süre ilerledikçe gösterimi yeniler. Zamanlayıcı yalnızca öğe görünürken ve süre işlerken çalışır.
/// </summary>
public sealed class LiveTimeline
{
    private readonly FrameworkElement _element;
    private readonly Action<IslandTimeline, TimeSpan> _show;
    private readonly DispatcherTimer _timer = new();
    private IslandTimeline _timeline;
    private long _receivedAt;

    public LiveTimeline(FrameworkElement element, IslandTimeline timeline, long receivedAt, Action<IslandTimeline, TimeSpan> show)
    {
        _element = element;
        _show = show;
        _timeline = timeline;
        _receivedAt = receivedAt;
        _timer.Tick += (_, _) => Tick();
        element.IsVisibleChanged += (_, _) => Tick();
        Tick();
    }

    public void Set(IslandTimeline timeline, long receivedAt)
    {
        _timeline = timeline;
        _receivedAt = receivedAt;
        Tick();
    }

    private void Tick()
    {
        _timer.Stop();
        var elapsed = Stopwatch.GetElapsedTime(_receivedAt);
        _show(_timeline, _timeline.PositionAt(elapsed));
        if (_element.IsVisible && _timeline.NextTick(elapsed) is { } wait)
        {
            _timer.Interval = wait;
            _timer.Start();
        }
    }
}
