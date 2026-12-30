using System.Globalization;
using System.Text;
using Masthead.Games;

namespace Masthead.Steam;

/// <summary>Valve'ın iç içe <c>"ad" { "ad" "değer" }</c> biçimi.</summary>
public sealed class Vdf
{
    private const int MaxDepth = 32;

    private readonly Dictionary<string, Vdf> _nodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, Vdf> Nodes => _nodes;

    public Vdf? this[string name] => _nodes.GetValueOrDefault(name);

    public string? Value(string name) => _values.GetValueOrDefault(name);

    public long Number(string name) => long.TryParse(Value(name), NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : 0;

    /// <returns>Bozuk metinde okunabilen kadarı.</returns>
    public static Vdf Parse(string text)
    {
        var root = new Vdf();
        var open = new Stack<Vdf>([root]);
        string? name = null;
        for (int i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '"':
                    string word = Word(text, ref i);
                    if (name is null)
                        name = word;
                    else
                        (open.Peek()._values[name], name) = (word, null);
                    break;
                case '{' when name is not null && open.Count < MaxDepth:
                    var node = new Vdf();
                    open.Peek()._nodes[name] = node;
                    open.Push(node);
                    name = null;
                    break;
                case '{':
                    return root;
                case '}' when open.Count > 1:
                    open.Pop();
                    name = null;
                    break;
            }
        }
        return root;
    }

    private static string Word(string text, ref int i)
    {
        var word = new StringBuilder();
        for (i++; i < text.Length && text[i] != '"'; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length)
                i++;
            word.Append(text[i]);
        }
        return word.ToString();
    }
}

/// <summary>Steam'in dosyalarındaki kurulu oyunlar.</summary>
public static class SteamLibrary
{
    // appmanifest'teki StateFlags bitleri.
    private const long UpdateRequired = 2, FullyInstalled = 4;

    // Steam'in oyunlarla birlikte kurduğu, açılmayan araçlar.
    private static readonly string[] Tools = ["Steamworks Common Redistributables", "Steam Linux Runtime", "Proton ", "Dedicated Server"];

    /// <param name="account">Oturum açık hesabın <c>localconfig.vdf</c> dosyası; yoksa <c>null</c>.</param>
    /// <returns>Kurulumu bitmemişse veya oyun değilse <c>null</c>.</returns>
    public static GameInfo? Game(string manifest, Vdf? account)
    {
        if (Vdf.Parse(manifest)["AppState"] is not { } app || app.Value("appid") is not { Length: > 0 and < 16 } id || !id.All(char.IsAsciiDigit)
            || app.Value("name") is not { } name || string.IsNullOrWhiteSpace(name) || Tools.Any(t => name.Contains(t, StringComparison.Ordinal)))
            return null;
        long flags = app.Number("StateFlags");
        if ((flags & FullyInstalled) == 0)
            return null;
        var played = account?[id];
        long last = Math.Max(app.Number("LastPlayed"), played?.Number("LastPlayed") ?? 0);
        return new GameInfo(id, name, last is > 0 and < 253402300800 ? DateTimeOffset.FromUnixTimeSeconds(last) : null,
            Minutes(played, "Playtime"), Minutes(played, "Playtime2wks"), app.Number("SizeOnDisk"), (flags & UpdateRequired) != 0);
    }

    /// <summary><c>localconfig.vdf</c> içinde oyunların bulunduğu bölüm.</summary>
    public static Vdf? Account(string localConfig) => Vdf.Parse(localConfig)["UserLocalConfigStore"]?["Software"]?["Valve"]?["Steam"]?["apps"];

    private static TimeSpan? Minutes(Vdf? played, string name) => played?.Number(name) is > 0 and < 100_000_000 and { } minutes ? TimeSpan.FromMinutes(minutes) : null;
}
