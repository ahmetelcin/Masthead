namespace DynamicBaba.Core.Modules;

/// <param name="Name">Kullanıcıya görünen ad.</param>
/// <param name="IsPlugin">Eklenti; kullanıcı açana kadar kapalıdır.</param>
public sealed record ModuleChoice(string Id, string Name, Func<IIslandModule> Create, bool IsPlugin = false);

/// <summary>Kullanıcının tek tek açıp kapatabildiği modüller.</summary>
/// <param name="disabled">Kapatılan yerleşik modüller.</param>
/// <param name="plugins">Açılan eklentiler.</param>
public sealed class ModuleSwitches(ModuleHost host, IReadOnlyList<ModuleChoice> choices, IEnumerable<string> disabled, IEnumerable<string>? plugins = null)
{
    private readonly HashSet<string> _disabled = new(disabled, StringComparer.Ordinal);
    private readonly HashSet<string> _plugins = new(plugins ?? [], StringComparer.Ordinal);

    public IReadOnlyList<ModuleChoice> Choices => choices;

    /// <summary>Tanınmayan kimlikler de korunur: eski sürüme dönülünce tercih kaybolmasın.</summary>
    public IReadOnlyList<string> Disabled => [.. _disabled.Order(StringComparer.Ordinal)];

    public IReadOnlyList<string> EnabledPlugins => [.. _plugins.Order(StringComparer.Ordinal)];

    public event Action? Changed;

    /// <summary>Hata verip kapanan modül kapalı görünür; yeniden açılabilir.</summary>
    public bool IsOn(string id) => host.IsRunning(id);

    public void StartEnabled()
    {
        foreach (var choice in choices.Where(c => c.IsPlugin ? _plugins.Contains(c.Id) : !_disabled.Contains(c.Id)))
            host.Start(choice.Create());
    }

    public void Set(string id, bool on)
    {
        if (on == IsOn(id) || choices.FirstOrDefault(c => c.Id == id) is not { } choice)
            return;
        var saved = choice.IsPlugin ? _plugins : _disabled;
        if (on == choice.IsPlugin)
            saved.Add(id);
        else
            saved.Remove(id);
        if (on)
            host.Start(choice.Create());
        else
            _ = host.StopAsync(id);
        Changed?.Invoke();
    }
}
