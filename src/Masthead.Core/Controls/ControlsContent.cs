using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Controls;

/// <summary>Düğmelerin durumu; bilgisayarda olmayan denetim <c>null</c>.</summary>
/// <param name="Brightness">Laptop ekranının yüzdesi.</param>
/// <param name="Confirm">Kapatmak için ikinci kez basılması beklenen düğme.</param>
public sealed record ControlsState(bool? Wifi = null, bool? Bluetooth = null, bool? Microphone = null, int? Brightness = null, string? Confirm = null)
{
    /// <summary>Oyun modu açık.</summary>
    public bool? Game { get; init; }
}

/// <param name="Name">Windows'un verdiği ad.</param>
public sealed record OutputDevice(string Id, string Name, bool Selected);

/// <summary>Hızlı denetimlerin sayfası ve ses çıkışlarının ikinci menüsü.</summary>
public static class ControlsContent
{
    public const string ModuleId = "controls", ContentId = "quick", OutputsId = "outputs";
    public const string Wifi = "wifi", Bluetooth = "bluetooth", Microphone = "microphone", Output = "output", Capture = "capture", Lock = "lock", Game = "game", Brightness = "brightness";
    private const string OutputPrefix = "out:";

    public static ContentKey Page { get; } = new(ModuleId, ContentId);

    /// <summary>Bir eklenti kendi çıkışlarını göstermek için bunun yerine geçebilir.</summary>
    public static ContentKey OutputsPage { get; } = new(ModuleId, OutputsId);

    public static IslandContent Build(ControlsState state)
    {
        var actions = new List<IslandAction>();
        Toggle(Wifi, "Wi-Fi", state.Wifi, "\uE701", "\uEB5E");
        Toggle(Bluetooth, "Bluetooth", state.Bluetooth, "\uE702", "\uE702");
        Toggle(Microphone, Texts.Get("controls.microphone"), state.Microphone, "\uE720", "\uF781");
        Toggle(Game, Texts.Get("controls.game"), state.Game, "\uE7FC", "\uE7FC");
        actions.Add(new(Output, Texts.Get("controls.output"), new("\uE7F5")));
        actions.Add(new(Capture, Texts.Get("controls.capture"), new("\uE7A8")));
        actions.Add(new(Lock, Texts.Get("controls.lock"), new("\uE72E")));
        return new IslandContent(ContentId, Texts.Get("page.controls"), Icon: new("\uE9E9"), PanelOnly: true, Layout: IslandLayout.Controls, Actions: actions,
            Sliders: state.Brightness is { } level ? [new(Brightness, Texts.Get("controls.brightness"), level / 100.0)] : null)
        {
            Sensors = state.Microphone == false ? SensorUse.Muted : SensorUse.None,
        };

        void Toggle(string id, string name, bool? on, string glyph, string offGlyph)
        {
            if (on is { } value)
                actions.Add(new(id, state.Confirm == id ? Texts.Get("controls.confirm") : name, new(value ? glyph : offGlyph), Selected: value));
        }
    }

    /// <summary>Kapatması başka şeyi koparır: kulaklık veya internet gider.</summary>
    public static bool NeedsConfirm(string id) => id is Wifi or Bluetooth;

    public static IslandContent Outputs(IReadOnlyList<OutputDevice> devices) => new(OutputsId, Texts.Get("volume.output"), PanelOnly: true, Layout: IslandLayout.Detail, CompanionOf: Page,
        Actions: [.. devices.Where(d => !IsInternal(d.Name)).Take(ContentRules.MaxActions).Select(d => new IslandAction(OutputPrefix + d.Id, ShortName(d.Name), Selected: d.Selected))]);

    public static string? Chosen(string action) => action.StartsWith(OutputPrefix, StringComparison.Ordinal) ? action[OutputPrefix.Length..] : null;

    /// <summary>Sonar'ın mikrofonu işlemek için kullandığı çıkış; oraya giden ses duyulmaz.</summary>
    private static bool IsInternal(string name) => name.StartsWith("SteelSeries Sonar - Microphone", StringComparison.Ordinal);

    /// <summary>"Kulaklık (2- Arctis GameBuds)" gibi adlarda aygıtı parantez içi anlatır; "Sonar - Gaming" gibi kanallarda dışı.</summary>
    public static string ShortName(string name)
    {
        int open = name.IndexOf(" (", StringComparison.Ordinal);
        if (open <= 0 || !name.EndsWith(')'))
            return name;
        string kind = name[..open], device = name[(open + 2)..^1];
        if (kind.Contains(" - ", StringComparison.Ordinal))
            return kind.Replace("SteelSeries ", "", StringComparison.Ordinal);
        // Aynı aygıt başka yuvaya takılınca Windows başına "2- " ekler.
        int dash = device.IndexOf("- ", StringComparison.Ordinal);
        if (dash > 0 && device[..dash].All(char.IsAsciiDigit))
            device = device[(dash + 2)..];
        // Ekranlarda adı sürücü değil, monitörün kendisi taşır.
        return device.Contains("Display Audio", StringComparison.Ordinal) || device.Contains("Audio Enhancer", StringComparison.Ordinal) ? kind : device;
    }
}
