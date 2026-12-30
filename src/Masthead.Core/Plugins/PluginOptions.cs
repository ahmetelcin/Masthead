using System.Collections.Immutable;
using Masthead.Core.Display;

namespace Masthead.Core.Plugins;

/// <summary>Eklentilerin <c>plugin.json</c> dosyasında bildirdiği ayarların seçimleri. Yalnızca varsayılandan farklı olanlar kaydedilir.</summary>
/// <param name="off">Kapatılanlar, <c>eklenti/ayar</c> biçiminde.</param>
/// <param name="on">Kapalı başlayıp açılanlar.</param>
/// <param name="choices">Seçenekli ayarlarda seçilenler.</param>
/// <param name="places">Katmanların yerleri.</param>
public sealed class PluginOptions(IEnumerable<string>? off = null, IEnumerable<string>? on = null,
    IReadOnlyDictionary<string, string>? choices = null, IReadOnlyDictionary<string, OverlayPlace>? places = null)
{
    private static readonly StringComparer Order = StringComparer.Ordinal;

    // Eklentiler kendi thread'lerinden sorar; hiçbiri yerinde değişmez.
    private volatile ImmutableHashSet<string> _off = [.. off ?? []], _on = [.. on ?? []];
    private volatile ImmutableDictionary<string, string> _choices = (choices ?? ImmutableDictionary<string, string>.Empty).ToImmutableDictionary();
    private volatile ImmutableDictionary<string, OverlayPlace> _places = (places ?? ImmutableDictionary<string, OverlayPlace>.Empty).ToImmutableDictionary();
    private volatile ImmutableDictionary<string, PluginSetting> _known = ImmutableDictionary<string, PluginSetting>.Empty;

    public IReadOnlyList<string> Off => [.. _off.Order(Order)];

    public IReadOnlyList<string> On => [.. _on.Order(Order)];

    public IReadOnlyDictionary<string, string> Choices => _choices;

    public IReadOnlyDictionary<string, OverlayPlace> Places => _places;

    public event Action? Changed;

    /// <summary>Kimliği verilen eklentinin kendisinin de bilmesi gereken bir seçimi değişti; katmanın yeri bunlardan değildir.</summary>
    public event Action<string>? PluginChanged;

    /// <summary>Ayarların varsayılanları buradan bilinir; eklenti çalışmadan önce verilmelidir.</summary>
    public void Learn(PluginManifest plugin) =>
        _known = Without(_known, plugin.Id).SetItems(plugin.Settings.Select(s => KeyValuePair.Create($"{plugin.Id}/{s.Id}", s)));

    /// <summary>Bildirilmemiş ayar açık sayılır.</summary>
    public bool IsOn(string plugin, string setting)
    {
        string key = $"{plugin}/{setting}";
        return !_off.Contains(key) && (_on.Contains(key) || _known.GetValueOrDefault(key)?.On != false);
    }

    public void Set(string plugin, string setting, bool on)
    {
        if (on == IsOn(plugin, setting))
            return;
        string key = $"{plugin}/{setting}";
        (_off, _on) = (_off.Remove(key), _on.Remove(key));
        if (on != IsOn(plugin, setting))
            (_off, _on) = on ? (_off, _on.Add(key)) : (_off.Add(key), _on);
        PluginChanged?.Invoke(plugin);
        Changed?.Invoke();
    }

    /// <returns>Seçili seçeneğin kimliği; seçenekli bir ayar değilse <c>null</c>. Eklentinin kaldırdığı seçenek varsayılana döner.</returns>
    public string? Choice(string plugin, string setting)
    {
        string key = $"{plugin}/{setting}";
        if (_known.GetValueOrDefault(key) is not { Options: { } options } known)
            return null;
        return _choices.GetValueOrDefault(key) is { } chosen && options.Any(o => o.Id == chosen) ? chosen : known.Default;
    }

    public void Choose(string plugin, string setting, string option)
    {
        string key = $"{plugin}/{setting}";
        if (option == Choice(plugin, setting) || _known.GetValueOrDefault(key)?.Options?.Any(o => o.Id == option) != true)
            return;
        _choices = option == _known[key].Default ? _choices.Remove(key) : _choices.SetItem(key, option);
        PluginChanged?.Invoke(plugin);
        Changed?.Invoke();
    }

    public OverlayPlace Place(string plugin, string overlay) => _places.GetValueOrDefault($"{plugin}/{overlay}") ?? new();

    public void Move(string plugin, string overlay, OverlayPlace place)
    {
        if (place == Place(plugin, overlay))
            return;
        string key = $"{plugin}/{overlay}";
        _places = place == new OverlayPlace() ? _places.Remove(key) : _places.SetItem(key, place);
        Changed?.Invoke();
    }

    /// <summary>Kaldırılan eklenti yeniden kurulursa baştan başlar.</summary>
    public void Forget(string plugin)
    {
        int before = _off.Count + _on.Count + _choices.Count + _places.Count;
        bool Mine(string key) => key.StartsWith(plugin + "/", StringComparison.Ordinal);
        (_off, _on) = ([.. _off.Where(k => !Mine(k))], [.. _on.Where(k => !Mine(k))]);
        (_choices, _places, _known) = (Without(_choices, plugin), Without(_places, plugin), Without(_known, plugin));
        if (_off.Count + _on.Count + _choices.Count + _places.Count != before)
            Changed?.Invoke();
    }

    private static ImmutableDictionary<string, T> Without<T>(ImmutableDictionary<string, T> all, string plugin) =>
        all.RemoveRange(all.Keys.Where(k => k.StartsWith(plugin + "/", StringComparison.Ordinal)));
}
