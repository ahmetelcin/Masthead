using System.Globalization;
using System.Text;
using System.Text.Json;
using Masthead.Core.Content;

namespace Masthead.ClaudeCode;

/// <summary>
/// Metnin adada kesilmeden okunup okunmayacağı. Ada sığmayanı sessizce "…" ile keser; izin düğmesi yalnızca
/// tamamı görünen komut için çıkar. Genişlikler bilerek büyük tahmin edilir.
/// </summary>
public static class Readable
{
    /// <summary><c>ContentRules.MaxText</c> ile aynı.</summary>
    public const int MaxLength = 300;

    /// <summary>Küçük adanın ikinci menüsünde 4 satır, büyük menünün dar sütununda 7 satır görünür (paylı).</summary>
    public static bool Fits(string text) => text.Length <= MaxLength && Lines(text, 280) <= 4 && Lines(text, 196) <= 7;

    private static double Width(Rune c) => c.Value switch
    {
        ' ' or 'i' or 'l' or 'j' or 'f' or 't' or 'r' or 'I' or '.' or ',' or '\'' or ':' or ';' or '|' or '!' or '(' or ')' or '[' or ']' => 4.8,
        'W' or 'M' or '@' or '%' => 12,
        'm' or 'w' => 10.8,
        >= 'A' and <= 'Z' or '#' or '$' or '&' or '+' or '<' or '=' or '>' or '~' => 9,
        < 128 => 7.2,
        'ç' or 'ğ' or 'ı' or 'ö' or 'ş' or 'ü' => 7.2,
        _ => 14,
    };

    private static int Lines(string text, double width)
    {
        int lines = 1;
        double used = 0;
        foreach (string word in text.Split(' '))
        {
            double size = 0;
            foreach (var rune in word.EnumerateRunes())
                size += Width(rune);
            if (used > 0 && used + size > width)
            {
                lines++;
                used = 0;
            }
            // Satırdan uzun sözcük bölünür.
            while (size > width)
            {
                lines++;
                size -= width - 14;
            }
            used += size + Width(new Rune(' '));
        }
        return lines;
    }

    /// <summary>Metinde görünmeyen veya yazının yönünü değiştiren karakter yok mu? Satır sonu ve sekme sayılmaz.</summary>
    public static bool Clean(string text)
    {
        var rest = text.AsSpan();
        while (rest.Length > 0)
        {
            if (Rune.DecodeFromUtf16(rest, out var rune, out int used) != System.Buffers.OperationStatus.Done)
                return false;
            rest = rest[used..];
            if (rune.Value is '\n' or '\r' or '\t' or ' ')
                continue;
            // ⏎ satır sonunu göstermek için kullanılır; komutta kendisi varsa karışır.
            if (rune.Value is 0x23CE or 0x115F or 0x1160 or 0x2800 or 0x3164 or 0xFFA0 or 0x034F or (>= 0xFE00 and <= 0xFE0F) or (>= 0xE0100 and <= 0xE01EF))
                return false;
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
                or UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                return false;
        }
        return true;
    }

    /// <summary>Satır sonları görünür işaretle yazılır: ada onları boşluk yapar, iki komut tek komut sanılır.</summary>
    public static string OneLine(string text) => text.ReplaceLineEndings(" ⏎ ").Replace('\t', ' ').Trim();

    /// <summary>İzin verilirse ne çalışacağı. Komutun açıklaması (Claude'un kendi sözü) gösterilmez, çalışmayı değiştiren her alan gösterilir.</summary>
    /// <returns><c>Complete</c> değilse metin izin vermeye yetmez. <c>Whole</c>: satır sonlarıyla tamamı; gizli karakter taşıyorsa veya kaydırılan yazıya da sığmıyorsa <c>null</c>.</returns>
    public static (string Text, bool Complete, string? Whole) Tool(string tool, JsonElement input)
    {
        bool clean = Clean(tool);
        List<(string Name, string Value)> fields = [];
        if (input.ValueKind == JsonValueKind.Object)
        {
            bool shell = tool is "Bash" or "PowerShell";
            foreach (var property in input.EnumerateObject())
            {
                if (shell && property.Name is "description" or "timeout")
                    continue;
                string value = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()! : property.Value.GetRawText();
                clean &= Clean(property.Name) && Clean(value);
                fields.Add((property.Name, value));
            }
        }
        string details = fields is [var only] ? only.Value : string.Join("; ", fields.Select(f => $"{f.Name}: {f.Value}"));
        string text = OneLine($"{tool}: {details}");
        clean &= fields.Count > 0;
        return (text, clean && Fits(text), clean && details.Length <= ContentRules.MaxLongText ? details : null);
    }
}
