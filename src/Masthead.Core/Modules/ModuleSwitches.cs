using Masthead.Core.Languages;
using Masthead.Core.Plugins;

namespace Masthead.Core.Modules;

/// <param name="Name">Kullanıcıya görünen ad.</param>
/// <param name="IsPlugin">Eklenti; kullanıcı açana kadar kapalıdır.</param>
/// <param name="StartsOff">Yerleşik ama kullanıcı açana kadar kapalı.</param>
public sealed record ModuleChoice(string Id, string Name, Func<IIslandModule> Create, bool IsPlugin = false, bool StartsOff = false)
{
    /// <summary>Kapalılar değil, açılanlar kaydedilir.</summary>
    public bool OptIn => IsPlugin || StartsOff;

    /// <summary>Kullanıcı kendi eliyle açarken, modül başlamadan önce çağrılır.</summary>
    public Action? Opening { get; init; }
}

/// <summary>Kullanıcının tek tek açıp kapatabildiği modüller.</summary>
public sealed class ModuleSwitches
{
    private readonly ModuleHost _host;
    private readonly HashSet<string> _disabled, _plugins;
    private readonly Dictionary<string, string> _faults = new(StringComparer.Ordinal);

    /// <param name="disabled">Kapatılan yerleşik modüller.</param>
    /// <param name="plugins">Açılan eklentiler ve kapalı başlayan modüller.</param>
    public ModuleSwitches(ModuleHost host, IReadOnlyList<ModuleChoice> choices, IEnumerable<string> disabled, IEnumerable<string>? plugins = null)
    {
        (_host, Choices) = (host, choices);
        _disabled = new(disabled, StringComparer.Ordinal);
        _plugins = new(plugins ?? [], StringComparer.Ordinal);
        host.Faulted += (id, e) =>
        {
            _faults[id] = e is PluginException ? e.Message : Texts.Get("module.failed");
            Faulted?.Invoke();
        };
    }

    public IReadOnlyList<ModuleChoice> Choices { get; private set; }

    /// <summary>Sonradan kurulan eklenti; aynı kimlikli eskisinin yerine geçer. Kullanıcı açana kadar kapalıdır.</summary>
    public void Add(ModuleChoice choice)
    {
        Choices = Choices.Any(c => c.Id == choice.Id) ? [.. Choices.Select(c => c.Id == choice.Id ? choice : c)] : [.. Choices, choice];
        _faults.Remove(choice.Id);
        Changed?.Invoke();
    }

    /// <summary>Kaldırılan eklenti kapanır; yeniden kurulursa kapalı gelir.</summary>
    public void Remove(string id)
    {
        Set(id, false);
        Choices = [.. Choices.Where(c => c.Id != id)];
        _plugins.Remove(id);
        _faults.Remove(id);
        Changed?.Invoke();
    }

    /// <summary>Tanınmayan kimlikler de korunur: eski sürüme dönülünce tercih kaybolmasın.</summary>
    public IReadOnlyList<string> Disabled => [.. _disabled.Order(StringComparer.Ordinal)];

    public IReadOnlyList<string> EnabledPlugins => [.. _plugins.Order(StringComparer.Ordinal)];

    public event Action? Changed;

    /// <summary>Bir modül kendiliğinden kapandı; kullanıcının seçimi değişmedi.</summary>
    public event Action? Faulted;

    /// <summary>Hata verip kapanan modül kapalı görünür; yeniden açılabilir.</summary>
    public bool IsOn(string id) => _host.IsRunning(id);

    /// <returns>Neden kendiliğinden kapandığı; çalışıyorsa <c>null</c>.</returns>
    public string? FaultOf(string id) => IsOn(id) ? null : _faults.GetValueOrDefault(id);

    public void StartEnabled()
    {
        foreach (var choice in Choices.Where(c => c.OptIn ? _plugins.Contains(c.Id) : !_disabled.Contains(c.Id)))
            _host.Start(choice.Create());
    }

    public void Set(string id, bool on)
    {
        // Hata verip kapanan zaten kapalıdır; kapatılınca bir daha kendiliğinden açılmaz.
        if (on == IsOn(id) && (on || !_faults.ContainsKey(id)) || Choices.FirstOrDefault(c => c.Id == id) is not { } choice)
            return;
        var saved = choice.OptIn ? _plugins : _disabled;
        if (on == choice.OptIn)
            saved.Add(id);
        else
            saved.Remove(id);
        _faults.Remove(id);
        if (on)
        {
            choice.Opening?.Invoke();
            _host.Start(choice.Create());
        }
        else
            _ = _host.StopAsync(id);
        Changed?.Invoke();
    }
}
