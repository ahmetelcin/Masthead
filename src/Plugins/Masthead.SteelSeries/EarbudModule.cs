using System.Diagnostics;
using Masthead.Core.Modules;
using Masthead.Core.Power;

namespace Masthead.SteelSeries;

/// <summary>Arctis GameBuds pili. Panel açılınca, panel kapalıyken en fazla beş dakikada bir sorulur.</summary>
internal sealed class EarbudModule
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    /// <summary>Panel art arda açılıp kapanınca kulaklık her seferinde sorulmasın.</summary>
    private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly LowBatteryWatch _low = new();

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        EarbudBattery? shown = null, now = null;
        long? readAt = null;
        while (true)
        {
            bool show = context.IsOn("earbuds"), warn = context.IsOn("low-battery");
            if (!show && !warn)
            {
                // İkisi de kapalıysa kulaklığa hiçbir şey sorulmaz.
                (now, readAt) = (null, null);
            }
            else if (readAt is not { } last || Stopwatch.GetElapsedTime(last) >= MinInterval)
            {
                now = GameBuds.FindReceiver() is { } receiver ? await GameBuds.ReadAsync(receiver, ct) : null;
                readAt = Stopwatch.GetTimestamp();
                if (now?.Lowest is { } lowest && _low.Check(lowest) && warn)
                    context.Notify(EarbudContent.Low(now), TimeSpan.FromSeconds(6));
            }
            var page = show ? now : null;
            if (page != shown)
            {
                shown = page;
                if (EarbudContent.Build(page) is { } content)
                    context.Publish(content);
                else
                    context.Remove(EarbudContent.ContentId);
            }
            await _wake.WaitAsync(Interval, ct);
        }
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        if (open)
            Wake();
        return Task.CompletedTask;
    }

    /// <summary>Panel açıldı veya bir ayar değişti: beklenmeden yeniden bakılır.</summary>
    public void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // Zaten uyanmak üzere.
        }
    }
}
