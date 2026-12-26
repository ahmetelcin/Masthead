using Masthead.Core.Modules;
using Masthead.Core.Power;

namespace Masthead.SteelSeries;

/// <summary>Arctis GameBuds pili. Panel açılınca, panel kapalıyken en fazla beş dakikada bir sorulur.</summary>
internal sealed class EarbudModule
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    /// <summary>Panel art arda açılıp kapanınca kulaklık her seferinde sorulmasın.</summary>
    private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly LowBatteryWatch _low = new();

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        EarbudBattery? shown = null;
        while (true)
        {
            var now = GameBuds.FindReceiver() is { } receiver ? await GameBuds.ReadAsync(receiver, ct) : null;
            if (now?.Lowest is { } lowest && _low.Check(lowest) && context.IsOn("low-battery"))
                context.Notify(EarbudContent.Low(now), TimeSpan.FromSeconds(6));
            if (now != shown)
            {
                shown = now;
                if (EarbudContent.Build(now) is { } content)
                    context.Publish(content);
                else
                    context.Remove(EarbudContent.ContentId);
            }
            await Task.Delay(MinInterval, ct);
            await _wake.WaitAsync(Interval - MinInterval, ct);
        }
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        if (open && _wake.CurrentCount == 0)
            _wake.Release();
        return Task.CompletedTask;
    }
}
