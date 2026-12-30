using Masthead.Core.Modules;

namespace Masthead.Lol;

/// <summary>League of Legends maçı. Veri yalnızca oyunun bu bilgisayarda açtığı resmî Live Client Data API'sinden gelir.</summary>
public sealed class LolModule : IIslandModule
{
    private readonly LiveClient _client = new();
    private readonly LolService _service;

    public LolModule() => _service = new(_client.ReadAsync,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Masthead", "plugin-data", "lol"));

    public string Id => _service.Id;

    public Task StartAsync(IIslandContext context, CancellationToken ct) => _service.StartAsync(context, ct);

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => _service.OnActionAsync(contentId, actionId, ct);

    public Task OnSettingsAsync(CancellationToken ct)
    {
        _service.ChangeSettings();
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _service.DisposeAsync().ConfigureAwait(false);
        _client.Dispose();
    }
}
