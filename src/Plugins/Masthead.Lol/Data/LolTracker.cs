namespace Masthead.Lol;

public enum LolEventKind
{
    Kill, MultiKill, Death, Assist, FirstBlood, Dragon, Baron, Tower, Inhibitor, MatchWon, MatchLost,
}

/// <param name="Count">Seri öldürmede sayı.</param>
/// <param name="Ours">Hedefi alan takım kullanıcınınki mi; bilinmiyorsa <c>null</c>.</param>
public sealed record LolNotice(LolEventKind Kind, int Count = 0, bool? Ours = null);

/// <summary>İki takımın aldığı sayı; kullanıcının takımı önde.</summary>
public readonly record struct LolPair(int Own, int Enemy);

/// <param name="Me">Kullanıcının satırı; izleyiciyken <c>null</c>.</param>
/// <param name="Score">Takımların öldürme toplamı; takım bilinmiyorsa <c>null</c>.</param>
/// <param name="Won">Maç bittiyse sonucu.</param>
public sealed record LolSnapshot(LolData Data, LolPlayer? Me, LolPair? Score, LolPair Dragons, LolPair Barons, LolPair Heralds, LolPair Towers, bool? Won);

/// <summary>Art arda gelen yanıtlardan maçı izler. Aynı olay iki kez, ilk görülmeden önceki olay hiç bildirilmez.</summary>
public sealed class LolTracker(Func<DateTimeOffset> now)
{
    /// <summary>Bu kadar yanıt gelmezse maç adadan kalkar.</summary>
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(8);

    /// <summary>Oyun çöküp yeniden bağlanılabilir; maç ancak bu kadar sessizlikten sonra bitmiş sayılır.</summary>
    private static readonly TimeSpan Gone = TimeSpan.FromMinutes(3);

    /// <summary>Bağlantı koptuğu sırada olanlar sonradan bildirilmez (saniye, maç saati).</summary>
    private const double Stale = 15;

    private readonly HashSet<int> _seen = [];
    private LolData? _last;
    private LolPlayer? _me;
    private string? _champion;
    private TimeSpan _at;
    private bool? _won;
    private bool _recorded;

    /// <param name="Finished">Geçmişe yazılacak maç; her maç için en çok bir kez.</param>
    public sealed record Step(IReadOnlyList<LolNotice> Notices, LolMatch? Finished);

    public Step Next(LolData data, TimeSpan at)
    {
        LolMatch? finished = null;
        var me = Find(data);
        bool other = _last is not null && (at - _at > Gone || data.Time < _last.Time - 5 || data.Mode != _last.Mode);
        if (other)
        {
            finished = Finish();
            Reset();
        }
        bool first = _last is null;
        _last = data;
        _at = at;
        _me = me ?? _me;
        // Viego gibi şampiyonlar maç içinde başkasının adını alabilir; geçmişe seçilen yazılır.
        _champion ??= me?.Champion;

        var notices = new List<LolNotice>();
        foreach (var e in data.Events)
        {
            if (!_seen.Add(e.Id))
                continue;
            if (e.Name == "GameEnd" && _me is not null)
                _won = e.Result switch { "Win" => true, "Lose" => false, _ => _won };
            if (!first && _me is not null && data.Time - e.Time <= Stale)
                Add(notices, data, _me, e);
        }
        // Sonuç belli olunca hemen yazılır: ada maçtan sonra kapatılabilir.
        if (_won is not null)
            finished ??= Finish();
        return new Step(notices, finished);
    }

    /// <summary>Yanıt gelmediğinde çağrılır.</summary>
    /// <param name="closing">Eklenti kapanıyor; susmuş maç beklenmeden yazılır.</param>
    public LolMatch? Lost(TimeSpan at, bool closing = false)
    {
        if (_last is null || at - _at <= (closing ? Silence : Gone))
            return null;
        var finished = Finish();
        Reset();
        return finished;
    }

    /// <returns>Maçta değilse <c>null</c>.</returns>
    public LolSnapshot? Snapshot(TimeSpan at)
    {
        if (_last is not { } data || at - _at > Silence)
            return null;
        var me = Find(data);
        var team = me?.Team;
        LolPair? score = team is null || !HasTeams(data.Mode) ? null : new LolPair(
            data.Players.Where(p => p.Team == team).Sum(p => p.Kills),
            data.Players.Where(p => p.Team is not null && p.Team != team).Sum(p => p.Kills));
        LolPair Count(string name)
        {
            int own = 0, enemy = 0;
            foreach (var e in data.Events.Where(e => e.Name == name).DistinctBy(e => e.Id))
            {
                if (team is null || Taker(data, e) is not { } taker)
                    continue;
                if (taker == team)
                    own++;
                else
                    enemy++;
            }
            return new LolPair(own, enemy);
        }
        return new LolSnapshot(data, me, score, Count("DragonKill"), Count("BaronKill"), Count("HeraldKill"), Count("TurretKilled"), _won);
    }

