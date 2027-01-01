using System.Windows.Media.Animation;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Kullanıcının akıcılık seçimi. Yalnızca arayüz thread'inden kullanılır.</summary>
internal static class Quality
{
    private static int _most;

    /// <summary>Kullanıcının seçtiği.</summary>
    public static QualityOptions Chosen { get; private set; } = new();

    /// <summary>Şu an geçerli olan; oyun modunda daha az olabilir.</summary>
    public static QualityOptions Current { get; private set; } = new();

    public static event Action? Changed;

    public static void Set(QualityOptions options)
    {
        if (options == Chosen)
            return;
        Chosen = options;
        Current = options.InGame(_most);
        Changed?.Invoke();
    }

    /// <param name="most">Oyun modundaki en çok kare; oyun modu kapalıysa veya sınır yoksa 0.</param>
    public static void Limit(int most)
    {
        if (most == _most)
            return;
        _most = most;
        Current = Chosen.InGame(most);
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
