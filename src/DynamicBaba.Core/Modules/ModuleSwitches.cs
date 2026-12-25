namespace DynamicBaba.Core.Modules;

/// <param name="Name">Kullanıcıya görünen ad.</param>
public sealed record ModuleChoice(string Id, string Name, Func<IIslandModule> Create);

/// <summary>Kullanıcının tek tek açıp kapatabildiği modüller.</summary>
public sealed class ModuleSwitches(ModuleHost host, IReadOnlyList<ModuleChoice> choices, IEnumerable<string> disabled)
{
    private readonly HashSet<string> _disabled = new(disabled, StringComparer.Ordinal);

    public IReadOnlyList<ModuleChoice> Choices => choices;

    /// <summary>Tanınmayan kimlikler de korunur: eski sürüme dönülünce tercih kaybolmasın.</summary>
    public IReadOnlyList<string> Disabled => [.. _disabled.Order(StringComparer.Ordinal)];

    public event Action? Changed;

    /// <summary>Hata verip kapanan modül kapalı görünür; yeniden açılabilir.</summary>
    public bool IsOn(string id) => host.IsRunning(id);

    public void StartEnabled()
    {
        foreach (var choice in choices.Where(c => !_disabled.Contains(c.Id)))
            host.Start(choice.Create());
    }

    public void Set(string id, bool on)
    {
        if (on == IsOn(id) || choices.FirstOrDefault(c => c.Id == id) is not { } choice)
            return;
        if (on)
        {
            _disabled.Remove(id);
            host.Start(choice.Create());
        }
        else
        {
            _disabled.Add(id);
            _ = host.StopAsync(id);
        }
        Changed?.Invoke();
    }
}
