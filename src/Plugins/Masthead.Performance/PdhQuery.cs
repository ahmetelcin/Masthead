using System.Runtime.InteropServices;

namespace Masthead.Performance;

/// <summary>Windows başarım sayaçları. Bilgisayarda olmayan sayaç sessizce boş kalır.</summary>
internal sealed partial class PdhQuery : IDisposable
{
    private const uint Double = 0x200, NoCap = 0x8000, MoreData = 0x800007D2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Item
    {
        public nint Name;
        public uint Status;
        public double Value;
    }

    private readonly nint _query;

    [LibraryImport("pdh.dll")]
    private static partial uint PdhOpenQueryW(nint source, nint user, out nint query);

    [LibraryImport("pdh.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCollectQueryData(nint query);

    [LibraryImport("pdh.dll")]
    private static unsafe partial uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref int size, out int count, byte* items);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCloseQuery(nint query);

    public PdhQuery() => _ = PdhOpenQueryW(0, 0, out _query);

    /// <param name="path">Sayacın İngilizce yolu; Windows'un dilinden bağımsızdır.</param>
    /// <returns>Sayaç yoksa 0.</returns>
    public nint Add(string path) => PdhAddEnglishCounterW(_query, path, 0, out nint counter) == 0 ? counter : 0;

    /// <summary>Hız sayaçları iki toplama arasını ölçer; ilkinden sonra değerleri yoktur.</summary>
    public void Collect() => _ = PdhCollectQueryData(_query);

    public unsafe List<(string Name, double Value)> Read(nint counter)
    {
        var values = new List<(string, double)>();
        int size = 0;
        if (counter == 0 || PdhGetFormattedCounterArrayW(counter, Double | NoCap, ref size, out _, null) != MoreData)
            return values;
        var buffer = new byte[size];
        fixed (byte* p = buffer)
        {
            if (PdhGetFormattedCounterArrayW(counter, Double | NoCap, ref size, out int count, p) != 0)
                return values;
            foreach (var item in new ReadOnlySpan<Item>(p, count))
            {
                if (item.Status <= 1 && double.IsFinite(item.Value)) // Geçerli veya yeni veri
                    values.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value));
            }
        }
        return values;
    }

    public void Dispose() => _ = PdhCloseQuery(_query);
}
