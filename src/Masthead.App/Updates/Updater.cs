using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using Masthead.App.Logging;
using Masthead.App.Platform;
using Masthead.Core.Languages;
using Masthead.Core.Updates;

namespace Masthead.App.Updates;

/// <summary>Neden kurulmadığı; ileti kullanıcıya gösterilebilir.</summary>
internal sealed class UpdateException(string message) : Exception(message);

/// <summary>
/// Çeyrek saatte bir GitHub'daki son sürüme bakar. İndirilen kurulum programının özeti, imzası ve içindeki sürüm tutmazsa dosya
/// silinir, kurulmaz. Uygulama kapanırken sessizce çalıştırılır. Yalnızca arayüz thread'inden kullanılır.
/// </summary>
internal sealed class Updater
{
    private const string Repo = "https://github.com/ahmetelcin/Masthead", SetupName = "Masthead-Setup.exe";
    private const long MaxExe = 500L * 1024 * 1024;
    private const int MaxText = 4096;
    private static readonly TimeSpan DownloadTime = TimeSpan.FromMinutes(20), CheckTime = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly string? _file;
    private readonly string _setup;
    private readonly string _latest = "https://api.github.com/repos/ahmetelcin/Masthead/releases/latest", _files = Repo + "/releases/download", _key = UpdateKey.PublicKey;
    private readonly TimeSpan _startDelay = TimeSpan.FromSeconds(30), _tick = TimeSpan.FromMinutes(5);
    private UpdateState _state;
    private DateTimeOffset _retryAt;
    private (string Hash, string Signature)? _checked;
    private bool _ready, _restart, _downloading;
    /// <summary>İndirmenin durumu; denetlemeninki menüde görünmez.</summary>
    private string _installStatus = "";
    private UpdateOffer? _offered;

