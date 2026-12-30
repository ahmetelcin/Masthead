using System.Buffers.Binary;
using System.IO.Compression;

namespace Masthead.ClaudeCode;

/// <summary>Eklentinin kendi küçük piksel karakteri: Claude'un kiremit renginde, gözleri olan bir konuşma balonu. Soru sorarken gözlerinin yerinde soru işareti vardır.</summary>
public static class Mascot
{
    private const int Side = 16, Scale = 4;

    private static readonly string[] Body =
    [
        "................",
        "...bbbbbbbbbb...",
        "..bbbbbbbbbbbb..",
        ".bbbbbbbbbbbbbb.",
        ".bbbbbbbbbbbbbb.",
        ".bbbkkbbbbkkbbb.",
        ".bbbkkbbbbkkbbb.",
        ".bbbkkbbbbkkbbb.",
        ".bbbbbbbbbbbbbb.",
        ".bbbbbbbbbbbbbb.",
        "..dddddddddddd..",
        "...dddddddddd...",
        "...ddd..........",
        "...dd...........",
        "...d............",
        "................",
    ];

    private static readonly string[] Question =
    [
        "................",
        "...bbbbbbbbbb...",
        "..bbbkkkkkkbbb..",
        ".bbbbkkkkkkbbbb.",
        ".bbbbbbbbkkbbbb.",
        ".bbbbbbkkkkbbbb.",
        ".bbbbbbkkbbbbbb.",
        ".bbbbbbbbbbbbbb.",
        ".bbbbbbkkbbbbbb.",
        ".bbbbbbkkbbbbbb.",
        "..dddddddddddd..",
        "...dddddddddd...",
        "...ddd..........",
        "...dd...........",
        "...d............",
        "................",
    ];

    private static readonly byte[] Idle = Draw(false), Asking = Draw(true);

    public static byte[] Png(bool asking) => asking ? Asking : Idle;

    private static (byte R, byte G, byte B, byte A) Color(char c) => c switch
    {
        'b' => (0xE0, 0x7A, 0x5A, 255),
        'd' => (0xC2, 0x5F, 0x42, 255),
        'k' => (0x2B, 0x16, 0x10, 255),
        _ => default,
    };

    private static byte[] Draw(bool asking)
    {
        const int size = Side * Scale;
        var raw = new byte[size * (size * 4 + 1)];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int px = x / Scale, py = y / Scale;
                var (r, g, b, a) = Color((asking ? Question : Body)[py][px]);
                // Her satırın başındaki 0 baytı "süzgeç yok" demektir.
                int at = y * (size * 4 + 1) + 1 + x * 4;
                (raw[at], raw[at + 1], raw[at + 2], raw[at + 3]) = (r, g, b, a);
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, size);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), size);
        (header[8], header[9]) = (8, 6);
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
            zlib.Write(raw);

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(png, "IHDR"u8, header);
        Chunk(png, "IDAT"u8, packed.ToArray());
        Chunk(png, "IEND"u8, []);
        return png.ToArray();
    }

    private static void Chunk(Stream png, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        png.Write(type);
        png.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~Crc(Crc(uint.MaxValue, type), data));
        png.Write(number);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
        {
            crc ^= value;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
        return crc;
    }
}
