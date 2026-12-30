using Masthead.Core.Content;

namespace Masthead.Cs2;

/// <summary>Maç geçmişinin tamamı: izleme, dosya, seçili satır ve silme onayı. Aynı anda tek iş parçacığından çağrılır.</summary>
public sealed class Cs2History(string folder, TimeProvider time, Action<string>? log = null)
{
    public static readonly TimeSpan ConfirmTime = TimeSpan.FromSeconds(5);

    private readonly MatchRecorder _recorder = new();
    private readonly MatchStore _store = new(folder);
    private DateTimeOffset? _asked;
    private string? _selected;

    public IReadOnlyList<MatchEntry> Matches => _store.Matches;

    /// <summary>Silme düğmesi ikinci basışı bekliyor.</summary>
    public bool Confirming => _asked is { } asked && time.GetUtcNow() - asked < ConfirmTime;

    /// <returns>Geçmiş açıksa ve biten bir maçla seri uzadıysa bildirimi.</returns>
    public IslandContent? Next(GsiState state, Func<string, bool> isOn)
    {
        if (!isOn("history"))
        {
            _recorder.Forget();
            return null;
        }
        bool added = false, finished = false;
        foreach (var entry in _recorder.Next(state, time.GetUtcNow()))
        {
            if (!_store.Add(entry))
                continue;
            added = true;
            finished |= entry.Result != MatchResult.Left;
            _selected = null;
        }
        if (added)
            Save();
        return finished && isOn("history-notice") ? HistoryView.Notice(Matches) : null;
    }

    public void Action(string action)
    {
        if (action != HistoryView.ClearAction)
        {
            if (Matches.Any(m => HistoryView.RowId(m) == action))
                _selected = action;
            return;
        }
        if (!Confirming)
        {
            _asked = time.GetUtcNow();
            return;
        }
        _asked = null;
        _store.Clear();
        Save();
    }

    /// <returns>Kapalıysa veya maç yoksa ikisi de <c>null</c>.</returns>
    public (IslandContent? Page, IslandContent? Detail) View(Func<string, bool> isOn)
    {
        if (!isOn("history") || Matches.Count == 0)
            return (null, null);
        bool streak = isOn("history-streak");
        var now = time.GetUtcNow();
        var selected = Matches.FirstOrDefault(m => HistoryView.RowId(m) == _selected) ?? Matches[0];
        return (HistoryView.Page(Matches, now, streak, Confirming), HistoryView.Detail(Matches, selected, now, streak));
    }

    private void Save()
    {
        try
        {
            _store.Save();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"The CS2 match history couldn't be saved: {e.GetType().Name}");
        }
    }
}
