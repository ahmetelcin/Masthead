using System.Globalization;
using Masthead.Core.Content;

namespace Masthead.Games;

public enum PowerAction { None, Sleep, ShutDown }

/// <summary>
/// "İndirme bitince uyut veya kapat". Yalnızca o anki indirmeler için geçerlidir; önce iptal edilebilen bir geri sayım çıkar.
/// İndirme durur ve bitmezse, oyun açıksa veya yeni indirme başlarsa bilgisayara dokunulmaz.
/// </summary>
public sealed class AfterDownload
{
    public const string ContentId = "power", CycleAction = "after", CancelAction = "after-cancel";
    private const int Seconds = 60;
    private static readonly TimeSpan GiveUp = TimeSpan.FromMinutes(2), LongestStep = TimeSpan.FromSeconds(30);

    private readonly object _gate = new();
    private DateTime? _idleSince, _countSince;
    private DateTime _last;
    private bool _finished;

    public PowerAction Chosen { get; private set; }

    public IslandAction Button => new(CycleAction, Chosen switch
    {
        PowerAction.Sleep => Texts.Get("after.sleep"),
        PowerAction.ShutDown => Texts.Get("after.shutDown"),
        _ => Texts.Get("after.none"),
    }, new IslandIcon("\uE708"), Selected: Chosen != PowerAction.None);

    /// <summary>Hiçbir şey → uyut → kapat → hiçbir şey.</summary>
    public void Cycle()
    {
        lock (_gate)
        {
            Chosen = Chosen switch { PowerAction.None => PowerAction.Sleep, PowerAction.Sleep => PowerAction.ShutDown, _ => PowerAction.None };
            (_idleSince, _countSince, _finished) = (null, null, false);
        }
    }

    public void Cancel()
    {
        lock (_gate)
            (Chosen, _idleSince, _countSince, _finished) = (PowerAction.None, null, null, false);
    }

    /// <param name="active">Şu an inen var.</param>
    /// <param name="finished">Bu turda bir indirme bitti.</param>
    /// <returns>Geri sayım içeriği, bir defalık bildirim ve şimdi yapılacak iş.</returns>
    public (IslandContent? Countdown, IslandContent? Notice, PowerAction Run) Update(bool active, bool finished, bool playing, DateTime now)
    {
        lock (_gate)
            return Next(active, finished, playing, now);
    }

    private (IslandContent? Countdown, IslandContent? Notice, PowerAction Run) Next(bool active, bool finished, bool playing, DateTime now)
    {
        var step = now - _last;
        _last = now;
        if (Chosen == PowerAction.None)
            return default;
        _finished |= finished;
        // Bilgisayar arada uyuduysa eski geri sayım sürmez.
        if (active || step > LongestStep || step < TimeSpan.Zero)
            (_idleSince, _countSince) = (null, null);
        if (active)
            return default;
        _idleSince ??= now;
        if (!_finished)
        {
            if (now - _idleSince < GiveUp)
                return default;
            Cancel();
            return (null, Note(Texts.Get("after.notFinished")), PowerAction.None);
        }
        if (playing)
        {
            Cancel();
            return (null, Note(Texts.Get("after.playing")), PowerAction.None);
        }
        _countSince ??= now;
        double left = Seconds - (now - _countSince.Value).TotalSeconds;
        if (left <= 0)
        {
            var run = Chosen;
            Cancel();
            return (null, null, run);
        }
        string seconds = ((int)Math.Ceiling(left)).ToString(CultureInfo.InvariantCulture);
        return (new IslandContent(ContentId, Chosen == PowerAction.Sleep ? Texts.Get("after.sleeping") : Texts.Get("after.shuttingDown"),
            Texts.Format("after.seconds", ("seconds", seconds)), new IslandIcon("\uE7E8"), Math.Round(left / Seconds, 2),
            [new(CancelAction, Texts.Get("after.cancel"))]), null, PowerAction.None);
    }

    private static IslandContent Note(string text) => new(ContentId, Texts.Get("after.canceled"), text, new IslandIcon("\uE7E8"));
}
