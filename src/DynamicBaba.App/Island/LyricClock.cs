using System.Diagnostics;
using System.Windows.Threading;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island;

/// <summary>O an söylenen satırı bildirir. Yalnızca bir sonraki satırın zamanı gelince uyanır.</summary>
public sealed class LyricClock
{
    /// <summary>Satır geçişi biraz sürer; söz, söylenirken okunur durumda olsun.</summary>
    private static readonly TimeSpan Lead = TimeSpan.FromMilliseconds(200);

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private readonly Action<int> _show;
    private ContentEntry? _entry;

    public LyricClock(Action<int> show)
    {
        _show = show;
        _timer.Tick += (_, _) => Tick();
    }

    /// <param name="entry">Sözü ve süresi olan içerik; yoksa saat durur.</param>
    public void Set(ContentEntry? entry)
    {
        _entry = entry;
        Tick();
    }

    private void Tick()
    {
        _timer.Stop();
        if (_entry?.Content is not { Lyrics: { } lyrics, Timeline: { } timeline })
            return;
        var position = timeline.PositionAt(Stopwatch.GetElapsedTime(_entry.ReceivedAt)) + Lead;
        int index = lyrics.IndexAt(position);
        _show(index);
        if (timeline.Rate > 0 && index + 1 < lyrics.Lines.Count)
        {
            _timer.Interval = (lyrics.Lines[index + 1].At - position) / timeline.Rate + TimeSpan.FromMilliseconds(5);
            _timer.Start();
        }
    }
}
