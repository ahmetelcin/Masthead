using Masthead.Core.Modules;
using Masthead.Progress;
using Microsoft.Win32;

namespace Masthead.Cs2;

/// <summary>Counter-Strike 2 maçı. Veri yalnızca oyunun resmî Game State Integration çıkışından gelir.</summary>
public sealed class Cs2Module : IIslandModule
{
    /// <summary>cfg dosyasına yazıldığı için sabittir.</summary>
    private const int Port = 47930;

    private readonly Cs2Service _service = new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Masthead", "plugin-data", "cs2"),
        // Yalnızca denemede: gerçek CS2'ye dokunmadan sahte bir Steam klasörü okunur.
        () => Environment.GetEnvironmentVariable("MASTHEAD_STEAM")
            ?? Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string,
        Port) { ReadIcon = ProgramIcon.Read };

    public string Id => _service.Id;

    public Task StartAsync(IIslandContext context, CancellationToken ct) => _service.StartAsync(context, ct);

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => _service.OnActionAsync(contentId, actionId, ct);

    public Task OnSettingsAsync(CancellationToken ct)
    {
        _service.ChangeSettings();
        return Task.CompletedTask;
    }

    public Task CleanUpAsync(CancellationToken ct) => _service.CleanUpAsync();

    public ValueTask DisposeAsync() => _service.DisposeAsync();
}
