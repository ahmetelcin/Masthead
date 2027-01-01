using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Masthead.ClaudeCode;

/// <param name="Entry">Claude Code'un nereden açıldığı (<c>cli</c>, <c>claude-desktop</c>, <c>sdk-cli</c>…).</param>
/// <param name="Process">Claude Code'un süreç numarası; bilinmiyorsa 0.</param>
public sealed record HookCall(byte[] Body, string? Entry = null, int Process = 0);

/// <summary>
/// Claude Code'un hook'larını alan küçük sunucu. Yalnızca 127.0.0.1 dinlenir; anahtarı tutmayan veya bir web
/// sayfasından (Origin) gelen istek atılır. 404 "karar yok" demektir: <c>curl</c> o zaman hiçbir şey yazmaz ve bitmiş oturum uyanmaz.
/// </summary>
/// <param name="handle">Çağrıyı alır, yanıtı veya <c>null</c> döner. İstemci bağlantıyı keserse iptal edilir.</param>
public sealed class HookServer(int port, string token, Func<HookCall, CancellationToken, Task<string?>> handle) : IAsyncDisposable
{
    public const string Path = "/masthead/claude-code", TokenHeader = "X-Masthead-Token",
        EntryHeader = "X-Masthead-Entry", ProcessHeader = "X-Masthead-Process";
    public const int MaxBody = 1024 * 1024;
    private const int MaxHead = 16 * 1024, MaxDrain = 4 * MaxBody, MaxConnections = 32;
    private static readonly TimeSpan Slow = TimeSpan.FromSeconds(10);

    private readonly byte[] _token = SHA256.HashData(Encoding.UTF8.GetBytes(token));
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _free = new(MaxConnections);
    private TcpListener? _listener;
    private Task? _accepting;

    public int Port { get; private set; } = port;

    /// <exception cref="SocketException">Port başka bir programda.</exception>
    public void Start()
    {
        var listener = new TcpListener(IPAddress.Loopback, Port) { ExclusiveAddressUse = true };
        try
        {
            listener.Start();
        }
        catch (SocketException)
        {
            listener.Dispose();
            throw;
        }
        _listener = listener;
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _accepting = AcceptAsync(listener);
    }

