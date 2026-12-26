using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using Microsoft.Win32;

namespace Masthead.App.Modules;

/// <summary>Saati dakikada bir kez, tam dakika başında yayınlar.</summary>
public sealed class ClockModule : IIslandModule
{
    public const string ModuleId = "clock";
    public const string ContentId = "now";

    private readonly SemaphoreSlim _clockChanged = new(0, 1);

    public string Id => ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        SystemEvents.TimeChanged += OnTimeChanged;
        while (true)
        {
            var now = DateTime.Now;
            string time = now.ToString("t", CultureInfo.CurrentCulture);
            context.Publish(new IslandContent(ContentId, time, now.ToString(Texts.Get("date.day"), Language.Culture), new IslandIcon("\uE823"),
                Layout: IslandLayout.Summary,
                Facts: [new(ClosedSlot.Time, time), new(ClosedSlot.Date, now.ToString(Texts.Get("date.short"), Language.Culture))]));
            // Zamanlayıcı birkaç ms erken uyanabilir; küçük pay eski dakikayı yazmayı önler.
            var untilNextMinute = TimeSpan.FromMinutes(1) - TimeSpan.FromTicks(now.Ticks % TimeSpan.TicksPerMinute)
                + TimeSpan.FromMilliseconds(20);
            await _clockChanged.WaitAsync(untilNextMinute, ct);
        }
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;

    public ValueTask DisposeAsync()
    {
        SystemEvents.TimeChanged -= OnTimeChanged;
        return ValueTask.CompletedTask;
    }

    private void OnTimeChanged(object? sender, EventArgs e)
    {
        TimeZoneInfo.ClearCachedData();
        try
        {
            _clockChanged.Release();
        }
        catch (SemaphoreFullException)
        {
            // Zaten uyanmak üzere.
        }
    }
}
