namespace Masthead.Keys;

/// <summary>
/// Ada ile yönetici olarak çalışan tuş yardımcısı arasındaki dil: pencere mesajları. Yardımcı yalnızca adanın seçtiği kısayolu Windows'a
/// kaydeder ve basılınca adaya söyler; başka tuş görmez.
/// </summary>
internal static class KeySignal
{
    public const string Name = "Masthead Keys", Entry = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MastheadKeys";
    /// <summary>Adanın programı; yardımcı yalnızca onunla konuşur.</summary>
    public const string Island = "Masthead";
    /// <summary>Yardımcının gizli penceresinin başlığı; dil değişirse sondaki sayı artar.</summary>
    public const string Window = "Masthead Keys 1";
    /// <summary>wParam: basışların gönderileceği pencere. Yardımcı o pencerenin programıyla birlikte kapanır.</summary>
    public const int Hello = 0x8000 + 0x4D1;
    /// <summary>wParam: kısayolun numarası; lParam: <see cref="Pack"/>, 0 ise bırakılır.</summary>
    public const int Set = 0x8000 + 0x4D2;
    /// <summary>Windows'un kısayol mesajı; adaya aynısı gönderilir.</summary>
    public const int Pressed = 0x0312;
    public const int MostShortcuts = 8;

    private const int Shift = 4, AllModifiers = 15;

    public static int Pack(int modifiers, int key) => modifiers << 16 | key;

    public static (int Modifiers, int Key) Unpack(long value) => ((int)(value >> 16) & 0xFFFF, (int)value & 0xFFFF);

    /// <summary>
    /// Yardımcı yönetici olduğu için kendisine söylenene güvenmez: yazı yazarken basılan tuşlar tek başına hiç dinlenmez.
    /// Masthead.Core'daki Shortcut.IsUsable ve IsSingle ile aynı olmalı.
    /// </summary>
    public static bool IsAllowed(int modifiers, int key)
    {
        if (modifiers is < 0 or > AllModifiers)
            return false;
        bool single = key is (>= 0x21 and <= 0x24) or 0x2D or 0x2E or (>= 0x70 and <= 0x87);
        bool named = single || key is 0x20 or (>= 0x25 and <= 0x28) or (>= '0' and <= '9') or (>= 'A' and <= 'Z');
        return (modifiers & ~Shift) != 0 ? named : single;
    }
}
