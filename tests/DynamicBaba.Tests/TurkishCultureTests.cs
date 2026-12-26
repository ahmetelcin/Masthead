using System.Globalization;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Media;
using DynamicBaba.SteelSeries;

namespace DynamicBaba.Tests;

/// <summary>Teknik metinler Türkçe sistemde de aynı kalmalı: "I" ile "ı", "0.5" ile "0,5" karışmamalı.</summary>
public sealed class TurkishCultureTests : IDisposable
{
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public TurkishCultureTests() => CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    [Fact]
    public void Culture_is_really_turkish()
    {
        Assert.Equal("vıd", "VID".ToLower(CultureInfo.CurrentCulture));
        Assert.Equal("0,5", 0.5.ToString(CultureInfo.CurrentCulture));
    }

    [Theory]
    [InlineData("SPOTIFY.EXE")]
    [InlineData("spotify")]
    [InlineData("SPOTIFYAB.SPOTIFYMUSIC_zpdnekdrzrea0!Spotify")]
    public void Spotify_is_recognized(string appId) => Assert.True(SpotifyApp.IsSource(appId));

    [Fact]
    public void Sonar_numbers_use_a_dot()
    {
        Assert.Equal("volumeSettings/classic/media/Volume/0.35", SonarContent.SliderRequest("media", 0.35));
        Assert.Equal("v1/chatMix?balance=-0.50", SonarContent.SliderRequest("chatMix", 0.25));
        Assert.Equal(-0.25, SonarJson.ChatMix("""{"balance":-0.25,"state":"enabled"}"""));
        Assert.Equal(0.35, SonarJson.ClassicVolumes("""{"devices":{"media":{"classic":{"volume":0.35,"muted":false}}}}""")[0].Volume);
    }

    [Fact]
    public void Times_keep_their_format()
    {
        Assert.Equal("1:02:03", IslandTimeline.Format(new TimeSpan(1, 2, 3)));
        Assert.Equal("4:05", IslandTimeline.Format(new TimeSpan(0, 4, 5)));
    }
}
