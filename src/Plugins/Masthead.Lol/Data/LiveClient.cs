using System.Net;
using System.Net.Sockets;

namespace Masthead.Lol;

/// <summary>Oyunun 127.0.0.1 üzerindeki kapısından okur; başka hiçbir yere bağlanamaz.</summary>
/// <param name="port">Yalnızca testler değiştirir.</param>
public sealed class LiveClient(int port = LiveClient.GamePort) : IDisposable
{
    public const int GamePort = 2999;
    private const string Host = "127.0.0.1";
    private const int MaxBytes = 2 * 1024 * 1024;

    private readonly HttpClient _http = Create(port);
    private readonly Uri _address = new UriBuilder(Uri.UriSchemeHttps, Host, port, "liveclientdata/allgamedata").Uri;

    private static HttpClient Create(int port)
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(1),
            ConnectCallback = async (context, ct) =>
            {
                // Sertifika denetimi kapalı olduğu için bağlantının gidebileceği tek yer burada sınırlanır.
                if (context.DnsEndPoint.Host != Host || context.DnsEndPoint.Port != port)
                    throw new HttpRequestException("Only the game's local address is allowed");
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(IPAddress.Loopback, port, ct).ConfigureAwait(false);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };
        // Oyun kendi imzaladığı sertifikayı kullanır.
        handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(2), MaxResponseContentBufferSize = MaxBytes };
    }

    /// <returns>Maç yoksa, yükleniyorsa veya yanıt çok büyükse <c>null</c>.</returns>
    public async Task<string?> ReadAsync(CancellationToken ct)
    {
        try
        {
            using var response = await _http.GetAsync(_address, ct).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false) : null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            // Oyun kapalıyken bağlantının reddedilmesi olağandır; kaydedilmez.
            return null;
        }
    }

    public void Dispose() => _http.Dispose();
}
