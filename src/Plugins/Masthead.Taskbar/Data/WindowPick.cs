namespace Masthead.Taskbar;

/// <param name="AppId">Pencerenin veya sürecinin uygulama kimliği.</param>
/// <param name="Path">Sürecin programı.</param>
public sealed record WindowInfo(nint Handle, string? AppId, string? Path, string Class);

public static class WindowPick
{
    private const string Explorer = "Microsoft.Windows.Explorer";

    /// <summary>Görev çubuğu düğmesinin penceresi. Pencereler öndekinden geriye sıralı verilir.</summary>
    /// <returns>Bulunamazsa 0.</returns>
    public static nint Choose(IEnumerable<WindowInfo> windows, string automationId, string? programPath)
    {
        string id = automationId.StartsWith("Appid: ", StringComparison.OrdinalIgnoreCase) ? automationId[7..] : automationId;
        nint byPath = 0;
        foreach (var window in windows)
        {
            if (string.Equals(window.AppId, id, StringComparison.OrdinalIgnoreCase))
                return window.Handle;
            // Gezgin'in pencereleri kimlik taşımaz; masaüstü ve görev çubuğu da onun sürecidir.
            bool match = id.Equals(Explorer, StringComparison.OrdinalIgnoreCase)
                ? window.Class is "CabinetWClass" or "OperationStatusWindow"
                : programPath is not null && string.Equals(window.Path, programPath, StringComparison.OrdinalIgnoreCase);
            if (match && byPath == 0)
                byPath = window.Handle;
        }
        return byPath;
    }
}
