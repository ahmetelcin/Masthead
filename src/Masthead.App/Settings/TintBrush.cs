using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Masthead.App.Island;
using Masthead.Core.Content;

namespace Masthead.App.Settings;

/// <summary>Adanın zemini: çalan şarkının rengi, yoksa temanınki. Okunaklı kalsın diye saydam olmaz.</summary>
internal sealed class TintBrush
{
    private readonly GradientStop _top = new(PillView.TopShade(null), 0), _bottom = new(PillView.BottomShade(PillView.TopShade(null)), 1);
    private Color _color = PillView.TopShade(null);

    public TintBrush() => Brush = new LinearGradientBrush([_top, _bottom], new Point(0, 0), new Point(0, 1));

    public Brush Brush { get; }

    public void Set(CoverColor? color)
    {
        var next = PillView.TopShade(color);
        if (next == _color)
            return;
        _color = next;
        var time = TimeSpan.FromMilliseconds(300);
        _top.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(next, time).Paced());
        _bottom.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(PillView.BottomShade(next), time).Paced());
    }
}
