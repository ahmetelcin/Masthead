using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using Masthead.App.Logging;
using Masthead.Core.Languages;
using Masthead.Core.Updates;

namespace Masthead.App.Updates;

/// <summary>Neden kurulmadığı; ileti kullanıcıya gösterilebilir.</summary>
internal sealed class UpdateException(string message) : Exception(message);

/// <summary>
/// Günde bir kez GitHub'daki son sürüme bakar. İndirilen exe'nin özeti, imzası ve içindeki sürüm tutmazsa dosya silinir,
/// kurulmaz. İnen sürüm uygulama kapanırken yerine konur: çalışan exe'nin adı değiştirilebilir. Yalnızca arayüz thread'inden kullanılır.
/// </summary>
internal sealed class Updater
{
    private const string Repo = "https://github.com/ahmetelcin/Masthead", ExeName = "Masthead.exe";
    private const long MaxExe = 500L * 1024 * 1024;
    private const int MaxText = 4096;
    private static readonly TimeSpan DownloadTime = TimeSpan.FromMinutes(20), CheckTime = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly string _exe = Environment.ProcessPath!;
    private readonly string? _file;
    private readonly string _latest = "https://api.github.com/repos/ahmetelcin/Masthead/releases/latest", _files = Repo + "/releases/download", _key = UpdateKey.PublicKey;
    private readonly TimeSpan _startDelay = TimeSpan.FromSeconds(30), _tick = TimeSpan.FromMinutes(5);
    private UpdateState _state;
    private DateTimeOffset _retryAt;
    private bool _ready, _restart;

    /// <param name="file">Son bakılan zamanın yazıldığı dosya; <c>null</c> ise saklanmaz.</param>
    /// <param name="testHost">Yalnızca Debug derlemesinde: GitHub yerine kullanılan adres.</param>
    /// <param name="testKey">Yalnızca Debug derlemesinde: açık anahtar.</param>
    public Updater(string? file, UpdateMode mode, string? testHost = null, string? testKey = null)
    {
        (_file, Mode) = (file, mode);
        bool testing = false;
#if DEBUG
        if (testHost is not null && testKey is not null)
        {
            (_latest, _files, _key, testing) = (testHost + "/latest", testHost, testKey, true);
            _startDelay = _tick = TimeSpan.FromSeconds(1);
        }
#endif
        Current = UpdateRules.ParseProduct(FileVersionInfo.GetVersionInfo(_exe).ProductVersion);
        // Geliştirme derlemesi exe ve DLL'lerdir; tek exe ile değiştirilirse bozulur.
        IsAvailable = _key.Length > 0 && !File.Exists(Path.Combine(AppContext.BaseDirectory, "Masthead.dll")) && (testing || file is not null);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Masthead/{Current}"); // GitHub bunu şart koşar.
        _state = UpdateState.Parse(Read(file));
    }

    public Version Current { get; }

    /// <summary>Bu derleme kendini güncelleyebilir.</summary>
    public bool IsAvailable { get; }

    public UpdateMode Mode { get; private set; }

    /// <summary>Kurulmayı bekleyen yeni sürüm.</summary>
    public AppRelease? Found => IsAvailable && UpdateRules.ParseTag(_state.Tag) is { } found && found.Version > Current ? found : null;

    public bool Busy { get; private set; }

    /// <summary>Ayarlarda görünen durum; söylenecek bir şey yoksa boş.</summary>
    public string Status { get; private set; } = "";

    public Uri? Notes => Found is { } found ? new Uri($"{Repo}/releases/tag/{found.Tag}") : null;

    /// <summary>Kendiliğinden kurmak için uygun an mı?</summary>
    public Func<bool> IsQuiet { get; init; } = () => true;

    /// <summary>Yeni sürüm sorulur; o an gösterilemiyorsa <c>false</c>.</summary>
    public Func<Version, bool> Ask { get; init; } = _ => false;

