namespace Masthead.Cs2;

public enum Cs2EventKind
{
    Kill, MultiKill, Assist, Death, Mvp, LowHealth, BombPlanted, BombDefused, BombExploded,
    RoundWon, RoundLost, MatchWon, MatchLost, MatchDraw, Halftime,
}

/// <param name="Count">Seri öldürmede sayı, az canda kalan can.</param>
public sealed record Cs2Event(Cs2EventKind Kind, int Count = 0, bool Headshot = false);

/// <param name="State">Son ileti.</param>
/// <param name="Own">Kullanıcıya ait son oyuncu bloğu; izleyiciyken boş.</param>
/// <param name="Team">Kullanıcının takımı.</param>
/// <param name="BombLeft">Yaklaşık kalan süre; oyun göndermez, kurulduğu haberinden sayılır.</param>
public sealed record Cs2Snapshot(GsiState State, GsiState? Own, bool Dead, string? Team, TimeSpan? BombLeft);

/// <summary>Art arda gelen iletilerden olayları çıkarır. Başkasının oyuncu bloğu kullanıcınınki sayılmaz.</summary>
public sealed class Cs2Tracker
{
    /// <summary>Yarışma kipindeki C4 süresi; oyun oyuncuya kalan süreyi göndermez.</summary>
    public static readonly TimeSpan BombTime = TimeSpan.FromSeconds(40);

    /// <summary>Oyun bir şey değişmese de 10 saniyede bir yazar; bundan uzun sessizlik kapandığını gösterir.</summary>
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(25);

    private const int LowHealth = 25, MultiKill = 3;

    private GsiState? _last, _own;
    private string? _team;
    private bool _alive;
    private TimeSpan _at;
    private TimeSpan? _planted;

    public IReadOnlyList<Cs2Event> Next(GsiState state, TimeSpan now)
    {
        if (now - _at > Silence)
            Reset();
        _at = now;
        var last = _last;
        _last = state;
        // Menüde harita yoktur.
        if (state.Map is null)
        {
            Reset();
            return [];
        }
        bool sameMap = last?.Map == state.Map;
        if (!sameMap)
            (_own, _team, _alive, _planted) = (null, null, false, null);

        var before = _own;
        bool wasAlive = _alive;
        if (state.Own)
        {
            _own = state;
            if (state.Team is "CT" or "T")
                _team = state.Team;
        }
        _alive = state.Own && state.Health > 0;

        if (!sameMap || state.MapPhase == "warmup" || last!.MapPhase == "warmup")
        {
            _planted = null;
            return [];
        }

        var events = new List<Cs2Event>();
        if (state.Bomb != last.Bomb)
        {
            if (state.Bomb == "planted")
            {
                _planted = now;
                events.Add(new(Cs2EventKind.BombPlanted));
            }
            else if (state.Bomb == "defused")
                events.Add(new(Cs2EventKind.BombDefused));
            else if (state.Bomb == "exploded")
                events.Add(new(Cs2EventKind.BombExploded));
        }
        if (state.Bomb != "planted" || state.RoundPhase is "over" or "freezetime")
            _planted = null;

        if (state.Own && before is not null)
        {
            if (state.Kills > before.Kills)
            {
                events.Add(new(Cs2EventKind.Kill, Headshot: state.RoundHeadshots > (before.RoundHeadshots ?? 0)));
                if (state.RoundKills >= MultiKill && state.RoundKills > (before.RoundKills ?? 0))
                    events.Add(new(Cs2EventKind.MultiKill, state.RoundKills.Value));
            }
            if (state.Assists > before.Assists)
                events.Add(new(Cs2EventKind.Assist));
            if (state.Mvps > before.Mvps)
                events.Add(new(Cs2EventKind.Mvp));
            if (state.Health is > 0 and <= LowHealth && before.Health > LowHealth)
                events.Add(new(Cs2EventKind.LowHealth, state.Health.Value));
        }
        // Ölünce oyuncu bloğu ya sıfır canla gelir ya da izlenen takım arkadaşına geçer.
        if (wasAlive && state.RoundPhase != "freezetime" && (state.Spectating || state.Own && state.Health == 0))
            events.Add(new(Cs2EventKind.Death));

        if (state.RoundPhase == "over" && last.RoundPhase != "over" && state.WinTeam is { } winner && _team is not null)
            events.Add(new(winner == _team ? Cs2EventKind.RoundWon : Cs2EventKind.RoundLost));
        if (state.MapPhase == "intermission" && last.MapPhase != "intermission")
            events.Add(new(Cs2EventKind.Halftime));
        if (state.MapPhase == "gameover" && last.MapPhase != "gameover" && _team is not null && state.ScoreCT is { } ct && state.ScoreT is { } t)
            events.Add(new(ct == t ? Cs2EventKind.MatchDraw : ct > t == (_team == "CT") ? Cs2EventKind.MatchWon : Cs2EventKind.MatchLost));
        return events;
    }

    /// <returns>Maçta değilse veya oyun sustuysa <c>null</c>.</returns>
    public Cs2Snapshot? Snapshot(TimeSpan now)
    {
        if (_last is not { Map: not null } state || now - _at > Silence)
            return null;
        TimeSpan? left = _planted is { } planted && BombTime - (now - planted) is var rest && rest > TimeSpan.Zero ? rest : null;
        bool dead = _own is not null && (state.Spectating || state.Own && state.Health == 0);
        return new Cs2Snapshot(state, _own, dead, _team, left);
    }

    private void Reset() => (_last, _own, _team, _alive, _planted) = (null, null, null, false, null);
}