    private async Task AcceptAsync(TcpListener listener)
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }
            if (!_free.Wait(0))
                client.Dispose();
            else
                _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            using (client)
            using (var gone = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token))
            {
                var stream = client.GetStream();
                HookCall? call;
                using (var slow = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token))
                {
                    slow.CancelAfter(Slow);
                    call = await ReadAsync(stream, slow.Token).ConfigureAwait(false);
                }
                if (call is null)
                    return;
                _ = WatchAsync(stream, gone);
                string? answer = null;
                try
                {
                    answer = await handle(call, gone.Token).ConfigureAwait(false);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    // Karar verilemedi; Claude Code kendi yoluyla devam eder. İleti içeriği taşıyabilir, loga yazılmaz.
                }
                using var write = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await RespondAsync(stream, answer is null ? "404 Not Found" : "200 OK", answer, write.Token).ConfigureAwait(false);
                client.Client.Shutdown(SocketShutdown.Send);
            }
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            // Karşı taraf kapattı.
        }
        finally
        {
            _free.Release();
        }
    }

    /// <summary>Yanıt beklerken istemci vazgeçerse (ör. terminalden cevaplandı) bekleyen istek kapanır.</summary>
    private static async Task WatchAsync(NetworkStream stream, CancellationTokenSource gone)
    {
        try
        {
            var rest = new byte[64];
            while (await stream.ReadAsync(rest, gone.Token).ConfigureAwait(false) > 0)
            {
                // İstekten sonra gelen fazlalık okunup atılır; beklenen, bağlantının kapanması.
            }
            await gone.CancelAsync().ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or SocketException)
        {
            try
            {
                await gone.CancelAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
            }
        }
        catch (Exception e) when (e is ObjectDisposedException or OperationCanceledException)
        {
        }
    }

    /// <returns>Reddedilen istekte durum yazılır ve <c>null</c> döner.</returns>
    private async Task<HookCall?> ReadAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[MaxHead];
        int length = 0, end;
        while ((end = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8)) < 0)
        {
            int read = length < buffer.Length ? await stream.ReadAsync(buffer.AsMemory(length), ct).ConfigureAwait(false) : 0;
            if (read == 0)
                return null;
            length += read;
        }

        string[] lines = Encoding.Latin1.GetString(buffer, 0, end).Split("\r\n");
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool repeated = false;
        foreach (string line in lines.Skip(1))
        {
            int colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
                repeated |= !headers.TryAdd(line[..colon], line[(colon + 1)..].Trim());
        }

        var rest = new Rest(stream, buffer.AsMemory(end + 4, length - end - 4));
        long size = -1;
        bool chunked = headers.TryGetValue("Transfer-Encoding", out var encoding) && encoding.Equals("chunked", StringComparison.OrdinalIgnoreCase);
        if (!chunked && headers.TryGetValue("Content-Length", out var text) && !long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out size))
            size = -1;

        string? refused =
            headers.ContainsKey("Origin") ? "403 Forbidden"
            : !Authorized(headers.GetValueOrDefault(TokenHeader)) ? "401 Unauthorized"
            : repeated ? "400 Bad Request"
            : headers.GetValueOrDefault("Host") is { } host && host != $"127.0.0.1:{Port.ToString(CultureInfo.InvariantCulture)}" ? "403 Forbidden"
            : lines[0] != $"POST {Path} HTTP/1.1" ? "404 Not Found"
            : !chunked && size < 0 ? "411 Length Required"
            : size > MaxBody ? "413 Content Too Large"
            : null;

        if (refused is null)
        {
            if (headers.TryGetValue("Expect", out var expect) && expect.Equals("100-continue", StringComparison.OrdinalIgnoreCase))
                await stream.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(), ct).ConfigureAwait(false);
            byte[]? body = chunked ? await rest.ChunkedAsync(ct).ConfigureAwait(false) : await rest.ExactAsync((int)size, ct).ConfigureAwait(false);
            if (body is not null)
            {
                int process = int.TryParse(headers.GetValueOrDefault(ProcessHeader), NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : 0;
                return new(body, headers.GetValueOrDefault(EntryHeader), process);
            }
            refused = chunked ? "413 Content Too Large" : "400 Bad Request";
        }

        await RespondAsync(stream, refused, null, ct).ConfigureAwait(false);
        // Okunmamış veriyle kapatılırsa karşı taraf yanıtı göremez.
        stream.Socket.Shutdown(SocketShutdown.Send);
        for (int drained = 0, read = 1; read > 0 && drained < MaxDrain; drained += read)
            read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
        return null;
    }

    private bool Authorized(string? given) => given is not null
        && CryptographicOperations.FixedTimeEquals(_token, SHA256.HashData(Encoding.UTF8.GetBytes(given)));

    private static async Task RespondAsync(NetworkStream stream, string status, string? text, CancellationToken ct)
    {
        byte[] body = text is null ? [] : Encoding.UTF8.GetBytes(text);
        string type = text is null ? "" : "Content-Type: text/plain; charset=utf-8\r\n";
        string head = $"HTTP/1.1 {status}\r\n{type}Content-Length: {body.Length.ToString(CultureInfo.InvariantCulture)}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync((byte[])[.. Encoding.ASCII.GetBytes(head), .. body], ct).ConfigureAwait(false);
    }

    /// <summary>Başlıkla birlikte okunmuş baytlar ve ardından gelenler.</summary>
    private sealed class Rest(NetworkStream stream, ReadOnlyMemory<byte> first)
    {
        private ReadOnlyMemory<byte> _first = first;

        private async ValueTask<int> ReadAsync(Memory<byte> into, CancellationToken ct)
        {
            if (_first.Length == 0)
                return await stream.ReadAsync(into, ct).ConfigureAwait(false);
            int count = Math.Min(into.Length, _first.Length);
            _first[..count].CopyTo(into);
            _first = _first[count..];
            return count;
        }

        public async Task<byte[]?> ExactAsync(int size, CancellationToken ct)
        {
            var body = new byte[size];
            for (int at = 0; at < size;)
            {
                int read = await ReadAsync(body.AsMemory(at), ct).ConfigureAwait(false);
                if (read == 0)
                    return null;
                at += read;
            }
            return body;
        }

        private async Task<string?> LineAsync(CancellationToken ct)
        {
            var line = new StringBuilder();
            var one = new byte[1];
            while (line.Length < 1024 && await ReadAsync(one, ct).ConfigureAwait(false) == 1)
            {
                if (one[0] == '\n')
                    return line.ToString().TrimEnd('\r');
                line.Append((char)one[0]);
            }
            return null;
        }

        public async Task<byte[]?> ChunkedAsync(CancellationToken ct)
        {
            using var body = new MemoryStream();
            while (await LineAsync(ct).ConfigureAwait(false) is { } line
                && int.TryParse(line.Split(';')[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int size) && size >= 0)
            {
                if (size == 0)
                    return await LineAsync(ct).ConfigureAwait(false) is null ? null : body.ToArray();
                if (size > MaxBody - body.Length || await ExactAsync(size, ct).ConfigureAwait(false) is not { } chunk || await LineAsync(ct).ConfigureAwait(false) is null)
                    return null;
                body.Write(chunk);
            }
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts.IsCancellationRequested)
            return;
        await _cts.CancelAsync().ConfigureAwait(false);
        _listener?.Stop();
        if (_accepting is not null)
            await _accepting.ConfigureAwait(false);
        // Bekleyen istekler boş yanıtını alsın.
        for (int i = 0; i < 100 && _free.CurrentCount < MaxConnections; i++)
            await Task.Delay(10).ConfigureAwait(false);
    }
}
