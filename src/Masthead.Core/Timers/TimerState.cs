using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Masthead.Core.Timers;

/// <summary>Çalışan veya duraklatılmış zamanlayıcı ya da kronometre. Saate göre tutulur; ada kapalıyken ve bilgisayar uyurken de ilerler.</summary>
/// <param name="Length">Geri sayılacak süre; kronometrede <c>null</c>.</param>
/// <param name="Elapsed"><paramref name="Since"/> anına kadar geçen süre.</param>
/// <param name="Since">Son başlama anı; duraklatılmışsa <c>null</c>.</param>
public sealed partial record TimerState(TimeSpan? Length, TimeSpan Elapsed, DateTimeOffset? Since)
{
    public static readonly TimeSpan MaxLength = TimeSpan.FromHours(24);

    public static TimerState Start(TimeSpan? length, DateTimeOffset now) => new(length, TimeSpan.Zero, now);

    public bool IsPaused => Since is null;

    public TimeSpan ElapsedAt(DateTimeOffset now)
    {
        var elapsed = Elapsed + (Since is { } since && now > since ? now - since : TimeSpan.Zero);
        return Length is { } length && elapsed > length ? length : elapsed;
    }

    /// <returns>Kronometrede <c>null</c>.</returns>
    public TimeSpan? LeftAt(DateTimeOffset now) => Length - ElapsedAt(now);

    public bool IsDone(DateTimeOffset now) => LeftAt(now) <= TimeSpan.Zero;

    public TimerState Toggle(DateTimeOffset now) => IsPaused ? this with { Since = now } : this with { Elapsed = ElapsedAt(now), Since = null };

    public TimerState Add(TimeSpan time) => Length is { } length && length + time <= MaxLength ? this with { Length = length + time } : this;

    public string Serialize() => JsonSerializer.Serialize(this, JsonSerializerOptions.Web);

    /// <returns>Dosya bozuksa <c>null</c>.</returns>
    public static TimerState? Deserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<TimerState>(json, JsonSerializerOptions.Web) is { } state
                && state.Elapsed >= TimeSpan.Zero && (state.Length is not { } length || length > TimeSpan.Zero && length <= MaxLength) ? state : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Elle yazılan süre: <c>20</c> ve <c>20 dk</c> dakika, <c>1:30</c> dakika ve saniye, <c>45 sn</c>, <c>2 sa</c>, <c>1 sa 15 dk</c>.</summary>
    /// <returns>Anlaşılmıyorsa veya bir günden uzunsa <c>null</c>.</returns>
    public static TimeSpan? ParseLength(string text)
    {
        var match = Typed().Match(text.Trim());
        if (!match.Success)
            return null;
        double Read(string group) => match.Groups[group] is { Success: true } g
            && double.TryParse(g.Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value) ? value : 0;
        double seconds = Read("h") * 3600 + (Read("m") + Read("cm")) * 60 + Read("s") + Read("cs");
        return seconds >= 1 && seconds <= MaxLength.TotalSeconds ? TimeSpan.FromSeconds(Math.Round(seconds)) : null;
    }

    [GeneratedRegex(@"^(?:(?<cm>\d{1,4}):(?<cs>[0-5]\d)|(?=\d)(?:(?<h>\d{1,2}(?:[.,]\d+)?)\s*(?:saat|sa|hours?|hrs?|h)\s*)?(?:(?<m>\d{1,4}(?:[.,]\d+)?)\s*(?:dakika|dk|minutes?|mins?|m|$)\s*)?(?:(?<s>\d{1,5})\s*(?:saniye|sn|seconds?|secs?|s))?)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Typed();
}
