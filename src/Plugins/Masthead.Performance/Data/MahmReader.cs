using System.Buffers.Binary;
using System.Text;

namespace Masthead.Performance;

/// <param name="Value">"Veri yok" ise <c>null</c>.</param>
/// <param name="Gpu">Ekran kartının veya işlemci çekirdeğinin sırası; toplam değerlerde <see cref="uint.MaxValue"/>.</param>
/// <param name="Source">Afterburner'ın kaynak kimliği; adların aksine dile göre değişmez.</param>
public sealed record MahmEntry(string Unit, float? Value, uint Gpu, uint Source);

/// <param name="Time">Afterburner'ın son yazdığı an (Unix saniyesi).</param>
public sealed record MahmSnapshot(IReadOnlyList<MahmEntry> Entries, IReadOnlyList<string> Gpus, uint Time)
{
    /// <summary>En uzun yoklama aralığı 60 saniyedir; daha eskisi yazan programın kalmadığını gösterir.</summary>
    public bool IsStale(DateTimeOffset now) => now.ToUnixTimeSeconds() - Time > 90;
}

/// <summary>
/// <c>MAHMSharedMemory</c> içeriğinin kopyasını okur (sürüm 2.0 ve sonrası). Başlıktaki boy ve sayılara güvenilmez:
/// verinin dışına hiç çıkılmaz.
/// </summary>
public static class MahmReader
{
    /// <summary>'MAHM'. Afterburner kapanırken 0xDEAD yazar.</summary>
    public const uint Signature = 0x4D41484D;
    public const int MaxBytes = 1 << 20;

    private const uint Version2 = 0x00020000;
    private const int Header = 32, Text = 260, Entry = 1324, GpuName = 2 * Text, GpuEntry = GpuName + Text;
    private const int MaxSize = 1 << 16, MaxGpus = 16;

    /// <returns>Tanınmayan veya kapanmış bellek için <c>null</c>.</returns>
    public static MahmSnapshot? Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < Header || Number(data, 0) != Signature || Number(data, 4) < Version2)
            return null;
        uint headerSize = Number(data, 8), count = Number(data, 12), entrySize = Number(data, 16);
        if (headerSize < Header || headerSize > data.Length || entrySize is < Entry or > MaxSize)
            return null;

        var entries = new List<MahmEntry>();
        for (uint i = 0; i < count; i++)
        {
            long at = headerSize + (long)i * entrySize;
            if (at + Entry > data.Length)
                break;
            var entry = data.Slice((int)at, Entry);
            float value = BinaryPrimitives.ReadSingleLittleEndian(entry[(5 * Text)..]);
            entries.Add(new(Read(entry.Slice(Text, Text)),
                float.IsFinite(value) && value is >= 0 and < 1e30f ? value : null,
                Number(entry, 1316), Number(entry, 1320)));
        }

        var gpus = new List<string>();
        uint gpuCount = Number(data, 24), gpuSize = Number(data, 28);
        // Sayı bozuksa ekran kartı listesinin yeri de bilinemez.
        if (gpuSize is >= GpuEntry and <= MaxSize && count <= MaxSize)
        {
            for (int i = 0; i < Math.Min(gpuCount, MaxGpus); i++)
            {
                long at = headerSize + (long)count * entrySize + (long)i * gpuSize;
                if (at + GpuEntry > data.Length)
                    break;
                gpus.Add(Read(data.Slice((int)at + GpuName, Text)));
            }
        }
        return new(entries, gpus, Number(data, 20));
    }

    private static uint Number(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data[at..]);

    private static string Read(ReadOnlySpan<byte> text)
    {
        int end = text.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? text : text[..end]);
    }
}
