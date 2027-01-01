using System.IO;
using System.Runtime.InteropServices;
using Masthead.Core.Notifications;

namespace Masthead.App.Platform;

/// <summary>
/// Windows'un bildirim veritabanı; yalnızca okunur. Dinleyicinin değişiklik olayı paketlenmemiş
/// uygulamada çalışmadığı için değişiklik buradan anlaşılır. Biçimi belgelenmemiştir: okunamazsa
/// yalnızca düğmeler ve hızlı fark etme kaybolur.
/// </summary>
internal sealed partial class ToastStore : IDisposable
{
    private const string Library = "winsqlite3.dll";
    private const int ReadOnly = 1, FullMutex = 0x10000, HasRow = 100;

    /// <summary>Modül kapanırken veritabanı, başka thread'deki okumanın altından kapatılmasın.</summary>
    private readonly Lock _gate = new();
    private nint _db;
    private long _version;

    private ToastStore(nint db) => _db = db;

    /// <returns>Açılamıyorsa <c>null</c>.</returns>
    public static ToastStore? Open()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Microsoft\Windows\Notifications\wpndatabase.db");
        int result = sqlite3_open_v2(path, out nint db, ReadOnly | FullMutex, 0);
        var store = new ToastStore(db);
        if (result == 0 && store.Version() is { } version)
        {
            store._version = version;
            return store;
        }
        store.Dispose();
        return null;
    }

    /// <summary>Son sorudan beri veritabanı değişti mi? Diske dokunmadan yanıtlanır.</summary>
    public bool Changed()
    {
        if (Version() is not { } version || version == _version)
            return false;
        _version = version;
        return true;
    }

    /// <returns>Bildirimi gönderen uygulamanın kimliği ve bildirimin tanımı.</returns>
    public (string AppId, string Xml)? Read(uint id) => Query(
        $"SELECT h.PrimaryId, n.Payload FROM Notification n JOIN NotificationHandler h ON h.RecordId = n.HandlerId WHERE n.Id = {id} AND n.Type = 'toast'",
        row => ((string, string)?)(Text(row, 0), Text(row, 1)));

    /// <summary>Son <paramref name="age"/> içinde gelenler, en yenisi başta.</summary>
    public IReadOnlyList<RecentToast> Recent(TimeSpan age)
    {
        var found = new List<RecentToast>();
        long since = (DateTimeOffset.UtcNow - age).ToFileTime();
        _ = Query($"SELECT Id, ArrivalTime, Payload FROM Notification WHERE Type = 'toast' AND ArrivalTime > {since} ORDER BY ArrivalTime DESC", row =>
        {
            do
            {
                found.Add(new RecentToast((uint)sqlite3_column_int64(row, 0), DateTimeOffset.FromFileTime(sqlite3_column_int64(row, 1)),
                    ToastXml.Parse(Text(row, 2)).Scenario));
            }
            while (sqlite3_step(row) == HasRow);
            return true;
        });
        return found;
    }

    private long? Version() => Query("PRAGMA data_version", row => (long?)sqlite3_column_int64(row, 0));

    /// <returns>Satır yoksa <c>default</c>; değer türünde <c>null</c> olsun diye <typeparamref name="T"/> boş değer alabilen tür olmalı.</returns>
    private T? Query<T>(string sql, Func<nint, T?> read)
    {
        lock (_gate)
        {
            if (_db == 0 || sqlite3_prepare_v2(_db, sql, -1, out nint statement, 0) != 0)
                return default;
            try
            {
                return sqlite3_step(statement) == HasRow ? read(statement) : default;
            }
            finally
            {
                _ = sqlite3_finalize(statement);
            }
        }
    }

    private static string Text(nint row, int column)
    {
        nint bytes = sqlite3_column_blob(row, column);
        int length = sqlite3_column_bytes(row, column);
        return bytes == 0 ? "" : Marshal.PtrToStringUTF8(bytes, length).TrimStart('\uFEFF');
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _ = sqlite3_close_v2(_db);
            _db = 0;
        }
    }

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int sqlite3_open_v2(string file, out nint db, int flags, nint vfs);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int sqlite3_prepare_v2(nint db, string sql, int length, out nint statement, nint tail);

    [LibraryImport(Library)]
    private static partial int sqlite3_step(nint statement);

    [LibraryImport(Library)]
    private static partial long sqlite3_column_int64(nint statement, int column);

    [LibraryImport(Library)]
    private static partial nint sqlite3_column_blob(nint statement, int column);

    [LibraryImport(Library)]
    private static partial int sqlite3_column_bytes(nint statement, int column);

    [LibraryImport(Library)]
    private static partial int sqlite3_finalize(nint statement);

    [LibraryImport(Library)]
    private static partial int sqlite3_close_v2(nint db);
}
