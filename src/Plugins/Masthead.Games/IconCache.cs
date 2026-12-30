using Masthead.Core.Content;

namespace Masthead.Games;

/// <summary>Bulunan simge saklanır. Bulunamayan arada bir yeniden aranır: inen oyunun simgesi sonradan gelir.</summary>
public sealed class IconCache<T>(Func<T, IslandIcon?> read, TimeProvider? time = null) where T : notnull
{
    public static readonly TimeSpan Again = TimeSpan.FromSeconds(30);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Dictionary<T, (IslandIcon? Icon, long At)> _icons = [];

    public IslandIcon? Get(T key)
    {
        if (_icons.TryGetValue(key, out var known) && (known.Icon is not null || _time.GetElapsedTime(known.At) < Again))
            return known.Icon;
        var icon = read(key);
        _icons[key] = (icon, _time.GetTimestamp());
        return icon;
    }
}
