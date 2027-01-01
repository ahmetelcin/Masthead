namespace Masthead.Cs2;

public enum MatchResult { Win, Loss, Draw, Left }

/// <summary>Geçmişteki bir maç. Yalnızca kullanıcının kendi sayıları; başka oyuncu veya kimlik tutulmaz.</summary>
/// <param name="Score">Oyunun verdiği oyuncu puanı.</param>
/// <param name="Seconds">Başı görülmediyse boş.</param>
public sealed record MatchEntry(string Map, string? Mode, int Own, int Enemy, MatchResult Result, int Kills, int Deaths, int Assists,
    int Mvps, int? Score, DateTimeOffset At, int? Seconds);

/// <summary>Art arda gelen iletilerden biten veya yarıda bırakılan maçları çıkarır.</summary>
public sealed class MatchRecorder
{
    /// <summary>Yarıda bırakılan maç bundan az raunt oynandıysa yazılmaz.</summary>
    public const int MinLeftRounds = 5;

    private sealed class Match
    {
        public required string Map { get; init; }
        public string? Mode { get; init; }
        public required string Team { get; set; }
        public DateTimeOffset? Start { get; init; }
        public int CT { get; set; }
        public int T { get; set; }
        public int Kills { get; set; }
        public int Deaths { get; set; }
        public int Assists { get; set; }
        public int Mvps { get; set; }
        public int? Score { get; set; }
    }

    private Match? _match;
    /// <summary>Oyun bitiş iletisini defalarca gönderir.</summary>
    private bool _ended;

    public void Forget() => (_match, _ended) = (null, false);

    /// <returns>Bu iletiyle kapanan maçlar.</returns>
    public IReadOnlyList<MatchEntry> Next(GsiState state, DateTimeOffset now)
    {
        var done = new List<MatchEntry>();
        if (state.Map is not { } full)
        {
            Leave(now, done);
            _ended = false;
            return done;
        }
        // Atölye haritalarında yol atılır.
        string map = full[(full.LastIndexOf('/') + 1)..];
        int? rounds = state is { ScoreCT: { } a, ScoreT: { } b } ? a + b : null;
        // Aynı haritada raunt sayısı geri gittiyse yeni maç başlamıştır.
        if (_match is { } old && (old.Map != map || old.Mode != state.Mode || state.MapPhase == "warmup" || rounds < old.CT + old.T))
            Leave(now, done);
        if (state.MapPhase != "gameover")
            _ended = false;
        // Bu kiplerde takım skoru yoktur; galibiyet sayılacak bir şey çıkmaz.
        if (_ended || state.MapPhase is not ("live" or "intermission" or "gameover") || state.Mode is "deathmatch" or "gungameprogressive" or "training")
            return done;

        // Başkasının oyuncu bloğundan hiçbir şey alınmaz.
        bool own = state.Own && state.Team is "CT" or "T" && state is { Kills: not null, Deaths: not null, Assists: not null };
        if (_match is null)
        {
            if (!own)
                return done;
            _match = new Match { Map = map, Mode = state.Mode, Team = state.Team!, Start = state.MapPhase == "live" && rounds == 0 ? now : null };
        }
        var match = _match;
        if (state is { ScoreCT: { } ct, ScoreT: { } t })
        {
            // İzlerken devre arası gelirse skorların yer değiştirmesinden anlaşılır.
            if (!own && ct != t && ct == match.T && t == match.CT)
                match.Team = match.Team == "CT" ? "T" : "CT";
            (match.CT, match.T) = (ct, t);
        }
        if (own)
        {
            match.Team = state.Team!;
            (match.Kills, match.Deaths, match.Assists) = (state.Kills!.Value, state.Deaths!.Value, state.Assists!.Value);
            match.Mvps = state.Mvps ?? match.Mvps;
            match.Score = state.Score ?? match.Score;
        }
        if (state.MapPhase == "gameover")
        {
            done.Add(Entry(match, now, left: false));
            (_match, _ended) = (null, true);
        }
        return done;
    }

    private void Leave(DateTimeOffset now, List<MatchEntry> done)
    {
        if (_match is { } match && match.CT + match.T >= MinLeftRounds)
            done.Add(Entry(match, now.AddMilliseconds(-1), left: true)); // Aynı iletide biten maçla karışmasın; satırın kimliği zamanıdır.
        _match = null;
    }

    private static MatchEntry Entry(Match m, DateTimeOffset now, bool left)
    {
        var (own, enemy) = m.Team == "CT" ? (m.CT, m.T) : (m.T, m.CT);
        var result = left ? MatchResult.Left : own > enemy ? MatchResult.Win : own < enemy ? MatchResult.Loss : MatchResult.Draw;
        // Yarıda bırakılanın ne zaman bittiği bilinmez.
        int? seconds = !left && m.Start is { } start && now > start ? (int)(now - start).TotalSeconds : null;
        return new MatchEntry(m.Map, m.Mode, own, enemy, result, m.Kills, m.Deaths, m.Assists, m.Mvps, m.Score, now, seconds);
    }
}
