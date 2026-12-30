namespace Masthead.GHelper;

/// <summary>G-Helper'ın belgelediği, modu doğrudan seçen kısayollar (Ctrl+Shift+Alt+F16–F18).</summary>
/// <param name="Mode"><c>performance_mode</c> değeri.</param>
/// <param name="Key">Windows sanal tuş kodu.</param>
public sealed record ModeKey(string Action, int Mode, ushort Key);

public static class ModeKeys
{
    /// <summary>Sessiz, dengeli, turbo sırasıyla.</summary>
    public static IReadOnlyList<ModeKey> All { get; } = [new("mode-2", 2, 0x7F), new("mode-0", 0, 0x80), new("mode-1", 1, 0x81)];

    public static ModeKey? Find(string action) => All.FirstOrDefault(k => k.Action == action);
}
