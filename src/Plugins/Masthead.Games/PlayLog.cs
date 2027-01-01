using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Games;

/// <summary>Ada açıkken görülen oynama süreleri ve haftalık özet. Hafta pazartesi başlar.</summary>
public sealed class PlayLog(GameStore store, GameState state)
{
    public const string WeekId = "week";
    private const int KeptDays = 28, Named = 3;
    private const int SummaryHour = 20;
    private static readonly TimeSpan LongestStep = TimeSpan.FromMinutes(2), SaveEvery = TimeSpan.FromMinutes(5);
    private static readonly IslandIcon Glyph = new("\uE787");

    private string? _game;
    private DateTime _last, _saved;

    /// <summary>Her turda çağrılır.</summary>
    /// <param name="game">Açık oyun; yoksa <c>null</c>.</param>
    public void Update(string? game, DateTime now)
    {
        lock (state)
            Add(game, now);
    }

    /// <summary>Ada kapanırken son kayıttan beri geçen süre de yazılır.</summary>
    public void Close(DateTime now) => Update(null, now);

    private void Add(string? game, DateTime now)
    {
        // Uyku ve saat değişikliği süre sayılmaz.
        if (_game is { } played && now > _last && now - _last <= LongestStep)
        {
            var day = DateOnly.FromDateTime(now);
            if (!state.Played.TryGetValue(day, out var games))
            {
                state.Played[day] = games = [];
                foreach (var old in state.Played.Keys.Where(d => d < day.AddDays(-KeptDays)).ToArray())
                    state.Played.Remove(old);
            }
            games[played] = games.GetValueOrDefault(played) + (now - _last).TotalMinutes;
        }
        if (_game is not null && (game != _game || now - _saved >= SaveEvery || now < _saved))
        {
            store.Write(state);
            _saved = now;
        }
        (_game, _last) = (game, now);
    }

    /// <summary>O haftanın oyunları, en çok oynanandan başlayarak.</summary>
    public IReadOnlyList<(string Game, TimeSpan Time)> Week(DateOnly day)
    {
        var monday = Monday(day);
        lock (state)
            return [.. state.Played.Where(d => d.Key >= monday && d.Key < monday.AddDays(7)).SelectMany(d => d.Value)
            .GroupBy(g => g.Key, g => g.Value, StringComparer.Ordinal).Select(g => (g.Key, TimeSpan.FromMinutes(g.Sum())))
            .Where(g => g.Item2.TotalMinutes >= 1).OrderByDescending(g => g.Item2)];
    }

    /// <summary>Pazar akşamı o haftanın, kaçırıldıysa sonraki hafta içinde geçen haftanın özeti; haftada bir kez.</summary>
    public IslandContent? Summary(DateTime now, Func<string, string> name)
    {
        var today = DateOnly.FromDateTime(now);
        var week = Monday(today);
        bool over = today.DayOfWeek == DayOfWeek.Sunday && now.Hour >= SummaryHour;
        if (!over)
            week = week.AddDays(-7);
        IReadOnlyList<(string Game, TimeSpan Time)> games;
        lock (state)
        {
            if (state.Announced >= week)
                return null;
            games = Week(week);
            // Pazar akşamı ilk kez oynanacak olabilir; hafta bitene kadar beklenir.
            if (over && games.Count == 0)
                return null;
            state.Announced = week;
            store.Write(state);
        }
        if (games.Count == 0)
            return null;
        string total = Length(TimeSpan.FromTicks(games.Sum(g => g.Time.Ticks)));
        string text = string.Join(" · ", games.Take(Named).Select(g => $"{name(g.Game)} {Length(g.Time)}"));
        return new IslandContent(WeekId, over ? Texts.Format("week.this", ("time", total)) : Texts.Format("week.last", ("time", total)),
            games.Count > Named ? $"{text} · +{games.Count - Named}" : text, Glyph);
    }

    public static string Length(TimeSpan time) => Phrases.HoursAndMinutes((int)time.TotalMinutes);

    private static DateOnly Monday(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
}
