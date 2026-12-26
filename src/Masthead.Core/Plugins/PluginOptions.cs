using System.Collections.Immutable;

namespace Masthead.Core.Plugins;

/// <summary>Eklentilerin <c>plugin.json</c> dosyasında bildirdiği aç/kapa ayarları. Hepsi açık başlar; kapatılanlar kaydedilir.</summary>
/// <param name="off"><c>eklenti/ayar</c> biçiminde.</param>
public sealed class PluginOptions(IEnumerable<string>? off = null)
{
    private volatile ImmutableHashSet<string> _off = [.. off ?? []];

    public IReadOnlyList<string> Off => [.. _off.Order(StringComparer.Ordinal)];

    public event Action? Changed;

    /// <summary>Eklentinin kendi thread'inden de sorulur.</summary>
    public bool IsOn(string plugin, string setting) => !_off.Contains($"{plugin}/{setting}");

    public void Set(string plugin, string setting, bool on)
    {
        if (on == IsOn(plugin, setting))
            return;
        _off = on ? _off.Remove($"{plugin}/{setting}") : _off.Add($"{plugin}/{setting}");
        Changed?.Invoke();
    }

    /// <summary>Kaldırılan eklenti yeniden kurulursa baştan başlar.</summary>
    public void Forget(string plugin)
    {
        var left = _off.Where(o => !o.StartsWith(plugin + "/", StringComparison.Ordinal)).ToImmutableHashSet();
        if (left.Count == _off.Count)
            return;
        _off = left;
        Changed?.Invoke();
    }
}