    /// <summary>Uygulamayı kapatır; <see cref="Finish"/> yenisini yerine koyup açar.</summary>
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
    }

    public async Task RunAsync()
    {
        if (!IsAvailable)
            return;
        await Task.Delay(_startDelay);
        // Yeni sürüm bir süre çalıştı; öncekine gerek kalmadı.
        Delete(Old);
        Delete(New);
        using var timer = new PeriodicTimer(_tick);
        do
        {
            await TickAsync();
        }
        while (await timer.WaitForNextTickAsync());
    }

    private async Task TickAsync()
    {
        var now = DateTimeOffset.Now;
        if (Busy || Mode == UpdateMode.Off)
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
            await DownloadAsync(found);
        else if (_state.ShouldAsk(now) && Ask(found.Version))
            Later();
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

    /// <summary>Bir gün sonra yeniden sorulur.</summary>
    public void Later() => Save(_state with { AskedTag = _state.Tag, Asked = DateTimeOffset.Now });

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
            Save(_state with { Checked = DateTimeOffset.Now, Tag = latest?.Version > Current ? latest!.Tag : null });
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

    private async Task<bool> DownloadAsync(AppRelease release)
    {
        Busy = true;
        Report(Texts.Format("update.downloading", ("version", release.Version)));
        string problem;
        try
        {
            using var stop = new CancellationTokenSource(DownloadTime);
            string address = $"{_files}/{release.Tag}/{ExeName}";
            string hash = await TextAsync(address + ".sha256", stop.Token), signature = await TextAsync(address + ".sig", stop.Token);
            await FileAsync(address, New, stop.Token);
            await Task.Run(() => Verify(hash, signature, release.Version), stop.Token);
            _ready = true;
            Report(Texts.Format("update.ready", ("version", release.Version)));
            return true;
        }
        catch (UpdateException e)
        {
            problem = e.Message;
            _retryAt = DateTimeOffset.Now + UpdateRules.CheckEvery;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            problem = Texts.Get("update.failed");
            _retryAt = DateTimeOffset.Now + TimeSpan.FromHours(1);
            FileLog.Write("update", $"Couldn't download the update: {(e as HttpRequestException)?.StatusCode?.ToString() ?? e.GetType().Name}");
        }
        finally
        {
            Busy = false;
        }
        Delete(New);
        Report(problem);
        return false;
    }

    private void Verify(string hash, string signature, Version offered)
    {
        var check = UpdateSignature.Verify(New, hash, signature, _key);
        var inside = UpdateRules.ParseProduct(FileVersionInfo.GetVersionInfo(New).ProductVersion);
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
    /// Uygulama kapanırken en son çağrılır. Tek exe, içindeki kitaplıkları çalışırken kendi dosyasından okur; dosya
    /// değiştikten sonra yapılacak iş kalmamalı.
    /// </summary>
    /// <param name="args">Kullanıcı kurdurduysa yeniden açılırken verilecekler.</param>
    public void Finish(string[] args)
    {
        if (!_ready)
            return;
        // Aşağıda gerekecek kitaplıklar şimdiden yüklensin.
        using var self = Process.GetCurrentProcess();
        var start = new ProcessStartInfo(_exe, args) { UseShellExecute = false };
        bool swapped = Swap();
        if (!_restart)
            return;
        try
        {
            Process.Start(start)?.Dispose();
        }
        catch (Win32Exception) when (swapped)
        {
            File.Move(Old, _exe, overwrite: true);
            Process.Start(start)?.Dispose();
        }
    }

    private bool Swap()
    {
        try
        {
            File.Move(_exe, Old, overwrite: true);
            try
            {
                File.Move(New, _exe);
            }
            catch
            {
                File.Move(Old, _exe);
                throw;
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("update", $"Couldn't replace the program: {e.GetType().Name}");
            Save(_state with { Checked = DateTimeOffset.Now, Tag = null }); // Her açılışta yeniden denenmesin.
            return false;
        }
    }

    private string New => _exe + ".new";

    private string Old => _exe + ".old";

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

    private void Report(string status)
    {
        Status = status;
        Changed?.Invoke();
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

    /// <summary>Eski kopya hâlâ kapanıyor olabilir; silinemezse sonraki açılışta silinir.</summary>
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
