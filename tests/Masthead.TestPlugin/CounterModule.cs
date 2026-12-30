using Masthead.Core.Content;
using Masthead.Core.Modules;

namespace Masthead.TestPlugin;

/// <summary>Yükleyicinin testleri için en küçük eklenti: düğmesine basıldıkça sayar.</summary>
public sealed class CounterModule : IIslandModule
{
    private IIslandContext? _context;
    private int _count;

    public string Id => "ornek";

    public Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        Publish();
        return Task.CompletedTask;
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        if (actionId == "hata")
            throw new InvalidOperationException("Bilerek");
        _count++;
        Publish();
        return Task.CompletedTask;
    }

    /// <summary>Çağrıldığı, eklentilerin klasöründeki dosyadan anlaşılır.</summary>
    public Task CleanUpAsync(CancellationToken ct) =>
        File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(typeof(CounterModule).Assembly.Location)!, "..", "temizlendi"), "", ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private void Publish() => _context!.Publish(new IslandContent("sayac", "Sayaç", $"{_count} kez basıldı", new IslandIcon("\uE8EF"),
        Actions: [new("artir", "Artır"), new("hata", "Hata ver")], PanelOnly: true));
}
