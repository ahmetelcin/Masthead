using DynamicBaba.Core.Modules;
using DynamicBaba.Core.Power;
using Windows.System.Power;

namespace DynamicBaba.App.Modules;

/// <summary>Laptop pili; değişince Windows haber verir.</summary>
public sealed class BatteryModule : IIslandModule
{
    public const string ModuleId = "battery";

    /// <summary>Fiş takılınca Windows birkaç olayı ayrı ayrı yollar; arası yanlış durum gösterir.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly LowBatteryWatch _low = new();
    private LaptopBattery? _laptop;

    public string Id => ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        PowerManager.RemainingChargePercentChanged += OnPower;
        PowerManager.BatteryStatusChanged += OnPower;
        PowerManager.PowerSupplyStatusChanged += OnPower;
        PowerManager.RemainingDischargeTimeChanged += OnPower;
        while (true)
        {
            Update(context);
            await _wake.WaitAsync(ct);
            await Task.Delay(SettleTime, ct);
        }
    }

    private void Update(IIslandContext context)
    {
        var now = Read();
        if (now == _laptop)
            return;
        if (now is null)
        {
            _laptop = null;
            context.Remove(BatteryContent.ContentId);
            return;
        }
        if (BatteryContent.PlugNotice(_laptop, now) is { } notice)
            context.Notify(notice, transient: true);
        if (_low.Check(now.Percent, now.State == PowerState.OnBattery))
            context.Notify(BatteryContent.LaptopLow(now.Percent), TimeSpan.FromSeconds(6));
        _laptop = now;
        context.Publish(BatteryContent.Build(now));
    }

    private static LaptopBattery? Read()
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
        return new LaptopBattery(PowerManager.RemainingChargePercent, state, left);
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
