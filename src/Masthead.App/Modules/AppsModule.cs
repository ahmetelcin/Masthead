using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Masthead.App.Platform;
using Masthead.Core.Apps;
using Masthead.Core.Languages;
using Masthead.Core.Modules;

namespace Masthead.App.Modules;

/// <summary>Kullanıcının seçtiği uygulamalar; ayarlardan değişir.</summary>
internal sealed class PinOptions(IReadOnlyList<AppPin> pins)
{
    public IReadOnlyList<AppPin> Pins { get; private set; } = pins;

    public event Action? Changed;

    public bool Has(string target) => Pins.Any(p => p.Target.Equals(target, StringComparison.OrdinalIgnoreCase));

    public void Set(IEnumerable<AppPin> value)
    {
        Pins = [.. value.Where(p => AppPin.IsValid(p.Target)).DistinctBy(p => p.Target, StringComparer.OrdinalIgnoreCase).Take(AppContent.Max)];
        Changed?.Invoke();
    }
}

/// <summary>Seçilen uygulamaların simgeleri; tıklanınca açılırlar.</summary>
internal sealed class AppsModule(PinOptions options, Action closePanel) : IIslandModule
{
    private readonly Lock _gate = new();
    private IIslandContext? _context;
    private IReadOnlyList<AppPin> _shown = [];

    public string Id => AppContent.ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        options.Changed += OnChanged;
        await Task.Run(Show, ct);
        await Task.Delay(Timeout.Infinite, ct);
    }

    // Simgeleri okumak arayüzü bekletmesin.
    private void OnChanged() => Task.Run(Show);

    private void Show()
    {
        lock (_gate)
        {
            _shown = options.Pins;
            if (AppContent.Build(_shown, p => AppIcons.Read(p.Target)) is { } page)
                _context!.Publish(page);
            else
                _context!.Remove(AppContent.ContentId);
        }
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        AppPin? pin;
        lock (_gate)
            pin = AppContent.Opened(actionId) is { } index ? _shown.ElementAtOrDefault(index) : null;
        if (pin is null || !AppPin.IsValid(pin.Target))
            return Task.CompletedTask;
        try
        {
            Process.Start(new ProcessStartInfo(pin.Target) { UseShellExecute = true, WorkingDirectory = pin.IsStartApp ? "" : Path.GetDirectoryName(pin.Target) })?.Dispose();
            closePanel();
        }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException)
        {
            // İleti dosyanın adını taşır, yazılmaz. 1223: kullanıcı yönetici iznini vermedi.
            int code = (e as Win32Exception)?.NativeErrorCode ?? 0;
            _context!.Log($"Couldn't open the app: {code}");
            if (code != 1223)
                _context.Notify(new("failed", pin.Name, Texts.Get("apps.failed"), new("\uE7BA")), TimeSpan.FromSeconds(5));
        }
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        options.Changed -= OnChanged;
        return ValueTask.CompletedTask;
    }
}
