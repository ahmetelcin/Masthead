using System.Globalization;
using System.Text.Json;
using Masthead.Core.Languages;

namespace Masthead.Core.Calendar;

/// <param name="Ours">Masthead'in eklediği; yalnızca bunlar adadan silinebilir.</param>
public sealed record GoogleEvent(CalendarEvent Event, bool Ours);

/// <summary>Google'a giden ve gelen metinler. Bağlantıyı kurmaz.</summary>
public static class GoogleCalendar
{
    /// <summary>Yalnızca kullanıcının sahibi olduğu takvimler; başkalarının paylaştıkları dışarıda kalır.</summary>
    public const string Scope = "https://www.googleapis.com/auth/calendar.events.owned";
    private const string IdPrefix = "google:", Mark = "masthead";
    private const string DayFormat = "yyyy-MM-dd";

    /// <param name="challenge">PKCE: yanıtı yakalayan başka bir program, kodu anahtara çeviremez.</param>
    public static string SignInQuery(string clientId, string redirect, string state, string challenge) =>
        $"?response_type=code&client_id={Uri.EscapeDataString(clientId)}&redirect_uri={Uri.EscapeDataString(redirect)}&scope={Uri.EscapeDataString(Scope)}"
        + $"&state={state}&code_challenge={challenge}&code_challenge_method=S256&access_type=offline&prompt=consent";

    /// <summary>Tekrarlayan etkinlikler Google'da günlerine açılır.</summary>
    public static string ListQuery(DateTimeOffset from, DateTimeOffset to, string? page) =>
        $"?singleEvents=true&maxResults=2500&timeMin={Stamp(from)}&timeMax={Stamp(to)}"
        + "&fields=nextPageToken,items(id,status,summary,location,start,end,eventType,extendedProperties/private)"
        + (page is null ? "" : $"&pageToken={Uri.EscapeDataString(page)}");

    /// <exception cref="JsonException">Yanıt JSON değil.</exception>
    public static (GoogleEvent[] Events, string? NextPage) Read(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var events = Child(doc.RootElement, "items") is { ValueKind: JsonValueKind.Array } items ? items.EnumerateArray().Select(ReadEvent).OfType<GoogleEvent>() : [];
        return ([.. events], Text(doc.RootElement, "nextPageToken"));
    }

    private static GoogleEvent? ReadEvent(JsonElement item)
    {
        // Çalışma yeri bir etkinlik değildir.
        if (Text(item, "id") is not { } id || Text(item, "status") == "cancelled" || Text(item, "eventType") == "workingLocation"
            || At(Child(item, "start")) is not { } start || At(Child(item, "end")) is not { } end)
            return null;
        bool ours = Child(item, "extendedProperties") is { } extended && Child(extended, "private") is { } own && Text(own, Mark) is not null;
        return new(new CalendarEvent(IdPrefix + id, Text(item, "summary") is { Length: > 0 } title ? title : Texts.Get("calendar.untitled"), start.At, end.At, start.AllDay,
            Text(item, "location") is { Length: > 0 } place ? place : null), ours);
    }

    /// <param name="googleId">Onaltılık bir GUID, Google'ın kimlik kuralına uyar. Yanıtı kaybolan istek yinelenince ikinci etkinlik oluşmaz.</param>
    public static string AddBody(CalendarEvent e, string googleId) => JsonSerializer.Serialize(new
    {
        id = googleId,
        summary = e.Title,
        location = e.Place,
        start = Time(e.Start, e.AllDay),
        end = Time(e.End, e.AllDay),
        extendedProperties = new { @private = new Dictionary<string, string> { [Mark] = "1" } },
    });

    public static CalendarEvent Added(CalendarEvent e, string googleId) => e with { Id = IdPrefix + googleId };

    /// <returns>Google'daki kimlik; etkinlik oradan gelmediyse <c>null</c>.</returns>
    public static string? GoogleId(string id) => id.StartsWith(IdPrefix, StringComparison.Ordinal) ? id[IdPrefix.Length..] : null;

    private static Dictionary<string, string> Time(DateTimeOffset at, bool allDay) => allDay
        ? new() { ["date"] = at.LocalDateTime.ToString(DayFormat, CultureInfo.InvariantCulture) }
        : new() { ["dateTime"] = at.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture) };

    private static (DateTimeOffset At, bool AllDay)? At(JsonElement? time)
    {
        if (time is not { } value)
            return null;
        if (Text(value, "date") is { } day)
            return DateOnly.TryParseExact(day, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? (new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local)), true) : null;
        return DateTimeOffset.TryParse(Text(value, "dateTime"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? (at, false) : null;
    }

    private static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static JsonElement? Child(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var value) ? value : null;

    private static string? Text(JsonElement e, string name) => Child(e, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
}
