using System.Diagnostics;
using System.Windows.Threading;
using Masthead.Core.Content;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>O an söylenen satırı bildirir. Yalnızca bir sonraki satırın zamanı gelince uyanır.</summary>
public sealed class LyricClock
{
    /// <summary>Satır geçişi biraz sürer; söz, söylenirken okunur durumda olsun.</summary>
    private static readonly TimeSpan Lead = TimeSpan.FromMilliseconds(200), LongestWait = TimeSpan.FromMinutes(10);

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
            // Çok yavaş çalan parçada süre, zamanlayıcının taşıyabileceğini aşabilir; erken uyanmanın zararı yoktur.
            double wait = (lyrics.Lines[index + 1].At - position).TotalMilliseconds / timeline.Rate + 5;
            _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(wait, 5, LongestWait.TotalMilliseconds));
            _timer.Start();
        }
    }
}