    /// <param name="file">Son bakılan zamanın yazıldığı dosya; <c>null</c> ise saklanmaz.</param>
    /// <param name="testHost">Yalnızca Debug derlemesinde: GitHub yerine kullanılan adres.</param>
    /// <param name="testKey">Yalnızca Debug derlemesinde: açık anahtar.</param>
    public Updater(string? file, UpdateMode mode, bool alerts, string? testHost = null, string? testKey = null)
    {
        (_file, Mode, Alerts) = (file, mode, alerts);
        _setup = Path.Combine(Path.GetDirectoryName(file) ?? Path.GetTempPath(), "update", SetupName);
        bool testing = false;
#if DEBUG
        if (testHost is not null && testKey is not null)
        {
            (_latest, _files, _key, testing) = (testHost + "/latest", testHost, testKey, true);
            _startDelay = _tick = TimeSpan.FromSeconds(1);
        }
#endif
        Current = AppVersion;
        // Kaldırma programı yalnızca kurulan kopyanın yanındadır; elle derlenen kopya kendini güncellemez.
        IsAvailable = _key.Length > 0 && File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe")) && (testing || file is not null);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Masthead/{Current}"); // GitHub bunu şart koşar.
        _state = UpdateState.Parse(Read(file));
    }

    public static Version AppVersion { get; } = UpdateRules.ParseProduct(FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).ProductVersion);

    public Version Current { get; }

    /// <summary>Bu derleme kendini güncelleyebilir.</summary>
    public bool IsAvailable { get; }

    public UpdateMode Mode { get; private set; }

    /// <summary>Kurulmayı bekleyen yeni sürüm.</summary>
    public AppRelease? Found => IsAvailable && UpdateRules.ParseTag(_state.Tag) is { } found && found.Version > Current ? found with { News = _state.News } : null;

    /// <summary>Yeni sürümün getirdikleri; açıklamasında yoksa <c>null</c>.</summary>
    public IReadOnlyList<ReleaseNews> News => Found is { } found ? ReleaseNews.Parse(found.News, found.Version, after: Current) : [];

    /// <summary>Çalışan sürümün getirdikleri.</summary>
    public IReadOnlyList<ReleaseNews> OwnNews => ReleaseNews.Parse(ReleaseNews.Own, Current);

    public bool Busy { get; private set; }

    /// <summary>Yeni sürüm haber verilir ve büyük menüde görünür; kapalıysa yalnızca ayarlardadır.</summary>
    public bool Alerts { get; private set; } = true;

    /// <summary>Büyük menüde gösterilecek; yoksa, ertelendiyse veya istenmiyorsa <c>null</c>.</summary>
    public UpdateOffer? Offer => Found is not { } found || !_downloading && (!Alerts || Mode == UpdateMode.Off || _state.IsPostponed(DateTimeOffset.Now)) ? null
        : new(found.Version, _installStatus.Length > 0 ? _installStatus : News.FirstOrDefault()?.Title ?? Texts.Get("update.text"), _downloading);

    /// <summary>Ayarlarda görünen durum; söylenecek bir şey yoksa boş.</summary>
    public string Status { get; private set; } = "";

    public Uri? Notes => Found is { } found ? new Uri($"{Repo}/releases/tag/{found.Tag}") : null;

    /// <summary>Kendiliğinden kurmak için uygun an mı?</summary>
    public Func<bool> IsQuiet { get; init; } = () => true;

    /// <summary>Yeni sürüm sorulur; o an gösterilemiyorsa <c>false</c>.</summary>
    public Func<Version, string?, bool> Ask { get; init; } = (_, _) => false;

    /// <summary>Güncellemenin kurulduğu, getirdikleriyle birlikte söylenir.</summary>
    public Action<Version, ReleaseNews> Tell { get; init; } = (_, _) => { };

    /// <summary>Uygulamayı kapatır; <see cref="Finish"/> yenisini kurdurur.</summary>
    public Action Close { get; init; } = () => { };

    public event Action? Changed;

    /// <summary>Kaydedilecek tercih değişti.</summary>
    public event Action? ModeChanged;

    public void SetMode(UpdateMode mode)
    {
        if (mode == Mode)
            return;
        Mode = mode;
        ModeChanged?.Invoke();
        ShowOffer();
    }

    public void SetAlerts(bool on)
    {
        if (on == Alerts)
            return;
        Alerts = on;
        ModeChanged?.Invoke();
        ShowOffer();
    }

    /// <summary><see cref="Offer"/> değişti.</summary>
    public event Action? OfferChanged;

    private void ShowOffer()
    {
        var offer = Offer;
        if (offer == _offered)
            return;
        _offered = offer;
        OfferChanged?.Invoke();
    }

    public async Task RunAsync()
    {
        if (!IsAvailable)
            return;
        if (_state.ShouldTell(Current))
        {
            Save(_state with { ToldTag = _state.TriedTag });
            if (Alerts && OwnNews is [var news, ..])
                Tell(Current, news);
        }
        await Task.Delay(_startDelay);
        // Yeni sürüm bir süre çalıştı; kurulum dosyasına gerek kalmadı.
        Delete(_setup);
        using var timer = new PeriodicTimer(_tick);
        do
        {
            await TickAsync();
            ShowOffer(); // Erteleme süresi dolmuş olabilir.
        }
        while (await timer.WaitForNextTickAsync());
    }

    private async Task TickAsync()
    {
        var now = DateTimeOffset.Now;
        // Oyun sürerken ne bakılır, ne indirilir, ne de yeniden başlanır.
        if (Busy || Mode == UpdateMode.Off || GameMode.Quiet)
            return;
        if (_ready)
        {
            if (IsQuiet())
                Apply();
            return;
        }
        if (now < _retryAt)
            return;
        if (UpdateRules.IsDue(_state.Checked, UpdateRules.CheckEvery, now))
            await CheckAsync();
        if (Found is not { } found)
            return;
        if (Mode == UpdateMode.Automatic)
        {
            if (_state.MayInstall(now))
                await DownloadAsync(found, stopForGames: true);
        }
        else
        {
            AskNow();
        }
    }

    /// <summary>Yeni sürümü sorar. Ada gizliyken sorulamaz; geri açılınca da çağrılır ki bir sonraki denetim beklenmesin.</summary>
    public void AskNow()
    {
        if (Busy || _ready || Mode != UpdateMode.Ask || GameMode.Quiet || !Alerts || Found is not { } found || !_state.ShouldAsk(DateTimeOffset.Now) || !Ask(found.Version, News.FirstOrDefault()?.Title))
            return;
        Save(_state with { AskedTag = _state.Tag, Asked = DateTimeOffset.Now });
    }

    /// <summary>Kullanıcı şimdi bakılmasını istedi.</summary>
    public async Task CheckNowAsync()
    {
        if (!IsAvailable || Busy)
            return;
        if (await CheckAsync() && Found is null)
            Report(Texts.Get("update.latest"));
    }

    /// <summary>Kullanıcı kurulmasını istedi.</summary>
    public async Task InstallAsync()
    {
        if (Busy || Found is not { } found)
            return;
        if (_ready || await DownloadAsync(found))
            Apply();
    }

    /// <summary>Kullanıcı erteledi: bir gün boyunca ne haber verilir ne menüde görünür.</summary>
    public void Later()
    {
        Save(_state with { Postponed = DateTimeOffset.Now });
        ShowOffer();
    }

    private async Task<bool> CheckAsync()
    {
        Busy = true;
        Report(Texts.Get("update.checking"));
        try
        {
            using var stop = new CancellationTokenSource(CheckTime);
            using var response = await _http.GetAsync(_latest, stop.Token);
            // Hiç sürüm yayınlanmamışsa 404 döner.
            var latest = response.IsSuccessStatusCode ? UpdateRules.ParseLatest(await response.Content.ReadAsStringAsync(stop.Token)) : null;
            Save(_state with { Checked = DateTimeOffset.Now, Tag = latest?.Version > Current ? latest!.Tag : null, News = latest?.Version > Current ? latest!.News : null });
            if (!_ready)
                _installStatus = "";
            Report("");
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            Report(Texts.Get("update.offline"));
            return false;
        }
        finally
        {
            Busy = false;
            Changed?.Invoke();
        }
    }

    /// <param name="stopForGames">Kendiliğinden inen güncelleme oyun başlayınca yarıda kesilir, oyun bitince baştan iner.</param>
    private async Task<bool> DownloadAsync(AppRelease release, bool stopForGames = false)
    {
        Busy = _downloading = true;
        ReportInstall(Texts.Format("update.downloading", ("version", release.Version)));
        string problem;
        using var stop = new CancellationTokenSource(DownloadTime);
        void StopForGame()
        {
            if (GameMode.Quiet)
                stop.Cancel();
        }
        if (stopForGames)
            GameMode.Changed += StopForGame;
        try
        {
            string address = $"{_files}/{release.Tag}/{SetupName}";
            string hash = await TextAsync(address + ".sha256", stop.Token), signature = await TextAsync(address + ".sig", stop.Token);
            Directory.CreateDirectory(Path.GetDirectoryName(_setup)!);
            await FileAsync(address, _setup, stop.Token);
            await Task.Run(() => Verify(hash, signature, release.Version), stop.Token);
            _checked = (hash, signature);
            _ready = true;
            _downloading = false;
            ReportInstall(Texts.Format("update.ready", ("version", release.Version)));
            return true;
        }
        catch (Exception e) when (stopForGames && GameMode.Quiet && e is OperationCanceledException)
        {
            problem = "";
        }
        catch (UpdateException e)
        {
            problem = e.Message;
            _retryAt = DateTimeOffset.Now + UpdateRules.RetryEvery;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            problem = Texts.Get("update.failed");
            _retryAt = DateTimeOffset.Now + TimeSpan.FromHours(1);
            FileLog.Write("update", $"Couldn't download the update: {(e as HttpRequestException)?.StatusCode?.ToString() ?? e.GetType().Name}");
        }
        finally
        {
            GameMode.Changed -= StopForGame;
            Busy = _downloading = false;
        }
        Delete(_setup);
        ReportInstall(problem);
        return false;
    }

    private void Verify(string hash, string signature, Version offered)
    {
        var check = UpdateSignature.Verify(_setup, hash, signature, _key);
        var inside = UpdateRules.ParseProduct(FileVersionInfo.GetVersionInfo(_setup).ProductVersion);
        bool fits = UpdateRules.Fits(inside, offered, Current);
        if (check == UpdateCheck.Valid && fits)
            return;
        FileLog.Write("update", $"The update was refused: {(check == UpdateCheck.Valid ? $"it contains {inside}, not {offered}" : check)}");
        throw new UpdateException(Texts.Get("update.refused"));
    }

    private void Apply()
    {
        _restart = true;
        Close();
    }

    /// <summary>
    /// Uygulama kapanırken en son çağrılır. Kurulum programı bu kopyanın kapanmasını bekler; kullanıcı kurdurduysa bitince
    /// uygulamayı kendisi açar.
    /// </summary>
    public void Finish()
    {
        if (!_ready || _checked is not { } known)
            return;
        // Kurulum yarıda kalırsa her açılışta yeniden denenmesin; yarın yine denenir.
        Save(_state with { Checked = DateTimeOffset.Now, Tag = null, News = null, TriedTag = _state.Tag, Tried = DateTimeOffset.Now });
        try
        {
            // İndikten sonra değiştirilmiş olabilir: kilitlenir, yeniden denetlenir ve kilitliyken başlatılır.
            using var held = new FileStream(_setup, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (UpdateSignature.Verify(_setup, known.Hash, known.Signature, _key) != UpdateCheck.Valid)
            {
                FileLog.Write("update", "The update was refused: it changed after the download");
                return;
            }
            string[] args = ["/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", .. _restart ? Array.Empty<string>() : ["/NOSTART"]];
            Process.Start(new ProcessStartInfo(_setup, args) { UseShellExecute = false })?.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            FileLog.Write("update", $"Couldn't start the installer: {e.GetType().Name}");
        }
    }

    private async Task<string> TextAsync(string address, CancellationToken ct)
    {
        using var response = await _http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var bytes = new byte[MaxText];
        return System.Text.Encoding.UTF8.GetString(bytes, 0, await stream.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, ct));
    }

    private async Task FileAsync(string address, string path, CancellationToken ct)
    {
        using var response = await _http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var from = await response.Content.ReadAsStreamAsync(ct);
        await using var to = File.Create(path);
        var buffer = new byte[128 * 1024];
        for (int read; (read = await from.ReadAsync(buffer, ct)) > 0;)
        {
            if (to.Length + read > MaxExe)
                throw new IOException("Too big");
            await to.WriteAsync(buffer.AsMemory(0, read), ct);
        }
    }

    private void ReportInstall(string status)
    {
        _installStatus = status;
        Report(status);
    }

    private void Report(string status)
    {
        Status = status;
        Changed?.Invoke();
        ShowOffer();
    }

    private void Save(UpdateState state)
    {
        _state = state;
        if (_file is null)
            return;
        try
        {
            File.WriteAllText(_file, state.Serialize());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("update", $"Couldn't save the last check: {e.GetType().Name}");
        }
    }

    private static string? Read(string? file)
    {
        try
        {
            return file is not null && File.Exists(file) ? File.ReadAllText(file) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Kurulum programı hâlâ kapanıyor olabilir; silinemezse sonraki açılışta silinir.</summary>
    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
