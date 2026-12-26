using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Kullanıcının seçtiği görünüm; bütün adalar ve ayarlar penceresi için aynıdır. Yalnızca arayüz thread'inden kullanılır.</summary>
internal static class Looks
{
    public static IslandLook Current { get; private set; } = new();

    public static event Action? Changed;

    public static void Set(IslandLook look)
    {
        if (look == Current)
            return;
        Current = look;
        Changed?.Invoke();
    }

    private static readonly Windows.UI.ViewManagement.UISettings System = new();

    /// <summary>Windows'un koyu görünümde kullandığı vurgu rengini okur ve izler.</summary>
    public static void WatchWindows(Action<Action> onUi)
    {
        void Read()
        {
            var c = System.GetColorValue(Windows.UI.ViewManagement.UIColorType.AccentLight2);
            var next = new Rgb(c.R, c.G, c.B);
            if (next == ThemeColors.WindowsAccent)
                return;
            ThemeColors.WindowsAccent = next;
            Changed?.Invoke();
        }
        Read();
        System.ColorValuesChanged += (_, _) => onUi(Read);
    }

    public static Color ToColor(this Rgb c) => Color.FromRgb(c.R, c.G, c.B);
}
