using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Masthead.App.Island;

/// <summary>
/// Müzik çalarken oynayan çubuklar. Gerçek sesi ölçmez. Duraklatınca iner; inince zamanlayıcı durur.
/// Animasyonlar azaltılmışsa çalarken de durur, yalnızca boyları farklıdır.
/// </summary>
public sealed class MusicBars : FrameworkElement
{
    private const int Count = 4;
    private const double BarWidth = 2.5, Gap = 2.5, Low = 0.18;
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(50);

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = Frame };
    private static readonly double[] Still = [0.5, 0.9, 0.65, 0.35];
    private readonly double[] _levels = [Low, Low, Low, Low];
    private double _time;
    private bool _playing;
    private Brush _ink = Brushes.White;

    public MusicBars()
    {
        Width = Count * BarWidth + (Count - 1) * Gap;
        Height = 14;
        _timer.Tick += (_, _) => Advance();
        IsVisibleChanged += (_, _) =>
        {
            Motion.Changed -= Toggle;
            if (IsVisible)
                Motion.Changed += Toggle;
            Toggle();
        };
    }

    public void Set(bool playing, Brush ink)
    {
        if (_ink != ink)
        {
            _ink = ink;
            InvalidateVisual();
        }
        if (_playing == playing)
            return;
        _playing = playing;
        Toggle();
    }

    private void Toggle()
    {
        if (Motion.Reduced)
        {
            _timer.Stop();
            (_playing ? Still : [Low, Low, Low, Low]).CopyTo(_levels, 0);
            InvalidateVisual();
            return;
        }
        _timer.IsEnabled = IsVisible && (_playing || Array.Exists(_levels, l => l != Low));
    }

    private void Advance()
    {
        _time += Frame.TotalSeconds;
        for (int i = 0; i < Count; i++)
        {
            double target = Low;
            if (_playing)
            {
                // Hızları birbirinin katı olmayan iki dalga: tekrar ettiği fark edilmez.
                double wave = Math.Sin(_time * (5.1 + i * 1.3) + i * 1.9) * 0.6 + Math.Sin(_time * (8.7 - i * 0.9) + i) * 0.4;
                target = 0.60 + 0.40 * wave;
            }
            _levels[i] += (Math.Clamp(target, Low, 1) - _levels[i]) * 0.45;
            if (!_playing && _levels[i] - Low < 0.02)
                _levels[i] = Low;
        }
        InvalidateVisual();
        Toggle();
    }

    protected override void OnRender(DrawingContext dc)
    {
        for (int i = 0; i < Count; i++)
        {
            double height = _levels[i] * Height;
            dc.DrawRoundedRectangle(_ink, null, new Rect(i * (BarWidth + Gap), (Height - height) / 2, BarWidth, height), BarWidth / 2, BarWidth / 2);
        }
    }
}
