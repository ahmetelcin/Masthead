namespace Masthead.Taskbar;

/// <param name="Progress">0 ile 1 arası; şu an belli değilse <c>null</c>.</param>
/// <param name="Elapsed">İlk görüldüğünden beri.</param>
/// <param name="Remaining">Gözlenen hızdan tahmin; güvenilmiyorsa <c>null</c>.</param>
public sealed record Job(string Key, double? Progress, BarState State, string? StateName, TimeSpan Elapsed, TimeSpan? Remaining);

public enum JobEventKind
{
    Done,
    Failed,
    Paused,
}

public sealed record JobEvent(JobEventKind Kind, Job Job);

public sealed record TrackResult(IReadOnlyList<Job> Visible, IReadOnlyList<JobEvent> Events);

/// <summary>Okumalardan işleri izler: bitiş, hata, kalan süre ve takılıp kalan çubuklar.</summary>
public sealed class JobTracker
{
    /// <summary>Bu kadar dolmuşken kaybolan çubuğun işi bitmiş sayılır.</summary>
    private const double NearEnd = 0.9;
    /// <summary>Çubuk aşamalar arasında bir an kalkabilir.</summary>
    private static readonly TimeSpan Gone = TimeSpan.FromSeconds(2);
    /// <summary>Bazı programlar bitince çubuğunu kaldırmaz.</summary>
    private static readonly TimeSpan Stuck = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(60), Enough = TimeSpan.FromSeconds(10), Longest = TimeSpan.FromHours(24);
    private const double EnoughProgress = 0.02;

    private sealed class Tracked
    {
        public required TimeSpan Since;
        public TimeSpan Seen, Changed;
        public TimeSpan? Missing;
        public double? Current;
        /// <summary>Son bilinen yüzde; çubuk belirsize dönse de kalır.</summary>
        public double? Last;
        public BarState State;
        public string? StateName;
        public bool Full;
        public readonly List<(TimeSpan At, double Value)> Samples = [];
    }

    private readonly Dictionary<string, Tracked> _jobs = [];
    private bool _started;

    /// <summary>Kaybolan bir çubuğun bitip bitmediği belli olacak; yakında yeniden okunmalı.</summary>
    public bool Pending => _jobs.Values.Any(j => j.Missing is not null);

    /// <summary>Görev çubuğu okunamadı; kaybolan çubuklar bitmiş sayılmasın.</summary>
    public void Clear()
    {
        _jobs.Clear();
        _started = false;
    }

    /// <param name="now">Geri gitmeyen bir saat.</param>
    /// <param name="indeterminate">Hiç yüzde göstermemiş işler de listelensin.</param>
    public TrackResult Update(IReadOnlyList<BarReading> bars, TimeSpan now, bool indeterminate, bool hideStuck)
    {
        var visible = new List<Job>();
        var events = new List<JobEvent>();
        var active = new HashSet<string>();
        foreach (var bar in bars)
        {
            if (bar.Value is >= 1 && bar.State == BarState.Normal)
            {
                // Duraklatılıp sürdürülen iş iki okuma arasında bitmiş olabilir.
                if (_jobs.TryGetValue(bar.Key, out var filled))
                    (filled.Full, filled.State) = (true, BarState.Normal);
                continue;
            }
            if (!active.Add(bar.Key))
                continue;
            bool fresh = !_jobs.TryGetValue(bar.Key, out var job);
            if (fresh)
                _jobs[bar.Key] = job = new Tracked { Since = now, Changed = now };
            var before = job!.State;
            Take(job, bar, now);
            var view = View(bar.Key, job, now);
            // Açılışta zaten duran iş haber verilmez.
            if (bar.State != before && (!fresh || _started))
            {
                if (bar.State == BarState.Error)
                    events.Add(new(JobEventKind.Failed, view));
                else if (bar.State == BarState.Paused)
                    events.Add(new(JobEventKind.Paused, view));
            }
            bool stuck = hideStuck && bar.State == BarState.Normal && now - job.Changed >= Stuck;
            if (!stuck && (indeterminate || job.Last is not null))
                visible.Add(view);
        }
        foreach (var (key, job) in _jobs.Where(j => !active.Contains(j.Key)).ToArray())
        {
            job.Missing ??= now;
            if (now - job.Missing < Gone)
                continue;
            _jobs.Remove(key);
            if (job.State == BarState.Normal && (job.Full || job.Last >= NearEnd))
                events.Add(new(JobEventKind.Done, new(key, job.Full ? 1 : job.Last, job.State, null, job.Seen - job.Since, null)));
        }
        _started = true;
        return new(visible, events);
    }

    private static void Take(Tracked job, BarReading bar, TimeSpan now)
    {
        // Dolup yeniden başlayan veya geri giden çubuk yeni bir aşamadır.
        bool restarted = job.Full || bar.Value < job.Last;
        if (restarted || bar.State != BarState.Normal)
            job.Samples.Clear();
        if (bar.Value != job.Current || bar.State != job.State)
            job.Changed = now;
        if (bar.Value is { } value && bar.State == BarState.Normal && (job.Samples.Count == 0 || job.Samples[^1].Value != value))
            job.Samples.Add((now, value));
        while (job.Samples.Count > 2 && now - job.Samples[1].At >= Window)
            job.Samples.RemoveAt(0);
        (job.Current, job.State, job.StateName, job.Seen, job.Missing, job.Full) = (bar.Value, bar.State, bar.StateName, now, null, false);
        if (bar.Value is not null)
            job.Last = bar.Value;
    }

    private static Job View(string key, Tracked job, TimeSpan now) =>
        new(key, job.Current, job.State, job.StateName, now - job.Since, Remaining(job, now));

    private static TimeSpan? Remaining(Tracked job, TimeSpan now)
    {
        if (job.Current is not { } value || job.State != BarState.Normal || job.Samples.Count < 2 || now - job.Samples[^1].At > Window)
            return null;
        var (at, first) = job.Samples[0];
        if (now - at < Enough || value - first < EnoughProgress)
            return null;
        var left = (now - at) * ((1 - value) / (value - first));
        return left <= Longest ? left : null;
    }
}
