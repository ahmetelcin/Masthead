namespace DynamicBaba.Core.Shelf;

/// <param name="Size">Bayt; klasörde <c>null</c>.</param>
/// <param name="Icon">Küçük resim veya dosya türünün simgesi (PNG).</param>
public sealed record ShelfFile(string Path, long? Size, byte[]? Icon = null)
{
    public int Id { get; init; }

    /// <summary>Sürücünün kökünde ad boştur; o zaman yol kullanılır.</summary>
    public string Name { get; } = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(Path)) is { Length: > 0 } name ? name : Path;
}

/// <summary>Adaya bırakılan dosyaların yerleri. Dosyaların kendisine dokunmaz; en yeni en üsttedir.</summary>
public sealed class FileShelf
{
    public const int Max = 20;

    private readonly List<ShelfFile> _files = [];
    private int _nextId = 1;

    public IReadOnlyList<ShelfFile> Files => _files;

    /// <summary>Son bırakışta yer kalmadığı için listeye giremeyen veya listeden düşenler.</summary>
    public int LeftOut { get; private set; }

    public void Add(IEnumerable<ShelfFile> files)
    {
        var added = files.DistinctBy(f => f.Path, StringComparer.OrdinalIgnoreCase).Select(f => f with { Id = _nextId++ }).ToArray();
        _files.RemoveAll(f => added.Any(a => a.Path.Equals(f.Path, StringComparison.OrdinalIgnoreCase)));
        _files.InsertRange(0, added);
        LeftOut = Math.Max(0, _files.Count - Max);
        if (LeftOut > 0)
            _files.RemoveRange(Max, LeftOut);
    }

    public ShelfFile? Find(int? id) => _files.Find(f => f.Id == id);

    public void Remove(int id) => _files.RemoveAll(f => f.Id == id);

    public void Clear()
    {
        _files.Clear();
        LeftOut = 0;
    }

    /// <summary>Silinen veya başka yere taşınan dosya rafta kalmaz.</summary>
    public void Keep(Predicate<ShelfFile> exists)
    {
        _files.RemoveAll(f => !exists(f));
        LeftOut = 0;
    }
}
