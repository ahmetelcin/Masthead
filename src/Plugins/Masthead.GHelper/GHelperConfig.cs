using System.Text.Json;

namespace Masthead.GHelper;

/// <summary>G-Helper'ın ayar dosyasından okunanlar. Dosya yalnızca okunur, hiç yazılmaz.</summary>
/// <param name="HasDefaultShortcut">Mod değiştirme kısayolu Ctrl+Shift+F5; kullanıcı değiştirmemiş.</param>
public sealed record GHelperConfig(int? Mode, string? ModeName, bool HasDefaultShortcut = true)
{
    /// <summary>0 Eco, 1 Standard, 2 Ultimate; başka değer bilinmiyor.</summary>
    public int? GpuMode { get; init; }

    /// <summary>"Optimized": Eco ve Standard arasında prize göre kendiliğinden geçilir.</summary>
    public bool GpuAuto { get; init; }

    /// <summary>Yüzde.</summary>
    public int? ChargeLimit { get; init; }

    /// <summary>Sınır bir kez kaldırıldı, pil tam doluyor.</summary>
    public bool ChargeFull { get; init; }

    /// <summary>Modu doğrudan seçen kısayollar açık ve değiştirilmemiş.</summary>
    public bool HasDirectShortcuts { get; init; } = true;

    /// <returns>Dosya yazılırken yarım okunduysa <c>null</c>.</returns>
    public static GHelperConfig? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return null;
            int? mode = Number(doc.RootElement, "performance_mode");
            var root = doc.RootElement;
            return new GHelperConfig(mode, mode is { } m ? Name(root, m) : null,
                !root.TryGetProperty("keybind_profile", out _) && !root.TryGetProperty("modifier_keybind", out _))
            {
                GpuMode = Number(root, "gpu_mode") is int gpu and >= 0 and <= 2 ? gpu : null,
                GpuAuto = Number(root, "gpu_auto") == 1,
                ChargeLimit = Number(root, "charge_limit") is int limit and >= 40 and <= 100 ? limit : null,
                ChargeFull = Number(root, "charge_full") == 1,
                HasDirectShortcuts = Number(root, "skip_hotkeys") != 1
                    && !(root.TryGetProperty("modifier_keybind_alt", out var alt) && alt.ToString().Length > 0)
                    && !Enumerable.Range(0, 3).Any(i => root.TryGetProperty($"keybind_profile_{i}", out _)),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Name(JsonElement root, int mode) => mode switch
    {
        0 => Texts.Get("mode.balanced"),
        1 => Texts.Get("mode.turbo"),
        2 => Texts.Get("mode.silent"),
        _ => root.TryGetProperty($"mode_name_{mode}", out var name) && name.ValueKind == JsonValueKind.String
            && name.GetString() is { Length: > 0 } text ? text : Texts.Format("mode.custom", ("number", mode - 2)),
    };

    private static int? Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : null;
}
