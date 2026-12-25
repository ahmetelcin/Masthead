using DynamicBaba.App.Platform;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.Power;
using Windows.System.Power;

namespace DynamicBaba.App.Modules;

/// <summary>
/// Laptop ve kulaklık pili. Laptop pilini Windows haber verir; kulaklık panel açılınca,
/// panel kapalıyken en fazla beş dakikada bir sorulur.
/// </summary>
public sealed class BatteryModule : IIslandModule
{
    public const string ModuleId = "battery";

    private static readonly TimeSpan EarbudInterval = TimeSpan.FromMinutes(5);
    /// <summary>Panel art arda açılıp kapanınca kulaklık her seferinde sorulmasın.</summary>
    private static readonly TimeSpan MinEarbudInterval = TimeSpan.FromSeconds(10);
    /// <summary>Fiş takılınca Windows birkaç olayı ayrı ayrı yollar; arası yanlış durum gösterir.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly LowBatteryWatch _laptopLow = new(), _earbudsLow = new();
    private volatile bool _panelOpened;
    private DateTime _askedAt;
    private LaptopBattery? _laptop;
    private EarbudBattery? _earbuds;
    private (LaptopBattery?, EarbudBattery?)? _shown;

    public string Id => ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        PowerManager.RemainingChargePercentChanged += OnPower;
        PowerManager.BatteryStatusChanged += OnPower;
        PowerManager.PowerSupplyStatusChanged += OnPower;
        PowerManager.RemainingDischargeTimeChanged += OnPower;
        while (true)
        {
            UpdateLaptop(context);
            await UpdateEarbudsAsync(context, ct);
            var state = (_laptop, _earbuds);
            if (_shown != state)
            {
                _shown = state;
                if (BatteryContent.Build(_laptop, _earbuds) is { } content)
                    context.Publish(content);
                else
                    context.Remove(BatteryContent.ContentId);
            }

            var untilNext = _askedAt + EarbudInterval - DateTime.UtcNow;
            if (await _wake.WaitAsync(untilNext > SettleTime ? untilNext : SettleTime, ct) && !_panelOpened)
                await Task.Delay(SettleTime, ct);
        }
    }

    private void UpdateLaptop(IIslandContext context)
    {
        if (ReadLaptop() is not { } now)
        {
            _laptop = null;
            return;
        }
        if (BatteryContent.PlugNotice(_laptop, now) is { } notice)
            context.Notify(notice, transient: true);
        if (_laptopLow.Check(now.Percent, now.State == PowerState.OnBattery))
            context.Notify(BatteryContent.LaptopLow(now.Percent), TimeSpan.FromSeconds(6));
        _laptop = now;
    }

    private static LaptopBattery? ReadLaptop()
    {
        var status = PowerManager.BatteryStatus;
        if (status == BatteryStatus.NotPresent)
            return null;
        var state = status switch
        {
            BatteryStatus.Charging => PowerState.Charging,
            BatteryStatus.Discharging => PowerState.OnBattery,
            _ => PowerState.Holding,
        };
        // Windows süreyi henüz hesaplamadıysa çok büyük bir değer verir.
        TimeSpan? left = state == PowerState.OnBattery && PowerManager.RemainingDischargeTime is var t && t < TimeSpan.FromDays(2)
            ? TimeSpan.FromMinutes(Math.Floor(t.TotalMinutes)) : null;
        return new LaptopBattery(PowerManager.RemainingChargePercent, state, left,
            state == PowerState.Holding ? GHelperFile.Read()?.ChargeLimit : null);
    }

    private async Task UpdateEarbudsAsync(IIslandContext context, CancellationToken ct)
    {
        bool opened = _panelOpened;
        _panelOpened = false;
        var since = DateTime.UtcNow - _askedAt;
        if (since < (opened ? MinEarbudInterval : EarbudInterval))
            return;
        _askedAt = DateTime.UtcNow;
        _earbuds = GameBuds.FindReceiver() is { } receiver ? await GameBuds.ReadAsync(receiver, ct) : null;
        if (_earbuds is { } b && new[] { b.Left, b.Right }.Min() is { } lowest && _earbudsLow.Check(lowest))
            context.Notify(BatteryContent.EarbudsLow(b), TimeSpan.FromSeconds(6));
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        if (open)
        {
            _panelOpened = true;
            Wake();
        }
        return Task.CompletedTask;
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;

    private void OnPower(object? sender, object e) => Wake();

    private void Wake()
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

    public ValueTask DisposeAsync()
    {
        PowerManager.RemainingChargePercentChanged -= OnPower;
        PowerManager.BatteryStatusChanged -= OnPower;
        PowerManager.PowerSupplyStatusChanged -= OnPower;
        PowerManager.RemainingDischargeTimeChanged -= OnPower;
        return ValueTask.CompletedTask;
    }
}
