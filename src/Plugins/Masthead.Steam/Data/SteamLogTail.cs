using System.IO;
using System.Text;

namespace Masthead.Steam;

/// <summary>Günlüğün yeni satırlarını okur. İlk okumada eski bitişler atılır.</summary>
/// <param name="logs">Steam'in <c>logs</c> klasörü.</param>
public sealed class SteamLogTail(string logs)
{
    private const int FirstRead = 1024 * 1024;

    private long _offset = -1;

    public IReadOnlyList<SteamFinish> Read(SteamActivity activity)
    {
        string current = Path.Combine(logs, "content_log.txt"), previous = Path.Combine(logs, "content_log.previous.txt");
        try
        {
            using var file = Open(current);
            bool first = _offset < 0;
            if (first)
            {
                // Günlük yeni yenilendiyse süren indirmenin başlangıcı öncekindedir.
                if (file.Length < FirstRead)
                    ReadPrevious(previous, old => NextLine(old, old.Length - FirstRead), activity);
                _offset = NextLine(file, file.Length - FirstRead);
            }
            else if (file.Length < _offset)
            {
                long read = _offset;
                ReadPrevious(previous, old => Math.Min(read, old.Length), activity);
                _offset = 0;
            }
            _offset = Feed(file, _offset, activity);
            var finished = activity.TakeFinished();
            return first ? [] : finished;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static void ReadPrevious(string path, Func<FileStream, long> from, SteamActivity activity)
    {
        if (!File.Exists(path))
            return;
        using var file = Open(path);
        Feed(file, from(file), activity);
    }

    /// <summary>Satırın ortasından başlanmaz: yarım satır yanlış anlaşılabilir.</summary>
    private static long NextLine(FileStream file, long at)
    {
        if (at <= 0)
            return 0;
        file.Position = at;
        int next;
        do
            next = file.ReadByte();
        while (next is not (-1 or '\n'));
        return file.Position;
    }

    /// <returns>Okunan son tam satırın sonu; yarım satır bir sonrakinde okunur.</returns>
    private static long Feed(FileStream file, long from, SteamActivity activity)
    {
        byte[] bytes = new byte[FirstRead];
        while (from < file.Length)
        {
            file.Position = from;
            int read = file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            int end = read == 0 ? 0 : Array.LastIndexOf(bytes, (byte)'\n', read - 1) + 1;
            if (end == 0)
            {
                // Tampondan uzun satır atlanır.
                if (read < bytes.Length)
                    break;
                end = read;
            }
            foreach (string line in Encoding.UTF8.GetString(bytes, 0, end).Split('\n'))
                activity.Read(line);
            from += end;
        }
        return from;
    }
}
