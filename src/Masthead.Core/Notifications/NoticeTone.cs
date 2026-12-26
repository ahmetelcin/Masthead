using Masthead.Core.Languages;

namespace Masthead.Core.Notifications;

public enum NoticeVolume { Low, Medium, High }

/// <summary>Adanın kendi bildirim sesleri. Kimlikler ses dosyasının adıdır ve ayarlara yazılır, değiştirilmemeli.</summary>
public sealed record NoticeTone(string Id)
{
    public string Name => Texts.Get($"tone.{Id}");

    /// <summary>Art arda gelen bildirimler bu süre içinde bir kez çalar.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(2);

    public static IReadOnlyList<NoticeTone> All { get; } =
    [
        new("uclu-pes"), new("uclu-kavis"), new("kapi-tiklat"), new("cift-pop"), new("cam-akor"),
        new("jeton"), new("toplandi"), new("isinlan"), new("kase"), new("ninni"),
    ];

    /// <summary>Kaydın kaçla çarpılacağı.</summary>
    public static double Gain(NoticeVolume volume) => volume switch
    {
        NoticeVolume.Low => 0.25,
        NoticeVolume.High => 1,
        _ => 0.5,
    };

    /// <param name="sinceLast">Son çalıştan beri geçen süre; hiç çalmadıysa <c>null</c>.</param>
    public static bool Rings(IReadOnlyList<NoticeBurst> fresh, TimeSpan? sinceLast) =>
        !(sinceLast < Gap) && fresh.Any(b => b.Latest.Rings);

    /// <summary>16 bitlik WAV kaydının sesini kısar. Başlığa dokunmaz.</summary>
    public static byte[] Scale(ReadOnlySpan<byte> wav, double gain)
    {
        const int header = 44;
        byte[] result = wav.ToArray();
        for (int i = header; i + 1 < result.Length; i += 2)
            BitConverter.TryWriteBytes(result.AsSpan(i), (short)(BitConverter.ToInt16(result, i) * gain));
        return result;
    }
}
