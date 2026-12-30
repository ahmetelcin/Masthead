using System.Text.Json;

namespace Masthead.Performance;

/// <summary>Son oyun raporları, eskiden yeniye. Eklenti klasörüne yazılamadığı için veri klasöründe durur.</summary>
public sealed class ReportStore
{
    public const int Limit = 10;
    public const string FileName = "reports.json";
    private const int MaxBytes = 1 << 20;

    private readonly string _folder;
    private readonly List<GameReport> _reports;

    public ReportStore(string folder)
    {
        _folder = folder;
        _reports = Load();
    }

    public IReadOnlyList<GameReport> Reports => _reports;

    public GameReport? Last => _reports.Count > 0 ? _reports[^1] : null;

    /// <summary>Son raporla aynı oyunun ondan önceki raporu; oyunun adı bilinmiyorsa <c>null</c>.</summary>
    public GameReport? Previous => Last?.Game is { } game
        ? _reports.SkipLast(1).LastOrDefault(r => string.Equals(r.Game, game, StringComparison.OrdinalIgnoreCase))
        : null;

    /// <exception cref="IOException">Yazılamadı; rapor yine de bellekte durur.</exception>
    /// <exception cref="UnauthorizedAccessException">Aynı şekilde.</exception>
    public void Add(GameReport report)
    {
        _reports.Add(report);
        if (_reports.Count > Limit)
            _reports.RemoveRange(0, _reports.Count - Limit);
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, FileName), temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_reports));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Olmayan, okunamayan veya bozuk dosya boş sayılır.</summary>
    private List<GameReport> Load()
    {
        try
        {
            var file = new FileInfo(Path.Combine(_folder, FileName));
            if (!file.Exists || file.Length > MaxBytes)
                return [];
            return [.. (JsonSerializer.Deserialize<GameReport?[]>(File.ReadAllText(file.FullName)) ?? [])
                .OfType<GameReport>().Where(r => r.Duration > TimeSpan.Zero && r.AverageFps > 0).TakeLast(Limit)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }
}
