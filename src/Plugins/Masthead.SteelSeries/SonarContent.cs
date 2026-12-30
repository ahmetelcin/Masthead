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
    public const string EqChannelsId = "eq-channels", MixesId = "mixes", EqChannelPrefix = "eqch:", EqMoreId = "eqmore", MixPrefix = "mix:";
    private const string ModuleId = "sonar";
    private const string StreamPrefix = "stream:", StreamMutePrefix = "smute:", SharePrefix = "share:", MonitorId = "monitor";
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
    public static IslandContent Build(SonarState state, bool ownsVolume = false, SonarView? view = null)
    {
        view ??= new SonarView();
        var icon = new IslandIcon("\uE9E9");
        if (state.Mode == SonarMode.Streamer && view.Streamer && state.Mixes is { } mixes)
        {
            return new IslandContent(ContentId, "Sonar", MixName(view.Mix), icon, PanelOnly: true,
                Sliders: [.. mixes.Of(view.Mix).Select(c => Slider(c, $"{StreamPrefix}{view.Mix}:{c.Id}", $"{StreamMutePrefix}{view.Mix}:{c.Id}"))]);
        }
        if (state.Mode != SonarMode.Classic)
        {
            return new IslandContent(ContentId, "Sonar",
                state.Mode == SonarMode.Streamer ? StreamerNote : Texts.Get("modeUnknown"), icon, PanelOnly: true);
        }

        var sliders = state.Channels.Select(c => Slider(c, c.Id, MutePrefix + c.Id)).ToList();
        if (view.ChatMix && state.ChatMix is { } balance)
            sliders.Add(new IslandSlider(ChatMixId, "ChatMix", (balance + 1) / 2));

        return new IslandContent(ContentId, "Sonar", Icon: icon, Sliders: sliders, PanelOnly: true,
            Facts: ownsVolume && Master(state.Channels) is { } master
                ? [new(ClosedSlot.Volume, LevelText(master), VolumeContent.LevelIcon(master.Volume, master.Muted))] : null,
            Replaces: ownsVolume ? VolumeContent.Page : null);
    }

    private static IslandSlider Slider(SonarChannel c, string id, string mute) => new(id, Label(c.Id), c.Volume,
        new IslandAction(mute, Texts.Format("mute", ("name", Label(c.Id))), new IslandIcon(c.Muted ? MuteGlyph : SoundGlyph), c.Muted));

    private static string MixName(string mix) => mix == StreamMix.Stream ? Texts.Get("mix.stream") : Texts.Get("mix.personal");

    /// <summary>Mikserin ikinci menüsü: karışım seçimi, yayını dinleme ve seçili karışıma giden kanallar.</summary>
    /// <returns>Yayıncı modunda değilse <c>null</c>.</returns>
    public static IslandContent? BuildMixes(SonarState state, SonarView view)
    {
        if (state.Mode != SonarMode.Streamer || !view.Streamer || state.Mixes is not { } mixes)
            return null;
        var actions = new List<IslandAction>
        {
            new(MixPrefix + StreamMix.Personal, MixName(StreamMix.Personal), Selected: view.Mix == StreamMix.Personal),
            new(MixPrefix + StreamMix.Stream, MixName(StreamMix.Stream), Selected: view.Mix == StreamMix.Stream),
        };
        if (mixes.Monitoring is { } on)
            actions.Add(new(MonitorId, Texts.Get("mix.monitor"), Selected: on));
        if (view.MixChannels && mixes.Shared is { } shared)
        {
            actions.AddRange(mixes.Of(view.Mix).Where(c => shared.ContainsKey($"{view.Mix}/{c.Id}")).Select(c =>
                new IslandAction(SharePrefix + c.Id, Texts.Format("mix.share", ("name", Label(c.Id))), Selected: shared[$"{view.Mix}/{c.Id}"])));
        }
        return new IslandContent(MixesId, Texts.Get("mix.title"), PanelOnly: true, Layout: IslandLayout.Detail,
            CompanionOf: new ContentKey(ModuleId, ContentId), Actions: actions);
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
    public static IslandContent? BuildPresets(SonarState state, SonarView? view = null)
    {
        view ??= new SonarView();
        if (state.Mode != SonarMode.Classic || EqChannel(state, view) is not { } channel)
            return null;
        var all = state.PresetsOf(channel);
        var presets = all.Skip(view.EqPage % Pages(all.Count) * MaxPresets).Take(MaxPresets).ToList();
        // Seçili ayar listede yoksa da görünmeli; yoksa hiçbiri seçili değilmiş gibi durur.
        var selected = state.SelectedOf(channel);
        if (selected is not null && all.All(p => p.Id != selected.Id))
        {
            if (presets.Count == MaxPresets)
                presets.RemoveAt(presets.Count - 1);
            presets.Insert(0, selected);
        }
        return new IslandContent(PresetsId, "EQ", Texts.Get($"presets.{channel}"), new IslandIcon("\uE9D9"), PanelOnly: true,
            Layout: IslandLayout.Choices, Actions: presets.Select(p => new IslandAction(PresetPrefix + p.Id, ShortName(p.Name),
                Selected: p.Id == selected?.Id)).ToArray());
    }

    /// <summary>EQ sayfasının ikinci menüsü: kanal seçimi.</summary>
    /// <returns>Seçilecek başka kanal veya sayfa yoksa <c>null</c>.</returns>
    public static IslandContent? BuildEqChannels(SonarState state, SonarView view)
    {
        if (state.Mode != SonarMode.Classic || EqChannel(state, view) is not { } shown)
            return null;
        var actions = view.EqChannels().Where(c => HasPresets(state, c))
            .Select(c => new IslandAction(EqChannelPrefix + c, Label(c), Selected: c == shown)).ToList();
        bool more = Pages(state.PresetsOf(shown).Count) > 1;
        if (actions.Count < 2 && !more)
            return null;
        if (more)
            actions.Add(new(EqMoreId, Texts.Get("eq.more"), new("\uE712")));
        return new IslandContent(EqChannelsId, Texts.Get("eq.channel"), PanelOnly: true, Layout: IslandLayout.Detail,
            CompanionOf: new ContentKey(ModuleId, PresetsId), Actions: actions);
    }

    /// <summary>Seçilen kanal kapalı veya boşsa açık olan ilki.</summary>
    private static string? EqChannel(SonarState state, SonarView view)
    {
        var channels = view.EqChannels().Where(c => HasPresets(state, c)).ToArray();
        return channels.Contains(view.EqChannel) ? view.EqChannel : channels.FirstOrDefault();
    }

    private static bool HasPresets(SonarState state, string channel) => state.PresetsOf(channel).Count > 0 || state.SelectedOf(channel) is not null;

    private static int Pages(int presets) => Math.Max(1, (presets + MaxPresets - 1) / MaxPresets);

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

    /// <summary>Kipe uyan kaydırıcı isteği.</summary>
    /// <returns>Kaydırıcı bu kipin değilse <c>null</c>.</returns>
    public static string? Request(SonarState state, string sliderId, double value) => state.Mode switch
    {
        SonarMode.Classic => SliderRequest(sliderId, value),
        SonarMode.Streamer when Find(state, sliderId, StreamPrefix) is var (mix, channel) =>
            $"volumeSettings/streamer/{mix}/{Route(channel.Id)}/volume/{Format(value)}",
        _ => null,
    };

    public static string? ActionRequest(string actionId, SonarState state, SonarView? view = null)
    {
        view ??= new SonarView();
        if (state.Mode == SonarMode.Streamer)
        {
            if (state.Mixes is not { } mixes)
                return null;
            if (actionId == MonitorId)
                return mixes.Monitoring is { } on ? $"streamRedirections/isStreamMonitoringEnabled/{Bool(!on)}" : null;
            if (Find(state, actionId, StreamMutePrefix) is var (mix, muted))
                return $"volumeSettings/streamer/{mix}/{Route(muted.Id)}/isMuted/{Bool(!muted.Muted)}";
            return Share(state, actionId, view) is { } key && mixes.Shared![key] is var shared
                ? $"streamRedirections/{view.Mix}/redirections/{actionId[SharePrefix.Length..]}/isEnabled/{Bool(!shared)}" : null;
        }
        if (state.Mode != SonarMode.Classic)
            return null;
        if (actionId.StartsWith(PresetPrefix, StringComparison.Ordinal))
            return $"configs/{Uri.EscapeDataString(actionId[PresetPrefix.Length..])}/select";
        if (actionId.StartsWith(MutePrefix, StringComparison.Ordinal)
            && state.Channels.FirstOrDefault(c => c.Id == actionId[MutePrefix.Length..]) is { } channel)
            return $"volumeSettings/classic/{channel.Id}/Mute/{Bool(!channel.Muted)}";
        return null;
    }

    /// <summary>"önek:karışım:kanal" kimliğini yalnızca durumda gerçekten varsa çözer.</summary>
    private static (string Mix, SonarChannel Channel)? Find(SonarState state, string id, string prefix)
    {
        if (state.Mixes is not { } mixes || !id.StartsWith(prefix, StringComparison.Ordinal)
            || id[prefix.Length..].Split(':') is not [var mix, var channel] || !StreamMix.IsMix(mix))
            return null;
        return mixes.Of(mix).FirstOrDefault(c => c.Id == channel) is { } found ? (mix, found) : null;
    }

    private static string? Share(SonarState state, string actionId, SonarView view) =>
        actionId.StartsWith(SharePrefix, StringComparison.Ordinal) && $"{view.Mix}/{actionId[SharePrefix.Length..]}" is var key
            && state.Mixes?.Shared?.ContainsKey(key) == true ? key : null;

    /// <summary>Yayıncı adreslerinde ana ses büyük harfle yazılır.</summary>
    private static string Route(string channel) => channel == SonarJson.MasterId ? "Master" : channel;

    private static string Bool(bool value) => value ? "true" : "false";

    public static SonarState WithSlider(SonarState state, string sliderId, double value)
    {
        if (Find(state, sliderId, StreamPrefix) is var (mix, channel))
            return WithMix(state, mix, channel with { Volume = value });
        return sliderId == ChatMixId
            ? state with { ChatMix = value * 2 - 1 }
            : state with { Channels = state.Channels.Select(c => c.Id == sliderId ? c with { Volume = value } : c).ToArray() };
    }

    public static SonarState WithAction(SonarState state, string actionId, SonarView? view = null)
    {
        view ??= new SonarView();
        if (state.Mixes is { } mixes)
        {
            if (actionId == MonitorId)
                return state with { Mixes = mixes with { Monitoring = !mixes.Monitoring } };
            if (Find(state, actionId, StreamMutePrefix) is var (mix, channel))
                return WithMix(state, mix, channel with { Muted = !channel.Muted });
            if (Share(state, actionId, view) is { } key)
            {
                var shared = mixes.Shared!.ToDictionary();
                shared[key] = !shared[key];
                return state with { Mixes = mixes with { Shared = shared } };
            }
        }
        if (actionId.StartsWith(PresetPrefix, StringComparison.Ordinal))
        {
            string id = actionId[PresetPrefix.Length..];
            if (state.Presets.FirstOrDefault(p => p.Id == id) is { } media)
                return state with { SelectedPreset = media };
            foreach (var (other, presets) in state.OtherPresets)
            {
                if (presets.FirstOrDefault(p => p.Id == id) is { } preset)
                    return state with { OtherSelected = new Dictionary<string, SonarPreset>(state.OtherSelected) { [other] = preset } };
            }
            return state;
        }
        return state with { Channels = state.Channels.Select(c => MutePrefix + c.Id == actionId ? c with { Muted = !c.Muted } : c).ToArray() };
    }

    private static SonarState WithMix(SonarState state, string mix, SonarChannel changed)
    {
        var mixes = state.Mixes!;
        SonarChannel[] channels = [.. mixes.Of(mix).Select(c => c.Id == changed.Id ? changed : c)];
        return state with { Mixes = mix == StreamMix.Stream ? mixes with { Stream = channels } : mixes with { Personal = channels } };
    }

    public static bool IsSame(SonarState? a, SonarState? b) => a is null || b is null
        ? a is null && b is null
        : a.Mode == b.Mode && a.ChatMix == b.ChatMix && a.SelectedPreset == b.SelectedPreset
            && a.Channels.SequenceEqual(b.Channels) && a.Presets.SequenceEqual(b.Presets) && a.Devices.SequenceEqual(b.Devices)
            && a.Routes.Count == b.Routes.Count && a.Routes.All(r => b.Routes.GetValueOrDefault(r.Key) == r.Value)
            && a.OtherSelected.Count == b.OtherSelected.Count && a.OtherSelected.All(s => b.OtherSelected.GetValueOrDefault(s.Key) == s.Value)
            && a.OtherPresets.Count == b.OtherPresets.Count && a.OtherPresets.All(p => b.OtherPresets.GetValueOrDefault(p.Key) is { } other && p.Value.SequenceEqual(other))
            && (a.Mixes is null ? b.Mixes is null : b.Mixes is not null && a.Mixes.SameAs(b.Mixes));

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
