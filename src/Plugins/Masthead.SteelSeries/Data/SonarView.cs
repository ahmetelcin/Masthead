namespace Masthead.SteelSeries;

/// <summary>Sayfaların neyi göstereceği: eklenti ayarları ve kullanıcının o anki seçimleri.</summary>
public sealed record SonarView
{
    public bool VolumePage { get; init; } = true;

    public bool Outputs { get; init; } = true;

    public bool ChatMix { get; init; } = true;

    public bool EqGame { get; init; } = true;

    public bool EqChat { get; init; } = true;

    public bool EqMedia { get; init; } = true;

    public bool EqMic { get; init; } = true;

    public bool Streamer { get; init; } = true;

    public bool MixChannels { get; init; } = true;

    /// <summary>EQ sayfasında gösterilen kanal.</summary>
    public string EqChannel { get; init; } = SonarJson.PresetChannel;

    public int EqPage { get; init; }

    public string Mix { get; init; } = StreamMix.Personal;

    /// <summary>EQ sayfasında gezilebilen kanallar.</summary>
    public IEnumerable<string> EqChannels()
    {
        if (EqMedia)
            yield return SonarJson.PresetChannel;
        if (EqGame)
            yield return "game";
        if (EqChat)
            yield return "chatRender";
        if (EqMic)
            yield return "chatCapture";
    }
}
