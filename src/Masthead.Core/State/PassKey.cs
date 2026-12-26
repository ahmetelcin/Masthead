namespace Masthead.Core.State;

/// <summary>Fare adanın üstündeyken basılınca tıklamaları alttakine geçiren tuş.</summary>
public enum PassKey { Ctrl, Alt, Shift, Off }

public static class PassKeys
{
    /// <summary>AltGr, Ctrl ve Alt birlikte sayılır; ikisi için de geçmez.</summary>
    public static bool IsPressed(this PassKey key, bool ctrl, bool alt, bool shift) => key switch
    {
        PassKey.Ctrl => ctrl && !alt,
        PassKey.Alt => alt && !ctrl,
        PassKey.Shift => shift,
        _ => false,
    };
}
