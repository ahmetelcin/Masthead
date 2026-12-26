using System.Runtime.InteropServices;
using System.Windows;
using ComData = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace Masthead.App.Platform;

/// <summary>
/// Deneme kipi: Windows'un sürüklemede yaptığı çağrıları imleci oynatmadan yapar.
/// Pencerenin kayıtlı bırakma hedefi kullanılır; hedef işaretçisini Windows pencere özelliğinde tutar.
/// </summary>
internal static unsafe partial class TestDrop
{
    private const int Enter = 3, Over = 4, Leave = 5, Drop = 6;

    /// <param name="step">0 üstüne gel, 1 bırak, 2 vazgeç.</param>
    /// <param name="at">Ekran konumu, piksel (x alt, y üst 32 bit).</param>
    /// <returns>Adanın kabul ettiği işlem (<see cref="DragDropEffects"/>).</returns>
    public static int Run(nint hwnd, int step, long at, string[] files, bool ctrl)
    {
        nint target = GetProp(hwnd, "OleDropTargetInterface");
        if (target == 0)
            return -1;
        var calls = *(nint**)target;
        nint data = Marshal.GetComInterfaceForObject(new DataObject(DataFormats.FileDrop, files), typeof(ComData));
        uint leftButton = ctrl ? 9u : 1; // MK_LBUTTON, MK_CONTROL
        uint effect = (uint)(DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        try
        {
            _ = step switch
            {
                0 => ((delegate* unmanaged<nint, nint, uint, long, uint*, int>)calls[Enter])(target, data, leftButton, at, &effect),
                1 => ((delegate* unmanaged<nint, nint, uint, long, uint*, int>)calls[Drop])(target, data, 0, at, &effect),
                _ => ((delegate* unmanaged<nint, int>)calls[Leave])(target),
            };
            if (step == 0)
                _ = ((delegate* unmanaged<nint, uint, long, uint*, int>)calls[Over])(target, leftButton, at, &effect);
            return (int)effect;
        }
        finally
        {
            Marshal.Release(data);
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "GetPropW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetProp(nint hwnd, string name);
}
