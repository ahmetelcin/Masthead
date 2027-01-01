using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Masthead.Cs2;

/// <summary>
/// Oyunun POST'larını alan küçük HTTP sunucusu. Yalnızca 127.0.0.1, gövde en çok 256 KB, anahtarsız ileti atılır.
/// </summary>
public sealed class GsiServer(int port, string token, Action<GsiState> received, Action<Exception>? failed = null) : IAsyncDisposable
{
    private const int MaxBody = 256 * 1024, MaxHead = 8 * 1024, MaxConnections = 8;
    private static readonly TimeSpan RequestTime = TimeSpan.FromSeconds(10), IdleTime = TimeSpan.FromSeconds(30);

    private readonly TcpListener _listener = new(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
    private readonly SemaphoreSlim _slots = new(MaxConnections);
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    public int Port { get; private set; } = port;

    /// <returns>Kapı başka programdaysa <c>false</c>.</returns>
    public bool Start()
    {
        try
        {
            _listener.Start();
        }
        catch (SocketException)
        {
            _listener.Dispose();
            return false;
        }
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _loop = Task.Run(AcceptAsync);
        return true;
    }

    private async Task AcceptAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException e)
            {
                failed?.Invoke(e);
                await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
                continue;
            }
            if (_slots.Wait(0))
                _ = Task.Run(() => HandleAsync(client));
            else
                client.Dispose();
        }
    }

    /// <summary>Oyun bağlantıyı açık tutup arka arkaya yazar.</summary>
    private async Task HandleAsync(TcpClient client)
    {
        try
        {
            using var _ = client;
            var stream = client.GetStream();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            var one = new byte[1];
            while (true)
            {
                limit.CancelAfter(IdleTime);
                var head = new StringBuilder();
                while (!EndsHead(head))
                {
                    if (head.Length >= MaxHead || await stream.ReadAsync(one, limit.Token).ConfigureAwait(false) == 0)
                        return;
                    if (head.Length == 0)
                        limit.CancelAfter(RequestTime);
                    head.Append((char)one[0]);
                }
                var lines = head.ToString().Split("\r\n");
                if (!lines[0].StartsWith("POST ", StringComparison.Ordinal))
                {
                    await RespondAsync(stream, "405 Method Not Allowed", false, limit.Token).ConfigureAwait(false);
                    return;
                }
                string? sized = Header(lines, "Content-Length");
                if (!int.TryParse(sized, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int length) || length > MaxBody)
                {
                    await RespondAsync(stream, "413 Payload Too Large", false, limit.Token).ConfigureAwait(false);
                    return;
                }
                var body = new byte[length];
                await stream.ReadExactlyAsync(body, limit.Token).ConfigureAwait(false);
                bool keep = !string.Equals(Header(lines, "Connection"), "close", StringComparison.OrdinalIgnoreCase);
                var error = GsiParser.Parse(Encoding.UTF8.GetString(body), token, out var state);
                if (error != GsiError.None)
                {
                    await RespondAsync(stream, error == GsiError.Token ? "401 Unauthorized" : "400 Bad Request", false, limit.Token).ConfigureAwait(false);
                    return;
                }
                // Yanıttan önce: oyun yanıtı alınca iletinin işlendiği bellidir.
                received(state!);
                await RespondAsync(stream, "200 OK", keep, limit.Token).ConfigureAwait(false);
                if (!keep)
                    return;
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // Oyun kapandı veya sustu.
        }
        catch (Exception e)
        {
            failed?.Invoke(e);
        }
        finally
        {
            _slots.Release();
        }
    }

    private static bool EndsHead(StringBuilder head) => head.Length >= 4 && head[^4] == '\r' && head[^3] == '\n' && head[^2] == '\r' && head[^1] == '\n';

    private static string? Header(string[] lines, string name) => lines.Skip(1)
        .Where(l => l.Length > name.Length && l[name.Length] == ':' && l.StartsWith(name, StringComparison.OrdinalIgnoreCase))
        .Select(l => l[(name.Length + 1)..].Trim()).FirstOrDefault();

    private static ValueTask RespondAsync(NetworkStream stream, string status, bool keep, CancellationToken ct) =>
        stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: {(keep ? "keep-alive" : "close")}\r\n\r\n"), ct);

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        if (_loop is not null)
            await _loop.ConfigureAwait(false);
    }
}
