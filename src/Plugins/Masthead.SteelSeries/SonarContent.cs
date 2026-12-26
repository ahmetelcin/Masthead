using System.Globalization;
using Masthead.Core.Audio;
using Masthead.Core.Content;
using Masthead.Core.Controls;
using Masthead.Core.Languages;

namespace Masthead.SteelSeries;

/// <summary>Sonar durumunu panel sayfasına, kullanıcı hareketlerini Sonar isteklerine çevirir.</summary>
public static class SonarContent
{
    /// <summary>Sayfaya iki sıra kutu sığar.</summary>
    public const int MaxPresets = 6;
    public const string ContentId = "mixer", PresetsId = "eq", OutputsId = "outputs", NextRouteId = "route";
    private const string SonarDevice = "SteelSeries Sonar";

    public static bool IsSonarDevice(string name) => name.Contains(SonarDevice, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Ses tuşları Sonar'ın ana sesini ancak klasik modda ve ses Sonar'ın aygıtına giderken değiştirir.
    /// Öbür durumlarda ses adanın kendi Windows sayfasında kalır.
    /// </summary>
    /// <param name="output">Windows'un varsayılan çıkışı.</param>
    public static bool OwnsVolume(SonarState state, string? output) =>
        state.Mode == SonarMode.Classic && Master(state.Channels) is not null && output is not null && IsSonarDevice(output);

    public static string StreamerNote => Texts.Get("streamer");

    /// <summary>Hep aynı: kanaldan kanala geçince bildirimler sıraya girmez, yerinde değişir.</summary>
    private const string NoticeId = "level";
    private const string ChatMixId = "chatMix", MutePrefix = "mute:", PresetPrefix = "eq:";
    private const string SoundGlyph = "\uE767", MuteGlyph = "\uE74F";

    /// <param name="ownsVolume">Bu sayfa adanın ses sayfasının yerine geçer.</param>
    public static IslandContent Build(SonarState state, bool ownsVolume = false)
    {
        var icon = new IslandIcon("\uE9E9");
        if (state.Mode != SonarMode.Classic)
        {
            return new IslandContent(ContentId, "Sonar",
                state.Mode == SonarMode.Streamer ? StreamerNote : Texts.Get("modeUnknown"), icon, PanelOnly: true);
        }

        var sliders = state.Channels.Select(c => new IslandSlider(c.Id, Label(c.Id), c.Volume,
            new IslandAction(MutePrefix + c.Id, Texts.Format("mute", ("name", Label(c.Id))), new IslandIcon(c.Muted ? MuteGlyph : SoundGlyph), c.Muted))).ToList();
        if (state.ChatMix is { } balance)
            sliders.Add(new IslandSlider(ChatMixId, "ChatMix", (balance + 1) / 2));

        return new IslandContent(ContentId, "Sonar", Icon: icon, Sliders: sliders, PanelOnly: true,
            Facts: ownsVolume && Master(state.Channels) is { } master
                ? [new(ClosedSlot.Volume, LevelText(master), VolumeContent.LevelIcon(master.Volume, master.Muted))] : null,
            Replaces: ownsVolume ? VolumeContent.Page : null);
    }

    /// <summary>Ses tuşlarıyla değişen ana ses.</summary>
    /// <returns>Kullanıcının fark edeceği bir değişiklik yoksa <c>null</c>.</returns>
    public static IslandContent? MasterNotice(IReadOnlyList<SonarChannel> before, IReadOnlyList<SonarChannel> now) =>
        Master(before) is { } old && Master(now) is { } master && (Percent(old), old.Muted) != (Percent(master), master.Muted)
            ? new IslandContent(NoticeId, LevelText(master), Texts.Get("master"), VolumeContent.LevelIcon(master.Volume, master.Muted), master.Muted ? 0 : master.Volume)
            : null;

    /// <summary>Değişen kanalın sesi; ana ses ayrıca bildirilir.</summary>
    /// <returns>Kullanıcının fark edeceği bir değişiklik yoksa <c>null</c>.</returns>
    public static IslandContent? Notice(IReadOnlyList<SonarChannel> before, IReadOnlyList<SonarChannel> now)
    {
        static (int, bool) Shown(SonarChannel c) => (Percent(c), c.Muted);
        var changed = now.FirstOrDefault(c => c.Id != SonarJson.MasterId
            && before.FirstOrDefault(b => b.Id == c.Id) is { } old && Shown(old) != Shown(c));
        return changed is null ? null : new IslandContent(NoticeId, LevelText(changed),
            Label(changed.Id), new IslandIcon(changed.Muted ? MuteGlyph : Glyph(changed.Id)), changed.Muted ? 0 : changed.Volume);
    }

    /// <summary>Ana ses bütün kanalları birlikte oynatır; o zaman tek tek kanallar anlatılmaz.</summary>
    public static bool MasterChanged(IReadOnlyList<SonarChannel> before, IReadOnlyList<SonarChannel> now) =>
        Master(before) != Master(now);

    private static SonarChannel? Master(IReadOnlyList<SonarChannel> channels) => channels.FirstOrDefault(c => c.Id == SonarJson.MasterId);

    private static string LevelText(SonarChannel channel) =>
        channel.Muted ? Texts.Get("muted") : Phrases.Percent(Percent(channel));

    private static int Percent(SonarChannel channel) => (int)Math.Round(channel.Volume * 100);

    private static string Glyph(string channel) => channel switch
    {
        "game" => "\uE7FC",
        "chatRender" => "\uE8BD",
        "media" => "\uE8D6",
        "chatCapture" => "\uE720",
        _ => SoundGlyph,
    };

    /// <summary>EQ ayarları ayrı bir sayfadır; kanallarla birlikte sabit boya sığmaz.</summary>
    /// <returns>Seçecek ayar yoksa <c>null</c>.</returns>
    public static IslandContent? BuildPresets(SonarState state)
    {
        if (state.Mode != SonarMode.Classic)
            return null;
        // Seçili ayar favori değilse de görünmeli; yoksa hiçbiri seçili değilmiş gibi durur.
        var presets = state.Presets.Take(MaxPresets).ToList();
        if (state.SelectedPreset is { } selected && presets.TrueForAll(p => p.Id != selected.Id))
        {
            if (presets.Count == MaxPresets)
                presets.RemoveAt(presets.Count - 1);
            presets.Insert(0, selected);
        }
        return presets.Count == 0 ? null : new IslandContent(PresetsId, "EQ", Texts.Get("presets"), new IslandIcon("\uE9D9"), PanelOnly: true,
            Layout: IslandLayout.Choices, Actions: presets.Select(p => new IslandAction(PresetPrefix + p.Id, ShortName(p.Name),
                Selected: p.Id == state.SelectedPreset?.Id)).ToArray());
    }

    /// <summary>
    /// Hızlı denetimlerdeki "Ses çıkışı" menüsünün Sonar'a özel hâli. Windows'un çıkışı Sonar'da kalır,
    /// yalnızca kanalların sesi verdiği gerçek aygıt değişir.
    /// </summary>
    /// <param name="routed">Tek kanal; <c>null</c> hepsi.</param>
    /// <returns>Sonar aygıtlarını bildirmiyorsa <c>null</c>.</returns>
    public static IslandContent? BuildOutputs(SonarState state, string? routed)
    {
        var routes = Routed(state, routed);
        if (state.Mode != SonarMode.Classic || state.Devices.Count == 0 || routes.Length == 0)
            return null;
        return new IslandContent(OutputsId, Texts.Get("outputs"), PanelOnly: true, Layout: IslandLayout.Detail,
            CompanionOf: ControlsContent.Page, Replaces: ControlsContent.OutputsPage,
            Actions: [new(NextRouteId, routed is null ? Texts.Get("route.all") : Texts.Format("route.one", ("name", Label(ChannelOf(routed)))), new("\uE8AB")),
                .. state.Devices.Take(ContentRules.MaxActions - 1).Select(d => new IslandAction(d.Id, ControlsContent.ShortName(d.Name), Selected: Array.TrueForAll(routes, r => state.Routes[r] == d.Id)))]);
    }

    /// <summary>Hepsi → Oyun → Sohbet → Medya → (Aux) → Hepsi.</summary>
    public static string? NextRoute(SonarState state, string? routed)
    {
        var all = Routed(state, null);
        return all.ElementAtOrDefault(routed is null ? 0 : Array.IndexOf(all, routed) + 1);
    }

    /// <returns>Aygıt artık yoksa boş.</returns>
    public static string[] RouteRequests(SonarState state, string? routed, string device) => !state.Devices.Any(d => d.Id == device) ? []
        : [.. Routed(state, routed).Where(r => state.Routes[r] != device).Select(r => $"classicRedirections/{r}/deviceId/{Uri.EscapeDataString(device)}")];

    public static SonarState WithRoute(SonarState state, string? routed, string device)
    {
        var routes = state.Routes.ToDictionary();
        foreach (string route in Routed(state, routed))
            routes[route] = device;
        return state with { Routes = routes };
    }

    /// <summary>Çıkışı olan görünen kanallar; mikrofon bir çıkış değildir.</summary>
    private static string[] Routed(SonarState state, string? only) => [.. new[] { "game", "chat", "media", SonarJson.AuxId }
        .Where(r => (only is null || r == only) && state.Routes.ContainsKey(r) && state.Channels.Any(c => c.Id == ChannelOf(r)))];

    private static string ChannelOf(string route) => route == "chat" ? "chatRender" : route;

    /// <returns>Değer artık geçerli değilse <c>null</c>.</returns>
    public static string? SliderRequest(string sliderId, double value) =>
        sliderId == ChatMixId ? $"v1/chatMix?balance={Format(value * 2 - 1)}"
        : sliderId == SonarJson.MasterId || SonarJson.ChannelIds.Contains(sliderId) ? $"volumeSettings/classic/{sliderId}/Volume/{Format(value)}"
        : null;

    public static string? ActionRequest(string actionId, SonarState state)
    {
        if (actionId.StartsWith(PresetPrefix, StringComparison.Ordinal))
            return $"configs/{Uri.EscapeDataString(actionId[PresetPrefix.Length..])}/select";
        if (actionId.StartsWith(MutePrefix, StringComparison.Ordinal)
            && state.Channels.FirstOrDefault(c => c.Id == actionId[MutePrefix.Length..]) is { } channel)
            return $"volumeSettings/classic/{channel.Id}/Mute/{(channel.Muted ? "false" : "true")}";
        return null;
    }

    public static SonarState WithSlider(SonarState state, string sliderId, double value) => sliderId == ChatMixId
        ? state with { ChatMix = value * 2 - 1 }
        : state with { Channels = state.Channels.Select(c => c.Id == sliderId ? c with { Volume = value } : c).ToArray() };

    public static SonarState WithAction(SonarState state, string actionId)
    {
        if (actionId.StartsWith(PresetPrefix, StringComparison.Ordinal))
            return state.Presets.FirstOrDefault(p => PresetPrefix + p.Id == actionId) is { } preset ? state with { SelectedPreset = preset } : state;
        return state with { Channels = state.Channels.Select(c => MutePrefix + c.Id == actionId ? c with { Muted = !c.Muted } : c).ToArray() };
    }

    public static bool IsSame(SonarState? a, SonarState? b) => a is null || b is null
        ? a is null && b is null
        : a.Mode == b.Mode && a.ChatMix == b.ChatMix && a.SelectedPreset == b.SelectedPreset
            && a.Channels.SequenceEqual(b.Channels) && a.Presets.SequenceEqual(b.Presets) && a.Devices.SequenceEqual(b.Devices)
            && a.Routes.Count == b.Routes.Count && a.Routes.All(r => b.Routes.GetValueOrDefault(r.Key) == r.Value);

    private static string Label(string channel) => channel switch
    {
        SonarJson.MasterId => Texts.Get("channel.master"),
        "game" => Texts.Get("channel.game"),
        "chatRender" => Texts.Get("channel.chat"),
        "media" => Texts.Get("channel.media"),
        "aux" => "Aux",
        "chatCapture" => Texts.Get("channel.microphone"),
        _ => channel,
    };

    /// <summary>"Music: Rock" yerine "Rock": butonlar dar.</summary>
    private static string ShortName(string name) =>
        name.IndexOf(": ", StringComparison.Ordinal) is > 0 and var i && i + 2 < name.Length ? name[(i + 2)..] : name;

    private static string Format(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
