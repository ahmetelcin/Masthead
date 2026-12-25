namespace DynamicBaba.Core.Modules;

/// <summary>
/// İşleri tek tek, sırayla çalıştırır. Aynı anahtarla bekleyen iş varsa yerine yenisi geçer:
/// yavaş modülde ara değerler atlanır ama sonuncusu her zaman gider.
/// </summary>
internal sealed class LatestWorkQueue
{
    private readonly Lock _gate = new();
    private readonly List<(object Key, Func<Task> Work)> _pending = [];
    private bool _running;

    /// <param name="work">Hata fırlatmamalı.</param>
    public void Post(object key, Func<Task> work)
    {
        lock (_gate)
        {
            int at = _pending.FindIndex(p => p.Key.Equals(key));
            if (at >= 0)
                _pending[at] = (key, work);
            else
                _pending.Add((key, work));
            if (_running)
                return;
            _running = true;
        }
        _ = Task.Run(RunAsync);
    }

    private async Task RunAsync()
    {
        while (true)
        {
            Func<Task> work;
            lock (_gate)
            {
                if (_pending.Count == 0)
                {
                    _running = false;
                    return;
                }
                work = _pending[0].Work;
                _pending.RemoveAt(0);
            }
            await work().ConfigureAwait(false);
        }
    }
}
