using System.Reflection;
using Masthead.Core.Content;
using Masthead.Core.Media;

namespace Masthead.Tests;

/// <summary>Bozuk bir eklentinin gönderebileceği rastgele içerik: boş alan, dev metin, NaN, olmayan enum değeri, boş liste elemanı.</summary>
internal sealed class RandomContent(int seed)
{
    private static readonly string?[] Texts = [null, "", " ", "x", "\0", "\uD800", "\uDC00b", "\u202Eters", "a\nb\r\n\tc", "👩‍👩‍👧‍👦", "\uE8EF", new('u', 100_000), new('\u0301', 500), "{\"a\":1}", "../../x", "C:\\x"];
    private static readonly double[] Numbers = [0, 1, -1, 0.5, 2, 1e308, -1e308, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.Epsilon];
    private static readonly long[] Longs = [0, 1, -1, long.MaxValue, long.MinValue, TimeSpan.TicksPerMinute];
    private readonly Random _random = new(seed);

    public IslandContent Next()
    {
        var content = (IslandContent)Create(typeof(IslandContent), 0)!;
        // Kimliği bozuk olan hemen elenir; çoğu ötekilerin de denendiği yere kadar gitsin.
        return _random.Next(8) == 0 ? content : content with { Id = $"id{_random.Next(5)}" };
    }

    private T Pick<T>(IReadOnlyList<T> from) => from[_random.Next(from.Count)];

    private object? Create(Type type, int depth)
    {
        if (Nullable.GetUnderlyingType(type) is { } inner)
            return _random.Next(3) == 0 ? null : Create(inner, depth);
        if (type == typeof(string))
            return _random.Next(3) == 0 ? $"id{_random.Next(5)}" : Pick(Texts);
        if (type == typeof(bool))
            return _random.Next(2) == 0;
        if (type == typeof(double))
            return Pick(Numbers);
        if (type == typeof(int))
            return _random.Next(-5, 200);
        if (type == typeof(long))
            return Pick(Longs);
        if (type == typeof(TimeSpan))
            return new TimeSpan(Pick(Longs));
        if (type.IsEnum)
            return Enum.ToObject(type, _random.Next(-2, 14));
        if (type == typeof(byte[]))
            return Png();
        if (type == typeof(Lyrics))
            return Lyrics.Parse($"[00:0{_random.Next(9)}.00]{Pick(Texts)}\n[99:99.99]b\n[{Pick(Texts)}]c");
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            if (_random.Next(4) == 0)
                return null;
            var item = type.GetGenericArguments()[0];
            var list = Array.CreateInstance(item, _random.Next(6) switch { 0 => 0, 1 => 42, 2 => 500, _ => _random.Next(6) });
            for (int i = 0; i < list.Length; i++)
            {
                if (_random.Next(5) > 0 || item.IsValueType)
                    list.SetValue(Create(item, depth + 1), i);
            }
            return list;
        }
        if (!type.IsValueType && depth > 0 && _random.Next(4) == 0)
            return null;
        var constructor = type.GetConstructors().MaxBy(c => c.GetParameters().Length)!;
        object made = constructor.Invoke([.. constructor.GetParameters().Select(p => Create(p.ParameterType, depth + 1))]);
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite))
            property.SetValue(made, Create(property.PropertyType, depth + 1));
        return made;
    }

    /// <summary>Boş, çöp, kesik ya da boyutu yalan söyleyen PNG.</summary>
    private byte[]? Png()
    {
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        switch (_random.Next(6))
        {
            case 0: return null;
            case 1: return [];
            case 2: _random.NextBytes(png); return png;
            case 3: return png[.._random.Next(png.Length)];
            case 4: png[_random.Next(png.Length)] ^= (byte)_random.Next(256); return png;
            default: return png;
        }
    }
}
