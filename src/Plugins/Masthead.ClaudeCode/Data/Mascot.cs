using System.Buffers.Binary;
using System.IO.Compression;

namespace Masthead.ClaudeCode;

/// <summary>Eklentinin kendi küçük piksel karakteri: başında filiz olan turkuaz bir yaratık.</summary>
public static class Mascot
{
    private const int Side = 16, Scale = 4;

    private static readonly string[] Body =
    [
        "................",
        ".........ll.....",
        "........lll.....",
        ".......sl.......",
        ".......s........",
        "....bbbbbbbb....",
        "...bbbbbbbbbb...",
        "..bbbbbbbbbbbb..",
        "..bbwwbbbbwwbb..",
        "..bbwkbbbbkwbb..",
        "..bbbbbbbbbbbb..",
        "..bbpbbkkbbpbb..",
        "..bbbbbbbbbbbb..",
        "...bbbbbbbbbb...",
        "....dd....dd....",
        "................",
    ];

    /// <summary>Soru sorarken sol üstte duran işaret.</summary>
    private static readonly string[] Question = ["yyy", "..y", ".y.", "...", ".y."];

    private static readonly byte[] Idle = Draw(false), Asking = Draw(true);

    public static byte[] Png(bool asking) => asking ? Asking : Idle;

    private static (byte R, byte G, byte B, byte A) Color(char c) => c switch
    {
        'l' => (0x9B, 0xE3, 0x6D, 255),
        's' => (0x4F, 0x9E, 0x4A, 255),
        'b' => (0x35, 0xC2, 0xC9, 255),
        'd' => (0x1F, 0x7F, 0x8C, 255),
        'w' => (0xFF, 0xFF, 0xFF, 255),
        'k' => (0x10, 0x2A, 0x33, 255),
        'p' => (0xF2, 0x8C, 0xB1, 255),
        'y' => (0xFF, 0xD4, 0x4D, 255),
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
                char c = Body[py][px];
                if (asking && py < Question.Length && px is >= 2 and < 5 && Question[py][px - 2] != '.')
                    c = Question[py][px - 2];
                var (r, g, b, a) = Color(c);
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
