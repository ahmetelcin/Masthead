using System.Windows;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Kullanıcının animasyon seçimi. Yalnızca arayüz thread'inden kullanılır.</summary>
internal static class Motion
{
    public static MotionMode Mode { get; private set; }

    public static bool Reduced => Mode == MotionMode.Reduced || Mode == MotionMode.Windows && !SystemParameters.ClientAreaAnimation;

    /// <summary>Seçim değişti.</summary>
    public static event Action? Changed;

    public static void Set(MotionMode mode)
    {
        if (mode == Mode)
            return;
        Mode = mode;
        Changed?.Invoke();
    }

    /// <summary>Kayan bir şeyin süresi; azaltılmışta hemen yerine geçer.</summary>
    public static Duration Slide(Duration time) => Reduced ? TimeSpan.Zero : time;
}
