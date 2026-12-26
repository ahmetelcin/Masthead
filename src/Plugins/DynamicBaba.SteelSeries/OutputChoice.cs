namespace DynamicBaba.SteelSeries;

/// <param name="Kind">Windows'un aygıt türü (<c>EndpointFormFactor</c>).</param>
public sealed record AudioOutput(string Id, string Name, int Kind);

/// <summary>GG kapanınca ses sahipsiz bir sanal aygıtta kaldıysa hangi gerçek aygıta geçeceği.</summary>
public static class OutputChoice
{
    private const string FxSound = "FxSound";
    private const int Speakers = 1, Headphones = 3, Headset = 5;

    /// <param name="outputs">Şu an bağlı çıkışlar.</param>
    /// <param name="current">Windows'un varsayılan çıkışı.</param>
    /// <param name="last">Sonar'ın sesi en son gönderdiği gerçek aygıt.</param>
    /// <param name="fxSoundRuns">FxSound çalışıyorsa onun aygıtı bilerek seçilmiştir.</param>
    /// <returns>Çıkışa dokunulmayacaksa <c>null</c>.</returns>
    public static AudioOutput? Pick(IReadOnlyList<AudioOutput> outputs, string? current, string? last, bool fxSoundRuns)
    {
        if (outputs.FirstOrDefault(o => o.Id == current) is not { } now || !(IsSonar(now) || IsFxSound(now) && !fxSoundRuns))
            return null;
        var real = outputs.Where(o => !IsSonar(o) && !IsFxSound(o) && !Has(o, "Virtual")).ToArray();
        return real.FirstOrDefault(o => o.Id == last) ?? real.OrderBy(Rank).FirstOrDefault();
    }

    /// <summary>Kulaklık, sonra hoparlör; hoparlörü olmayabilen monitörler en sonda.</summary>
    private static int Rank(AudioOutput output) => output.Kind switch
    {
        Headphones or Headset => 0,
        Speakers => 1,
        _ => 2,
    };

    private static bool IsSonar(AudioOutput output) => SonarContent.IsSonarDevice(output.Name);

    private static bool IsFxSound(AudioOutput output) => Has(output, FxSound);

    private static bool Has(AudioOutput output, string text) => output.Name.Contains(text, StringComparison.OrdinalIgnoreCase);
}
