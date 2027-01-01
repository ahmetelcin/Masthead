using System.Globalization;
using System.Windows.Media;
using Masthead.App.Logging;
using Masthead.Core.Animation;

namespace Masthead.App.Island;

/// <summary>
/// Yayları ekran karelerinde ilerletir. Render olayına yalnızca hareket sürerken abone kalır;
/// son yay durunca aboneliği bırakır, böylece boşta hiç kare üretilmez.
/// </summary>
public sealed class IslandAnimator(Action applyFrame, Action settled)
{
    internal static readonly bool Trace = Environment.GetEnvironmentVariable("MASTHEAD_TRACE") == "1";

    private readonly List<Spring> _springs = [];
    private readonly HashSet<Spring> _fades = [];
    private readonly FramePacer _pacer = new();
    private bool _running;
    private int _fresh;
    private TimeSpan? _last;
    private int _frames, _slow;
    private TimeSpan _elapsed, _longest;

    /// <param name="fades">Hareket değil solma; animasyonlar azaltılınca da kalır.</param>
    public Spring Add(Spring spring, bool fades = false)
    {
        _springs.Add(spring);
        if (fades)
            _fades.Add(spring);
        return spring;
    }

    public void Remove(Spring spring)
    {
        _springs.Remove(spring);
        _fades.Remove(spring);
    }

    /// <summary>İçerik değiştikten sonraki ilk kare yerleşim yüzünden uzar; hareket o sürede atlayarak ilerlemesin.</summary>
    private const int FreshFrames = 3;
    private const double FreshStep = 1 / 60.0;

    public void Start()
    {
        _fresh = FreshFrames;
        if (_running)
            return;
        _running = true;
        _last = null;
        _pacer.Reset();
        _frames = _slow = 0;
        _elapsed = _longest = TimeSpan.Zero;
        CompositionTarget.Rendering += OnRendering;
    }

    /// <summary>Pencere kapandı; yarım kalan hareket için kare üretilmesin.</summary>
    public void Stop()
    {
        CompositionTarget.Rendering -= OnRendering;
        _running = false;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        // WPF aynı kare için olayı birden çok kez üretebilir.
        if (_last == now)
            return;
        int fps = Quality.Current.Fps;
        if (!_pacer.IsDue(now.TotalSeconds, fps))
            return;
        var step = now - (_last ?? now);
        _last = now;
        _frames++;
        _elapsed += step;
        if (step.TotalMilliseconds > 20)
            _slow++;
        if (step > _longest)
            _longest = step;

        double seconds = step.TotalSeconds;
        if (_fresh > 0)
        {
            _fresh--;
            seconds = Math.Min(seconds, Math.Max(FreshStep, fps > 0 ? 1.0 / fps : 0));
        }
        bool reduced = Motion.Reduced;
        foreach (var spring in _springs)
        {
            if (reduced && !_fades.Contains(spring))
                spring.SnapTo(spring.Target);
            else
                spring.Advance(seconds);
        }
        applyFrame();

        if (!_springs.TrueForAll(s => s.IsSettled))
            return;

        Stop();
        if (Trace)
            FileLog.Write("anim", string.Create(CultureInfo.InvariantCulture,
                $"{_frames} frames, {_elapsed.TotalMilliseconds:F0} ms, longest {_longest.TotalMilliseconds:F1} ms, over 20 ms: {_slow}"));
        settled();
    }
}
