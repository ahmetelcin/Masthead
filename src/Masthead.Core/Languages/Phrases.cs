namespace Masthead.Core.Languages;

/// <summary>Birçok sayfada geçen kısa yazılar: yüzde ve süre.</summary>
public static class Phrases
{
    /// <summary>Türkçede işaret başta, İngilizcede sondadır.</summary>
    public static string Percent(int value) => Texts.Format("percent", ("value", value));

    public static string Minutes(int count) => Texts.Count("time.minutes", count);

    /// <summary>Saat ve dakika; sıfır olan yazılmaz.</summary>
    public static string HoursAndMinutes(int minutes) => minutes < 60 ? Minutes(minutes)
        : minutes % 60 == 0 ? Texts.Count("time.hours", minutes / 60) : $"{Texts.Count("time.hours", minutes / 60)} {Minutes(minutes % 60)}";

    /// <summary>Ne kadar önce olduğu, tek birimle.</summary>
    public static string Ago(TimeSpan age) => age.TotalMinutes < 1 ? Texts.Get("time.now")
        : age.TotalHours < 1 ? Minutes((int)age.TotalMinutes)
        : age.TotalDays < 1 ? Texts.Count("time.hours", (int)age.TotalHours) : Texts.Count("time.days", (int)age.TotalDays);
}
