using System.Windows.Media.Animation;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Kullanıcının akıcılık seçimi. Yalnızca arayüz thread'inden kullanılır.</summary>
internal static class Quality
{
    public static QualityOptions Current { get; private set; } = new();

    public static event Action? Changed;

    public static void Set(QualityOptions options)
    {
        if (options == Current)
            return;
        Current = options;
        Changed?.Invoke();
    }

    /// <summary>WPF'in kendi yürüttüğü animasyona da kare sınırını uygular.</summary>
    public static T Paced<T>(this T animation) where T : Timeline
    {
        if (Current.Fps > 0)
            Timeline.SetDesiredFrameRate(animation, Current.Fps);
        return animation;
    }
}
