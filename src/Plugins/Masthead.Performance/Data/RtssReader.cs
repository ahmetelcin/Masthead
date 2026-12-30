using System.Buffers.Binary;
using System.Text;

namespace Masthead.Performance;

/// <summary>
/// RivaTuner'ın <c>RTSSSharedMemoryV2</c> belleğinden bir sürecin program adını (sürüm 2.0 ve sonrası) ve kare sürelerini bulur.
/// Bellek megabaytlarca olduğu için kopyalanmaz, gereken parçalar istenir. Başlıktaki boy ve sayılara güvenilmez:
/// verinin dışına hiç çıkılmaz.
/// </summary>
public static class RtssReader
{
    /// <summary>'RTSS'. RivaTuner kapanırken 0xDEAD yazar.</summary>
    public const uint Signature = 0x52545353;

    private const uint Version2 = 0x00020000;
    // Uygulama girişi: süreç kimliği, MAX_PATH'lik ad, bayraklar, ölçümün başı ve sonu (GetTickCount), kare sayısı.
    private const int Header = 20, NameAt = 4, NameLength = 260, Time1At = 272, FramesAt = 276, Entry = 280;
    // 2.5'ten beri her karenin süresi (mikrosaniye), halka biçiminde; konum bir sonra yazılacak yerdir.
    private const uint Version25 = 0x00020005;
    private const int TimesAt = 924, Times = 1024, PositionAt = TimesAt + Times * 4, TimesEnd = PositionAt + 4;
    private const int MaxEntrySize = 1 << 20, MaxEntries = 1024, MaxName = 60;
    private const int Recent = 5000, Ahead = 2000;

    /// <param name="read">Verilen konumdan tamponu dolduracak kadar okur; yalnızca <paramref name="capacity"/> içinden istenir.</param>
    /// <param name="tick">Şimdiki <c>GetTickCount</c>.</param>
    /// <returns>Süreç son saniyelerde kare çizmediyse veya bellek tanınmıyorsa <c>null</c>.</returns>
    public static string? Program(Action<long, byte[]> read, long capacity, uint processId, uint tick) =>
        Find(read, capacity, processId, tick) is { } found ? FileName(found.Entry.AsSpan(NameAt, NameLength)) : null;

    /// <summary>Son karelerin süreleri (ms), eskiden yeniye.</summary>
    /// <returns>Süreç kare çizmiyorsa veya RivaTuner bunları vermeyecek kadar eskiyse boş.</returns>
    public static float[] FrameTimes(Action<long, byte[]> read, long capacity, uint processId, uint tick, int count)
    {
        if (Find(read, capacity, processId, tick) is not { } found || found.Version < Version25 || found.Size < TimesEnd || found.At + TimesEnd > capacity)
            return [];
        var data = new byte[TimesEnd - TimesAt];
        read(found.At + TimesAt, data);
        uint position = Number(data, PositionAt - TimesAt);
        var times = new List<float>(count);
        for (uint i = (uint)Math.Min(count, Times); i > 0; i--)
        {
            // Oyun yeni açıldıysa halkanın geri kalanı sıfırdır.
            if (Number(data, (int)(unchecked(position - i) % Times) * 4) is > 0 and var time)
                times.Add(time / 1000f);
        }
        return [.. times];
    }

    private static (long At, uint Version, uint Size, byte[] Entry)? Find(Action<long, byte[]> read, long capacity, uint processId, uint tick)
    {
        if (capacity < Header || processId == 0)
            return null;
        var header = new byte[Header];
        read(0, header);
        uint version = Number(header, 4), entrySize = Number(header, 8), offset = Number(header, 12), count = Number(header, 16);
        if (Number(header, 0) != Signature || version < Version2 || entrySize is < Entry or > MaxEntrySize || offset < Header)
            return null;

        var id = new byte[4];
        var entry = new byte[Entry];
        for (uint i = 0; i < Math.Min(count, MaxEntries); i++)
        {
            long at = offset + (long)i * entrySize;
            if (at + Entry > capacity)
                break;
            read(at, id);
            if (Number(id, 0) != processId)
                continue;
            read(at, entry);
            uint time = Number(entry, Time1At);
            if (time == 0 || Number(entry, FramesAt) == 0 || unchecked((int)(tick - time)) is < -Ahead or > Recent)
                continue;
            return (at, version, entrySize, entry);
        }
        return null;
    }

    private static uint Number(byte[] data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at));

    /// <summary>Yol kullanıcı adını taşıyabilir; yalnızca dosya adı alınır.</summary>
    private static string? FileName(ReadOnlySpan<byte> text)
    {
        int end = text.IndexOf((byte)0);
        string path = Encoding.Latin1.GetString(end < 0 ? text : text[..end]);
        string name = path[(path.LastIndexOfAny(['\\', '/']) + 1)..].Trim();
        if (name.Length == 0)
            return null;
        return name.Length > MaxName ? name[..MaxName] : name;
    }
}