    /// <summary>Arena, Taktik Savaşları ve Sürü'de iki takımlı skor ve hedef yoktur.</summary>
    public static bool HasTeams(string mode) => mode is not ("CHERRY" or "TFT" or "STRAWBERRY");

    private void Add(List<LolNotice> notices, LolData data, LolPlayer me, LolEvent e)
    {
        bool Mine(string? name) => name is not null && Owner(data, name) is { } p && Same(p, me);
        bool? Ours() => me.Team is { } team && Taker(data, e) is { } taker ? taker == team : null;
        switch (e.Name)
        {
            case "ChampionKill":
                if (Mine(e.Killer))
                    notices.Add(new(LolEventKind.Kill));
                else if (Mine(e.Victim))
                    notices.Add(new(LolEventKind.Death));
                else if (e.Assisters.Any(Mine))
                    notices.Add(new(LolEventKind.Assist));
                break;
            case "Multikill" when e.Streak >= 2 && Mine(e.Killer):
                notices.Add(new(LolEventKind.MultiKill, e.Streak));
                break;
            case "FirstBlood" when Mine(e.Recipient):
                notices.Add(new(LolEventKind.FirstBlood));
                break;
            case "DragonKill" when HasTeams(data.Mode):
                notices.Add(new(LolEventKind.Dragon, Ours: Ours()));
                break;
            case "BaronKill" when HasTeams(data.Mode):
                notices.Add(new(LolEventKind.Baron, Ours: Ours()));
                break;
            case "TurretKilled" when HasTeams(data.Mode):
                notices.Add(new(LolEventKind.Tower, Ours: Ours()));
                break;
            case "InhibKilled" when HasTeams(data.Mode):
                notices.Add(new(LolEventKind.Inhibitor, Ours: Ours()));
                break;
            case "GameEnd" when e.Result is "Win" or "Lose":
                notices.Add(new(e.Result == "Win" ? LolEventKind.MatchWon : LolEventKind.MatchLost));
                break;
        }
    }

    /// <summary>Hedefi alan takım. Kule ve inhibitörde yıkılanın adı kimin kaybettiğini söyler.</summary>
    private static string? Taker(LolData data, LolEvent e)
    {
        if (e.Target is { } target)
        {
            if (target.Contains("_T1_", StringComparison.Ordinal) || target.Contains("_TOrder_", StringComparison.Ordinal))
                return "CHAOS";
            if (target.Contains("_T2_", StringComparison.Ordinal) || target.Contains("_TChaos_", StringComparison.Ordinal))
                return "ORDER";
        }
        return e.Killer is { } killer ? Owner(data, killer)?.Team : null;
    }

    /// <summary>Aynı kısa adı iki oyuncu taşıyorsa kimin olduğu bilinemez.</summary>
    private static LolPlayer? Owner(LolData data, string name)
    {
        var found = data.Players.Where(p => p.Names.Contains(name, StringComparer.OrdinalIgnoreCase)).Take(2).ToArray();
        return found.Length == 1 ? found[0] : null;
    }

    private static bool Same(LolPlayer a, LolPlayer b) => a.RiotId == b.RiotId && a.SummonerName == b.SummonerName && a.Team == b.Team;

    private static LolPlayer? Find(LolData data)
    {
        if (data.Self is not { } self)
            return null;
        return data.Players.FirstOrDefault(p => self.RiotId is not null && string.Equals(p.RiotId, self.RiotId, StringComparison.OrdinalIgnoreCase))
            ?? data.Players.FirstOrDefault(p => self.SummonerName is not null && string.Equals(p.SummonerName, self.SummonerName, StringComparison.OrdinalIgnoreCase));
    }

    private LolMatch? Finish()
    {
        // Alıştırma, eğitim ve Taktik Savaşları'nda KDA ve CS'nin anlamı yoktur.
        if (_recorded || _me is not { } me || _champion is not { } champion || _last is not { } data
            || data.Mode is "TFT" or "PRACTICETOOL" or "TUTORIAL" || data.Mode.StartsWith("TUTORIAL_", StringComparison.Ordinal))
            return null;
        _recorded = true;
        var result = _won switch { true => LolResult.Win, false => LolResult.Loss, _ => LolResult.Unknown };
        return new LolMatch(champion, data.Mode, result, me.Kills, me.Deaths, me.Assists, me.CreepScore ?? 0, (int)data.Time, now());
    }

    private void Reset()
    {
        _seen.Clear();
        (_last, _me, _champion, _won, _recorded) = (null, null, null, null, false);
    }
}
