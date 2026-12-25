using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island;

public static class LiveTimeline
{
    /// <summary>
    /// Süre ilerledikçe <paramref name="show"/> çağırır. Zamanlayıcı yalnızca öğe görünürken ve
    /// süre işlerken çalışır.
    /// </summary>
    public static void Attach(FrameworkElement element, IslandTimeline timeline, long receivedAt, Action<TimeSpan> show)
    {
        var timer = new DispatcherTimer();
        void Tick()
        {
            timer.Stop();
            var elapsed = Stopwatch.GetElapsedTime(receivedAt);
            show(timeline.PositionAt(elapsed));
            if (element.IsVisible && timeline.NextTick(elapsed) is { } wait)
            {
                timer.Interval = wait;
                timer.Start();
            }
        }
        timer.Tick += (_, _) => Tick();
        element.IsVisibleChanged += (_, _) => Tick();
        Tick();
    }
}
