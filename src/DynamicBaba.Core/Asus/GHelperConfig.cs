using System.Text.Json;

namespace DynamicBaba.Core.Asus;

/// <summary>G-Helper'ın ayar dosyasından okunanlar. Dosya yalnızca okunur, hiç yazılmaz.</summary>
/// <param name="ChargeLimit">Şarj sınırı (yüzde).</param>
/// <param name="HasDefaultShortcut">Mod değiştirme kısayolu Ctrl+Shift+F5; kullanıcı değiştirmemiş.</param>
public sealed record GHelperConfig(int? Mode, string? ModeName, int? ChargeLimit, bool HasDefaultShortcut = true)
{
    /// <returns>Dosya yazılırken yarım okunduysa <c>null</c>.</returns>
    public static GHelperConfig? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return null;
            int? mode = Number(doc.RootElement, "performance_mode");
            return new GHelperConfig(mode, mode is { } m ? Name(doc.RootElement, m) : null,
                Number(doc.RootElement, "charge_limit") is >= 20 and <= 100 and var limit ? limit : null,
                !doc.RootElement.TryGetProperty("keybind_profile", out _) && !doc.RootElement.TryGetProperty("modifier_keybind", out _));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Name(JsonElement root, int mode) => mode switch
    {
        0 => "Dengeli",
        1 => "Turbo",
        2 => "Sessiz",
        _ => root.TryGetProperty($"mode_name_{mode}", out var name) && name.ValueKind == JsonValueKind.String
            && name.GetString() is { Length: > 0 } text ? text : $"Özel {mode - 2}",
    };

    private static int? Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : null;
}
