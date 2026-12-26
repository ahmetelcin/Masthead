using System.Collections.Specialized;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web;

namespace Masthead.App.Platform;

/// <summary>
/// Tarayıcıdaki giriş bitince Google'ın yönlendirdiği adres. Yalnızca bu bilgisayardan ulaşılır,
/// yalnızca giriş sürerken açıktır.
/// </summary>
internal sealed class LoopbackAnswer : IDisposable
{
    private const int MaxRequest = 16 * 1024;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    public LoopbackAnswer()
    {
        _listener.Start();
        Address = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/";
    }

    public string Address { get; }

    /// <param name="state">Bunu taşımayan istek başka bir yerden gelmiştir, yok sayılır.</param>
    public async Task<NameValueCollection> WaitAsync(string state, CancellationToken ct)
    {
        var answer = new TaskCompletionSource<NameValueCollection>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var accepting = AcceptAsync();
        try
        {
            return await answer.Task.WaitAsync(ct);
        }
        finally
        {
            stop.Cancel();
            await accepting;
        }

        async Task AcceptAsync()
        {
            try
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync(stop.Token);
                    // Tarayıcı boş bağlantı da açabilir; biri ötekini bekletmesin.
                    _ = ServeAsync(client, state, answer);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException)
            {
                // Giriş bitti veya vazgeçildi.
            }
        }
    }

    private static async Task ServeAsync(TcpClient client, string state, TaskCompletionSource<NameValueCollection> answer)
    {
        using var _ = client;
        using var timeout = new CancellationTokenSource(RequestTimeout);
        NameValueCollection? found = null;
        try
        {
            var stream = client.GetStream();
            var buffer = new byte[MaxRequest];
            int length = 0;
            while (length < buffer.Length && !Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                int read = await stream.ReadAsync(buffer.AsMemory(length), timeout.Token);
                if (read == 0)
                    return;
                length += read;
            }
            string[] line = Encoding.ASCII.GetString(buffer, 0, length).Split("\r\n", 2)[0].Split(' ');
            if (line is ["GET", var path, ..] && path.StartsWith("/?", StringComparison.Ordinal) && HttpUtility.ParseQueryString(path[2..]) is var query && query["state"] == state)
                found = query;
            string text = found is null ? "Bu sayfa bir Masthead girişine ait değil."
                : found["code"] is null ? "İzin verilmedi. Bu sekmeyi kapatabilirsin." : "Tamam, Masthead'e dönebilirsin. Bu sekmeyi kapatabilirsin.";
            byte[] body = Encoding.UTF8.GetBytes($"<!doctype html><html lang=\"tr\"><meta charset=\"utf-8\"><title>Masthead</title>"
                + $"<body style=\"font:18px 'Segoe UI',sans-serif;background:#c9d6d3;color:#14201e;display:grid;place-items:center;height:90vh\"><p>{text}</p></body></html>");
            string head = $"HTTP/1.1 {(found is null ? "404 Not Found" : "200 OK")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\n"
                + "Referrer-Policy: no-referrer\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), timeout.Token);
            await stream.WriteAsync(body, timeout.Token);
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException)
        {
            // Sayfa gösterilemese de alınan yanıt geçerlidir.
        }
        if (found is not null)
            answer.TrySetResult(found);
    }

    public void Dispose() => _listener.Dispose();
}
