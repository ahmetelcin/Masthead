using Masthead.Core.Content;
using Masthead.Core.Modules;

namespace Masthead.SteelSeries;

/// <summary>Sonar ve kulaklık pili tek eklentidir; ikisi birbirinden habersiz çalışır.</summary>
public sealed class SteelSeriesModule : IIslandModule
{
    private readonly SonarModule _sonar = new();
    private readonly EarbudModule _earbuds = new();

    public string Id => "sonar";

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task[] parts = [_sonar.StartAsync(context, stop.Token), _earbuds.StartAsync(context, stop.Token)];
        var first = await Task.WhenAny(parts);
        // Biri hata verdiyse öteki de durur; ada eklentiyi bütün olarak kapatır.
        await stop.CancelAsync();
        await Task.WhenAll(parts).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await first;
    }

    public Task OnPanelAsync(bool open, CancellationToken ct) =>
        Task.WhenAll(_sonar.OnPanelAsync(open, ct), _earbuds.OnPanelAsync(open, ct));

    public async Task OnSettingsAsync(CancellationToken ct)
    {
        _earbuds.Wake();
        await _sonar.OnSettingsAsync(ct);
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => _sonar.OnActionAsync(contentId, actionId, ct);

    public Task OnSliderAsync(string contentId, string sliderId, double value, CancellationToken ct) =>
        _sonar.OnSliderAsync(contentId, sliderId, value, ct);

    public ValueTask DisposeAsync() => _sonar.DisposeAsync();
}
