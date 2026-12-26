using System.Globalization;
using DynamicBaba.Core.Audio;
using DynamicBaba.Core.Content;

namespace DynamicBaba.SteelSeries;

/// <summary>Sonar durumunu panel sayfasına, kullanıcı hareketlerini Sonar isteklerine çevirir.</summary>
public static class SonarContent
{
    /// <summary>Sayfaya iki sıra kutu sığar.</summary>
    public const int MaxPresets = 6;
    public const string ContentId = "mixer", PresetsId = "eq";
    private const string SonarDevice = "SteelSeries Sonar";

    public static bool IsSonarDevice(string name) => name.Contains(SonarDevice, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Ses tuşları Sonar'ın ana sesini ancak klasik modda ve ses Sonar'ın aygıtına giderken değiştirir.
    /// Öbür durumlarda ses adanın kendi Windows sayfasında kalır.
    /// </summary>
    /// <param name="output">Windows'un varsayılan çıkışı.</param>
    public static bool OwnsVolume(SonarState state, string? output) =>
        state.Mode == SonarMode.Classic && Master(state.Channels) is not null && output is not null && IsSonarDevice(output);

    public const string StreamerNote = "Yayıncı modu desteklenmiyor";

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
                state.Mode == SonarMode.Streamer ? StreamerNote : "Sonar'ın modu tanınmadı.", icon, PanelOnly: true);
        }

        var sliders = state.Channels.Select(c => new IslandSlider(c.Id, Label(c.Id), c.Volume,
            new IslandAction(MutePrefix + c.Id, $"{Label(c.Id)} sustur", new IslandIcon(c.Muted ? MuteGlyph : SoundGlyph), c.Muted))).ToList();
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
            ? new IslandContent(NoticeId, LevelText(master), "Sonar ana ses", VolumeContent.LevelIcon(master.Volume, master.Muted), master.Muted ? 0 : master.Volume)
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
        channel.Muted ? "Sessiz" : string.Create(CultureInfo.InvariantCulture, $"%{Percent(channel)}");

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
        return presets.Count == 0 ? null : new IslandContent(PresetsId, "EQ", "Müzik kanalı", new IslandIcon("\uE9D9"), PanelOnly: true,
            Layout: IslandLayout.Choices, Actions: presets.Select(p => new IslandAction(PresetPrefix + p.Id, ShortName(p.Name),
                Selected: p.Id == state.SelectedPreset?.Id)).ToArray());
    }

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
            && a.Channels.SequenceEqual(b.Channels) && a.Presets.SequenceEqual(b.Presets);

    private static string Label(string channel) => channel switch
    {
        SonarJson.MasterId => "Ana",
        "game" => "Oyun",
        "chatRender" => "Sohbet",
        "media" => "Medya",
        "aux" => "Aux",
        "chatCapture" => "Mikrofon",
        _ => channel,
    };

    /// <summary>"Music: Rock" yerine "Rock": butonlar dar.</summary>
    private static string ShortName(string name) =>
        name.IndexOf(": ", StringComparison.Ordinal) is > 0 and var i && i + 2 < name.Length ? name[(i + 2)..] : name;

    private static string Format(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
