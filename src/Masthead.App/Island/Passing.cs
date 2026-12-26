using System.Windows;
using Masthead.App.Platform;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Adanın görmezden gelindiği tuş; bütün ekranlardaki adalar için aynıdır.</summary>
internal static class Passing
{
    public static PassKey Key { get; private set; }

    public static event Action? Changed;

    public static void Set(PassKey key)
    {
        if (key == Key)
            return;
        Key = key;
        Changed?.Invoke();
    }

    public static bool IsDown() => Key != PassKey.Off && Key.IsPressed(NativeMethods.IsKeyDown(0x11), NativeMethods.IsKeyDown(0x12), NativeMethods.IsKeyDown(0x10));

    /// <summary>Sürüklerken basılı tuşları yalnızca sürüklemenin kendisi söyler.</summary>
    public static bool IsDown(DragDropKeyStates keys) =>
        Key.IsPressed(keys.HasFlag(DragDropKeyStates.ControlKey), keys.HasFlag(DragDropKeyStates.AltKey), keys.HasFlag(DragDropKeyStates.ShiftKey));
}
