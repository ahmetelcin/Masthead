using System.IO;
using System.Text.Json;

namespace Masthead.Games;

/// <summary>Döngü ve düğmeler ayrı iş parçacıklarındadır; okuyan ve yazan bu nesneyi kilitler.</summary>
public sealed class GameState
{
    /// <summary>Kullanıcının sırasıyla pinlenen oyunlar.</summary>
    public List<string> Pins { get; init; } = [];

    /// <summary>Gün, oyun, dakika. Yalnızca son haftalar tutulur.</summary>
    public Dictionary<DateOnly, Dictionary<string, double>> Played { get; init; } = [];

    /// <summary>Özeti gösterilen son haftanın pazartesisi.</summary>
    public DateOnly? Announced { get; set; }
}

/// <summary>Pinler ve oynama süreleri, eklentinin veri klasöründe; başka yere gönderilmez.</summary>
public sealed class GameStore(string folder)
{
    private readonly string _path = Path.Combine(folder, "games.json");

    /// <returns>Dosya yoksa veya bozuksa boş.</returns>
    public GameState Read()
    {
        try
        {
            if (File.Exists(_path) && JsonSerializer.Deserialize<GameState>(File.ReadAllText(_path)) is { Pins: not null, Played: not null } state
                && state.Played.Values.All(day => day is not null && day.Values.All(m => m is >= 0 and < 1e6)))
                return state;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // Boş başlanır; sonraki kayıtta dosya yenilenir.
        }
        return new();
    }

    /// <returns>Yazılamadıysa <c>false</c>.</returns>
    public bool Write(GameState state)
    {
        string temporary = _path + ".tmp";
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(temporary, JsonSerializer.Serialize(state));
            File.Move(temporary, _path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
