using System.Globalization;
using System.Windows.Media;
using DynamicBaba.App.Logging;
using DynamicBaba.Core.Animation;

namespace DynamicBaba.App.Island;

/// <summary>
/// Yayları ekran karelerinde ilerletir. Render olayına yalnızca hareket sürerken abone kalır;
/// son yay durunca aboneliği bırakır, böylece boşta hiç kare üretilmez.
/// </summary>
public sealed class IslandAnimator(Action applyFrame, Action settled)
{
    private static readonly bool Trace = Environment.GetEnvironmentVariable("DYNAMICBABA_TRACE") == "1";

    private readonly List<Spring> _springs = [];
    private bool _running;
    private TimeSpan? _last;
    private int _frames;
    private TimeSpan _elapsed, _longest;

    public Spring Add(Spring spring)
    {
        _springs.Add(spring);
        return spring;
    }

    public void Remove(Spring spring) => _springs.Remove(spring);

    public void Start()
    {
        if (_running)
            return;
        _running = true;
        _last = null;
        _frames = 0;
        _elapsed = _longest = TimeSpan.Zero;
        CompositionTarget.Rendering += OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        // WPF aynı kare için olayı birden çok kez üretebilir.
        if (_last == now)
            return;
        var step = now - (_last ?? now);
        _last = now;
        _frames++;
        _elapsed += step;
        if (step > _longest)
            _longest = step;

        foreach (var spring in _springs)
            spring.Advance(step.TotalSeconds);
        applyFrame();

        if (!_springs.TrueForAll(s => s.IsSettled))
            return;

        CompositionTarget.Rendering -= OnRendering;
        _running = false;
        if (Trace)
            FileLog.Write("anim", string.Create(CultureInfo.InvariantCulture,
                $"{_frames} kare, {_elapsed.TotalMilliseconds:F0} ms, en uzun {_longest.TotalMilliseconds:F1} ms"));
        settled();
    }
}
