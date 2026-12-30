using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Steam;

/// <summary>Açık oyun sayfası ve bildirimler.</summary>
public static class GameContent
{
    public const string PageId = "game", BreakId = "break", PlayedId = "played";
    private static readonly IslandIcon Glyph = new("\uE7FC"), Download = new("\uE896");

    /// <param name="time">Süre gösterilmeyecekse <c>null</c>.</param>
    public static IslandContent Page(string name, IslandIcon? icon, TimeSpan? time) => new(PageId, name,
        time is { TotalMinutes: >= 1 } t ? Texts.Format("steam.playingFor", ("time", Length(t))) : Texts.Get("steam.playing"), icon ?? Glyph, PanelOnly: true);

    public static IslandContent Finished(SteamFinish finish, string name, IslandIcon? icon) => new(
        string.Create(CultureInfo.InvariantCulture, $"finished-{finish.App}"), name,
        finish.Size is > 0 and { } size ? $"{Texts.Get("steam.finished")} · {SteamManifest.Size(size)}" : Texts.Get("steam.finished"), icon ?? Download);

    public static IslandContent Played(string name, IslandIcon? icon, TimeSpan time) =>
        new(PlayedId, name, Texts.Format("steam.played", ("time", Length(time))), icon ?? Glyph);

    public static IslandContent Break(string name, IslandIcon? icon, TimeSpan time) =>
        new(BreakId, name, Texts.Format("steam.break", ("time", Length(time))), icon ?? Glyph);

    private static string Length(TimeSpan time) => Phrases.HoursAndMinutes((int)time.TotalMinutes);
}
