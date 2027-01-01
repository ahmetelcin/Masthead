using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Masthead.App.Logging;
using Masthead.App.Platform;
using Masthead.Core.Languages;
using Masthead.Core.Store;

namespace Masthead.App.Store;

/// <summary>Sunucu isteği geri çevirdi veya ulaşılamadı; ileti kullanıcıya gösterilebilir.</summary>
internal sealed class StoreException(string message, string? reason = null) : Exception(message)
{
    /// <summary>Sunucunun verdiği neden, ör. <c>too_many</c>.</summary>
    public string? Reason { get; } = reason;
}

/// <summary>
/// Mağaza hesabı: Discord veya GitHub ile. Parola onların kendi sayfasında yazılır; burada yalnızca oturum anahtarı şifreli
/// durur. Yalnızca arayüz thread'inden kullanılır.
/// </summary>
/// <param name="path">Şifreli dosya; <c>null</c> ise saklanmaz.</param>
/// <param name="host">Yalnızca denemede: sunucunun yerine kullanılan adres.</param>
internal sealed class StoreAccount(string? path, Action<Uri> openPage, string? host = null)
{
    /// <summary>Herkese açık anahtar: neye izin verildiğine veritabanının kuralları karar verir.</summary>
    private const string Server = "https://njpctmcbulegzucsvhix.supabase.co", PublicKey = "sb_publishable_mj33b0GUN_4WsLhMo8NCyQ_1bNYDEAt";
    private static readonly TimeSpan SignInTime = TimeSpan.FromMinutes(5), Early = TimeSpan.FromMinutes(1);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 1024 * 1024 };
    private readonly SemaphoreSlim _refreshing = new(1, 1);
    private readonly SecretFile _file = new(path);
    private readonly string _server = host ?? Server;
    private string? _refresh = new SecretFile(path).Read();
    private (string Token, long Until)? _access;
    private CancellationTokenSource? _signingIn;

    public bool SignedIn => _refresh is not null;

    public bool SigningIn => _signingIn is not null;

    /// <summary>Henüz sorulmadıysa <c>null</c>.</summary>
    public StoreProfile? Profile { get; private set; }

    public string Status { get; private set; } = "";

    public event Action? Changed;

    /// <summary>Tarayıcıdaki giriş bitti; ayarlar onun arkasında kalmasın.</summary>
    public event Action? Returned;

    /// <param name="provider"><c>discord</c> veya <c>github</c>.</param>
    public async Task SignInAsync(string provider)
    {
        if (SignedIn || SigningIn)
            return;
        using var stop = _signingIn = new CancellationTokenSource(SignInTime);
        Report(Texts.Get("store.signInBrowser"));
        string result;
        try
        {
            using var answer = new LoopbackAnswer();
            string state = Random(), verifier = Random();
            string back = $"{answer.Address}?state={state}";
            openPage(new Uri($"{_server}/auth/v1/authorize?provider={provider}&redirect_to={Uri.EscapeDataString(back)}"
                + $"&code_challenge={Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))}&code_challenge_method=s256"));
            var query = await answer.WaitAsync(state, stop.Token);
            result = query["code"] is not { } code ? Texts.Get("store.signInDenied")
                : await SessionAsync("pkce", new { auth_code = code, code_verifier = verifier }, stop.Token) ? "" : Texts.Get("store.signInFailed");
        }
        catch (OperationCanceledException)
        {
            result = Texts.Get("store.signInUnfinished");
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException or SocketException or Win32Exception)
        {
            result = Texts.Get("store.signInFailed");
            FileLog.Write("store", $"Sign-in failed: {Reason(e)}");
        }
        finally
        {
            _signingIn = null;
        }
        Report(result);
        if (SignedIn)
            Returned?.Invoke();
        if (SignedIn)
            await LoadProfileAsync();
    }

    public void CancelSignIn() => _signingIn?.Cancel();

    /// <summary>Yalnızca bu bilgisayardaki oturumu kapatır.</summary>
    public async Task SignOutAsync()
    {
        string? token = _access?.Token;
        Forget("");
        if (token is null)
            return;
        try
        {
            using var _ = await SendAsync("/auth/v1/logout?scope=local", new { }, token, CancellationToken.None);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            // Buradaki anahtar silindi; sunucudaki de kendiliğinden eskir.
        }
    }

    public async Task LoadProfileAsync()
    {
        if (!SignedIn)
            return;
        try
        {
            Profile = StoreReviews.ReadProfile(await CallAsync("store_me", new { }));
            Changed?.Invoke();
        }
        catch (StoreException e)
        {
            Report(e.Message);
        }
        catch (JsonException)
        {
            Report(Texts.Get("store.serverDown"));
        }
    }

    /// <exception cref="StoreException"/>
    public async Task SetNameAsync(string name)
    {
        await CallAsync("store_set_name", new { new_name = name });
        await LoadProfileAsync();
    }

    /// <summary>Hesabı, puanları ve yorumlarıyla birlikte sunucudan siler.</summary>
    /// <exception cref="StoreException">Silinemedi; oturum açık kalır.</exception>
    public async Task DeleteAsync()
    {
        await CallAsync("store_delete_account", new { });
        Forget(Texts.Get("store.accountDeleted"));
    }

    /// <summary>Sunucudaki bir işlevi çağırır; giriş yapıldıysa hesapla, yapılmadıysa misafir olarak.</summary>
    /// <exception cref="StoreException"/>
    public async Task<string> CallAsync(string function, object body)
    {
        try
        {
            for (bool again = false; ; again = true)
            {
                string? token = await AccessAsync();
                using var response = await SendAsync("/rest/v1/rpc/" + function, body, token, CancellationToken.None);
                string text = await response.Content.ReadAsStringAsync();
                if (response.IsSuccessStatusCode)
                    return text;
                if (response.StatusCode == HttpStatusCode.Unauthorized && token is not null && !again)
                {
                    _access = null;
                    continue;
                }
                string? reason = StoreReviews.ReadError(text);
                FileLog.Write("store", $"{function}: {(int)response.StatusCode}");
                throw new StoreException(reason switch
                {
                    "sign_in" => Texts.Get("store.errorSignIn"),
                    "name_length" or "name_first" => Texts.Get("store.errorName"),
                    "name_taken" => Texts.Get("store.errorNameTaken"),
                    "text_length" => Texts.Get("store.errorText"),
                    "too_many" => Texts.Get("store.errorTooMany"),
                    _ => Texts.Get("store.serverDown"),
                }, reason);
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException)
        {
            FileLog.Write("store", $"{function}: {Reason(e)}");
            throw new StoreException(Texts.Get("store.serverDown"));
        }
    }

    private async Task<string?> AccessAsync()
    {
        await _refreshing.WaitAsync();
        try
        {
            if (_refresh is not { } refresh)
                return null;
            if (_access is { } access && Stopwatch.GetTimestamp() < access.Until)
                return access.Token;
            if (await SessionAsync("refresh_token", new { refresh_token = refresh }, CancellationToken.None))
                return _access?.Token;
            // Beklerken çıkış yapılmış olabilir.
            if (_refresh == refresh)
                Forget(Texts.Get("store.expired"));
            return null;
        }
        finally
        {
            _refreshing.Release();
        }
    }

    /// <returns>Sunucu anahtarı kabul etmediyse <c>false</c>.</returns>
    private async Task<bool> SessionAsync(string grant, object body, CancellationToken ct)
    {
        using var response = await SendAsync("/auth/v1/token?grant_type=" + grant, body, null, ct);
        string json = await response.Content.ReadAsStringAsync(ct);
        if ((int)response.StatusCode is >= 500 or 429)
            throw new HttpRequestException(null, null, response.StatusCode);
        if (!response.IsSuccessStatusCode)
        {
            FileLog.Write("store", $"The session was refused: {(int)response.StatusCode}");
            return false;
        }
        using var doc = JsonDocument.Parse(json);
        if (Text(doc, "access_token") is not { } access || Text(doc, "refresh_token") is not { } refresh)
            return false;
        // Yenileme anahtarı her seferinde değişir; yazılamazsa bu açılış boyunca bellekte kalır.
        if (!_file.Write(refresh))
            FileLog.Write("store", "Couldn't save the session");
        _refresh = refresh;
        var life = TimeSpan.FromSeconds(doc.RootElement.TryGetProperty("expires_in", out var seconds) && seconds.TryGetInt32(out int s) ? s : 0) - Early;
        _access = (access, Stopwatch.GetTimestamp() + (long)(life.TotalSeconds * Stopwatch.Frequency));
        return true;
    }

    private async Task<HttpResponseMessage> SendAsync(string address, object body, string? token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, _server + address)
        {
            Headers = { { "apikey", PublicKey } },
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _http.SendAsync(request, ct);
    }

    private void Forget(string status)
    {
        _file.Write(null);
        (_refresh, _access, Profile) = (null, null, null);
        Report(status);
    }

    private void Report(string status)
    {
        Status = status;
        Changed?.Invoke();
    }

    /// <summary>İleti adres taşıyabilir, günlüğe yalnızca türü yazılır.</summary>
    private static string Reason(Exception e) => (e as HttpRequestException)?.StatusCode?.ToString() ?? e.GetType().Name;

    private static string? Text(JsonDocument doc, string name) =>
        doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Random() => Encode(RandomNumberGenerator.GetBytes(32));

    private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
