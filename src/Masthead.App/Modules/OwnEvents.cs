using System.Text.Json;
using Masthead.App.Platform;
using Masthead.Core.Calendar;

namespace Masthead.App.Modules;

/// <summary>Adadan eklenen etkinlikler. Kişisel oldukları için takvim bağlantısı gibi şifreli saklanır.</summary>
internal sealed class OwnEvents
{
    private const int MaxEvents = 2000;

    private readonly SecretFile _file;
    private List<CalendarEvent> _events;

    public OwnEvents(string? path)
    {
        _file = new SecretFile(path);
        try
        {
            _events = _file.Read() is { } json ? JsonSerializer.Deserialize<List<CalendarEvent>>(json) ?? [] : [];
        }
        catch (JsonException)
        {
            _events = [];
        }
    }

    public IReadOnlyList<CalendarEvent> All => _events;

    /// <returns>Saklanamadıysa <c>false</c>; liste değişmez.</returns>
    public bool Add(CalendarEvent e) => _events.Count < MaxEvents && Save([.. _events, e]);

    public bool Remove(string id) => Save([.. _events.Where(e => e.Id != id)]);

    private bool Save(List<CalendarEvent> events)
    {
        if (!_file.Write(JsonSerializer.Serialize(events)))
            return false;
        _events = events;
        return true;
    }
}
