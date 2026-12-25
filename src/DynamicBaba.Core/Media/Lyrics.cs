using System.Globalization;

namespace DynamicBaba.Core.Media;

public readonly record struct LyricLine(TimeSpan At, string Text);

/// <summary>Zamanlı şarkı sözü. Bir kez denetlenir, sonra değişmez; görünüm aynı nesneyi yeniden kurmaz.</summary>
public sealed class Lyrics
{
    public const int MaxLines = 400, MaxLine = 160;

    private Lyrics(LyricLine[] lines) => Lines = lines;

    /// <summary>Zaman sırasıyla. Boş metin, sözsüz bölümdür.</summary>
    public IReadOnlyList<LyricLine> Lines { get; }

    /// <param name="lrc">"[01:23.45] söz" satırları; tekrar eden söz birden çok zaman taşıyabilir.</param>
    /// <returns>Zamanlı satır yoksa <c>null</c>.</returns>
    public static Lyrics? Parse(string? lrc)
    {
        var lines = new List<LyricLine>();
        foreach (string raw in (lrc ?? "").Split('\n'))
        {
            var rest = raw.AsSpan().Trim();
            var times = new List<TimeSpan>();
            while (rest.StartsWith("[") && rest.IndexOf(']') is > 0 and var end && Time(rest[1..end]) is { } at)
            {
                times.Add(at);
                rest = rest[(end + 1)..].TrimStart();
            }
            string text = rest.Length <= MaxLine ? rest.ToString() : string.Concat(rest[..(MaxLine - 1)], "…");
            lines.AddRange(times.Select(at => new LyricLine(at, text)));
        }
        return lines.Exists(l => l.Text.Length > 0) ? new Lyrics([.. lines.OrderBy(l => l.At).Take(MaxLines)]) : null;
    }

    private static TimeSpan? Time(ReadOnlySpan<char> text)
    {
        int colon = text.IndexOf(':');
        return colon > 0
            && int.TryParse(text[..colon], NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) && minutes < 1000
            && double.TryParse(text[(colon + 1)..], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double seconds) && seconds < 60
            ? TimeSpan.FromSeconds(minutes * 60 + seconds) : null;
    }

    /// <returns>O an söylenen satır; ilk satırdan önce -1.</returns>
    public int IndexAt(TimeSpan position)
    {
        int low = 0, high = Lines.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (Lines[middle].At <= position)
                low = middle + 1;
            else
                high = middle;
        }
        return low - 1;
    }
}
