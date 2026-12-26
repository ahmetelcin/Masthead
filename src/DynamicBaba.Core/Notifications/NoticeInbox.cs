namespace DynamicBaba.Core.Notifications;

/// <summary>Peş peşe gelen ve tek hapta gösterilen bildirimler, en yenisi başta.</summary>
/// <param name="ContentId">Topluluk büyürken değişmez; yenisi hapta eskisinin yerine geçer.</param>
public sealed record NoticeBurst(string ContentId, IReadOnlyList<AppNotice> Notices)
{
    public AppNotice Latest => Notices[0];
}

/// <summary>Windows'taki listeyi izler: hangileri yeni, hangileri birleşecek, hangileri susturulmuş.</summary>
public sealed class NoticeInbox
{
    /// <summary>Aynı uygulamadan bu süre içinde gelen yenisi öncekiyle birleşir.</summary>
    public static readonly TimeSpan BurstGap = TimeSpan.FromSeconds(8);
    public static readonly TimeSpan MuteTime = TimeSpan.FromHours(1);

    private readonly Dictionary<string, (NoticeBurst Burst, DateTimeOffset At)> _bursts = [];
    private readonly Dictionary<string, DateTimeOffset> _muted = [];
    private HashSet<uint>? _known;

    /// <summary>Windows'taki bütün bildirimler, en yenisi başta.</summary>
    public IReadOnlyList<AppNotice> All { get; private set; } = [];

    /// <returns>Hapta gösterilecekler. İlk okumadakiler eskidir, hiçbiri gösterilmez.</returns>
    public IReadOnlyList<NoticeBurst> Update(IEnumerable<AppNotice> notices, NoticeSettings settings, DateTimeOffset now)
    {
        All = [.. notices.OrderByDescending(n => n.At).ThenByDescending(n => n.Id)];
        var known = _known;
        _known = [.. All.Select(n => n.Id)];
        if (known is null)
            return [];

        var fresh = All.Where(n => !known.Contains(n.Id) && settings.Shows(n.App.Id) && !IsMuted(n.App.Id, now));
        var result = new List<NoticeBurst>();
        foreach (var group in fresh.GroupBy(n => n.App.Id))
        {
            IReadOnlyList<AppNotice> earlier = [];
            string id = $"n{group.Last().Id}";
            if (_bursts.TryGetValue(group.Key, out var last) && now - last.At < BurstGap)
            {
                // Bu arada okunup Windows'tan kalkanlar sayılmaz.
                earlier = [.. last.Burst.Notices.Where(n => _known.Contains(n.Id))];
                id = last.Burst.ContentId;
            }
            var burst = new NoticeBurst(id, [.. group, .. earlier]);
            _bursts[group.Key] = (burst, now);
            result.Add(burst);
        }
        return result;
    }

    public IReadOnlyList<AppNotice> Visible(NoticeSettings settings) => [.. All.Where(n => settings.Shows(n.App.Id))];

    public NoticeBurst? Burst(string contentId) => _bursts.Values.FirstOrDefault(b => b.Burst.ContentId == contentId).Burst;

    /// <summary>Hapta gösterilip de Windows'tan kalkmış olanlar; başka yerde okunmuştur. Bir kez döner.</summary>
    public IReadOnlyList<string> TakeGone()
    {
        var gone = _bursts.Where(b => !b.Value.Burst.Notices.Any(n => _known?.Contains(n.Id) == true)).ToArray();
        foreach (var (app, _) in gone)
            _bursts.Remove(app);
        return [.. gone.Select(b => b.Value.Burst.ContentId)];
    }

    public bool IsMuted(string appId, DateTimeOffset now) => _muted.TryGetValue(appId, out var until) && now < until;

    /// <summary>Uygulamayı bir saat susturur; susturulmuşsa sesini açar.</summary>
    public void ToggleMute(string appId, DateTimeOffset now)
    {
        if (IsMuted(appId, now))
            _muted.Remove(appId);
        else
            _muted[appId] = now + MuteTime;
    }
}
