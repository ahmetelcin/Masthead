using System.Collections.Concurrent;
using Masthead.Core.Content;
using Masthead.Core.State;

namespace Masthead.Core.Modules;

/// <summary>
/// Modülleri çalıştırır ve verilerini denetleyip adaya aktarır. Hata veren modül loglanır,
/// içerikleri silinir ve kapatılır; diğerleri çalışmaya devam eder.
/// </summary>
/// <param name="post">İşi arayüz thread'inde, sırasını koruyarak çalıştırır.</param>
public sealed class ModuleHost(
    IslandStateMachine state,
    Action<Action> post,
    Action<string, string, Exception?> log) : IAsyncDisposable
{
    public static readonly TimeSpan DefaultNotification = TimeSpan.FromSeconds(4);

    /// <summary>Bir modülün bir saniyede gönderebileceği ileti (yayın, bildirim, günlük); aşan kapatılır.</summary>
    public const int MaxPerSecond = 300;
    /// <summary>Bir modülün aynı anda yayında tutabileceği içerik.</summary>
    public const int MaxContents = 100;
    /// <summary>Bir modülün aynı anda gösterebileceği katman.</summary>
    public const int MaxOverlays = Plugins.PluginManifest.MaxOverlays;
    private const int MaxLogMessage = 1000;

    private static readonly TimeSpan MinNotification = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxNotification = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(2);

    private readonly IslandStateMachine _state = state;
    private readonly Action<Action> _post = post;
    private readonly Action<string, string, Exception?> _log = log;
    private readonly ConcurrentDictionary<string, Runner> _runners = new(StringComparer.Ordinal);
    private bool _panelOpen;

    /// <summary>Modül hata verdiği için kapatıldı. Arayüz thread'inde gelir.</summary>
    public event Action<string, Exception>? Faulted;

    private IReadOnlyCollection<ClosedSlot> _slots = [];

    /// <summary>(modül, ayar) açık mı?</summary>
    public Func<string, string, bool> Settings { get; init; } = (_, _) => true;

    /// <summary>(modül, ayar) için seçili seçenek.</summary>
    public Func<string, string, string?> Choices { get; init; } = (_, _) => null;

    /// <summary>Tam ekran bir oyun açık mı? Her thread'den sorulur.</summary>
    public Func<bool> InGame { get; init; } = () => false;

    public Func<uint> GameProcess { get; init; } = () => 0;

    public Func<uint> ScalerProcess { get; init; } = () => 0;

    /// <summary>Katman gösterildi veya yenilendi; <c>null</c> ise kaldırıldı. Arayüz thread'inde gelir.</summary>
    public event Action<ContentKey, IslandOverlay?>? OverlayChanged;

    public void Start(IIslandModule module)
    {
        string id;
        try
        {
            id = module.Id;
        }
        catch (Exception e)
        {
            _log(module.GetType().Name, "Couldn't read the module id", e);
            return;
        }

        var runner = new Runner(this, module, id);
        if (_runners.TryAdd(id, runner))
        {
            runner.Start();
            runner.SetSlots(_slots);
            if (_panelOpen)
                runner.SetPanelOpen(true);
        }
        else
            _log(id, "A module with the same id is already running", null);
    }

    public bool IsRunning(string moduleId) => _runners.ContainsKey(moduleId);

    public void InvokeAction(ContentKey key, string actionId)
    {
        if (_runners.TryGetValue(key.ModuleId, out var runner))
            runner.InvokeAction(key.ContentId, actionId);
    }

    public void SubmitReply(ContentKey key, string replyId, string text)
    {
        if (_runners.TryGetValue(key.ModuleId, out var runner))
            runner.SubmitReply(key.ContentId, replyId, text);
    }

    public void ChangeSlider(ContentKey key, string sliderId, double value)
    {
        if (_runners.TryGetValue(key.ModuleId, out var runner))
            runner.ChangeSlider(key.ContentId, sliderId, value);
    }

    public void Seek(ContentKey key, TimeSpan position)
    {
        if (_runners.TryGetValue(key.ModuleId, out var runner))
            runner.Seek(key.ContentId, position);
    }

    /// <summary>Modülün bir ayarı değişti; kendi yenileme sırasını beklemesin.</summary>
    public void ChangeSettings(string moduleId)
    {
        if (_runners.TryGetValue(moduleId, out var runner))
            runner.ChangeSettings();
    }

    public void SetPanelOpen(bool open)
    {
        _panelOpen = open;
        foreach (var runner in _runners.Values)
            runner.SetPanelOpen(open);
    }

    public void SetSlots(IReadOnlyCollection<ClosedSlot> slots)
    {
        _slots = slots;
        foreach (var runner in _runners.Values)
            runner.SetSlots(slots);
    }

    public Task StopAsync(string moduleId) =>
        _runners.TryGetValue(moduleId, out var runner) ? runner.StopAsync() : Task.CompletedTask;

    public async ValueTask DisposeAsync() =>
        await Task.WhenAll(_runners.Values.Select(r => r.StopAsync())).ConfigureAwait(false);

    private sealed class Runner(ModuleHost host, IIslandModule module, string id) : IIslandContext
    {
        private readonly CancellationTokenSource _cts = new();
        private readonly LatestWorkQueue _values = new();
        private readonly HashSet<string> _published = new(StringComparer.Ordinal);
        /// <summary>Yalnızca arayüz thread'inden kullanılır.</summary>
        private readonly HashSet<string> _overlays = new(StringComparer.Ordinal);
        private long _second;
        private int _stopped, _sent;

        /// <summary>Çok hızlı gönderen modül arayüzü meşgul etmesin; kapatılması öteki hatalarla aynı yoldan olur.</summary>
        private bool Allowed()
        {
            if (_stopped != 0)
                return false;
            lock (_published)
            {
                long now = Environment.TickCount64;
                if (now - _second >= 1000)
                    (_second, _sent) = (now, 0);
                if (++_sent <= MaxPerSecond)
                    return true;
                if (_sent == MaxPerSecond + 1)
                    _ = Task.Run(() => Guard("Messages", () => throw new Plugins.PluginException(Languages.Texts.Get("module.tooMany"))));
                return false;
            }
        }

        /// <returns>Temizlenmiş içerik; bozuksa <c>null</c>. Listesi okunurken hata veren içerik modülü de adayı da düşürmez.</returns>
        private IslandContent? Check(IslandContent content)
        {
            try
            {
                if (ContentRules.Normalize(content) is { } valid)
                    return valid;
                host._log(id, "Ignored content with an invalid id", null);
            }
            catch (Exception e)
            {
                host._log(id, $"Ignored broken content: {e.GetType().Name}", null);
            }
            return null;
        }

        // Modül kodu hep havuzda çalışır: içinde beklese bile arayüzü dondurmaz.
        public void Start() => _ = Task.Run(() => Guard("StartAsync", () => module.StartAsync(this, _cts.Token)));

        public void InvokeAction(string contentId, string actionId)
        {
            if (_stopped == 0)
                _ = Task.Run(() => Guard("OnActionAsync", () => module.OnActionAsync(contentId, actionId, _cts.Token)));
        }

        public void SubmitReply(string contentId, string replyId, string text)
        {
            if (_stopped == 0)
                _ = Task.Run(() => Guard("OnReplyAsync", () => module.OnReplyAsync(contentId, replyId, text, _cts.Token)));
        }

        public void ChangeSlider(string contentId, string sliderId, double value) =>
            PostValue((contentId, sliderId), "OnSliderAsync", () => module.OnSliderAsync(contentId, sliderId, value, _cts.Token));

        public void Seek(string contentId, TimeSpan position) =>
            PostValue(contentId, "OnSeekAsync", () => module.OnSeekAsync(contentId, position, _cts.Token));

        public void SetPanelOpen(bool open) =>
            PostValue(typeof(IslandMode), "OnPanelAsync", () => module.OnPanelAsync(open, _cts.Token));

        public void ChangeSettings() =>
            PostValue(nameof(ChangeSettings), "OnSettingsAsync", () => module.OnSettingsAsync(_cts.Token));

        public void SetSlots(IReadOnlyCollection<ClosedSlot> slots) =>
            PostValue(typeof(ClosedSlot), "OnSlotsAsync", () => module.OnSlotsAsync(slots, _cts.Token));

        private void PostValue(object key, string step, Func<Task> run) =>
            _values.Post(key, () => _stopped == 0 ? Guard(step, run) : Task.CompletedTask);

        private async Task Guard(string step, Func<Task> run)
        {
            try
            {
                await run().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_stopped != 0)
            {
            }
            catch (Exception e)
            {
                host._log(id, $"{step} failed, stopping the module", e);
                bool first = Interlocked.Exchange(ref _stopped, 1) == 0;
                var stop = first ? CloseAsync() : Task.CompletedTask;
                // Kapanırken çıkan ikinci hata, asıl nedenin yerine geçmesin.
                if (first)
                    host._post(() => host.Faulted?.Invoke(id, e));
                await stop.ConfigureAwait(false);
            }
        }

        public Task StopAsync() => Interlocked.Exchange(ref _stopped, 1) == 0 ? CloseAsync() : Task.CompletedTask;

        private async Task CloseAsync()
        {
            host._runners.TryRemove(new(id, this));
            // Daha önce sıraya girmiş yayınlar Send içindeki denetimle elenir.
            host._post(() =>
            {
                host._state.RemoveModule(id);
                foreach (string overlay in _overlays)
                    host.OverlayChanged?.Invoke(new(id, overlay), null);
                _overlays.Clear();
            });
            try
            {
                await _cts.CancelAsync().ConfigureAwait(false);
                await Task.Run(() => module.DisposeAsync().AsTask()).WaitAsync(DisposeTimeout).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                host._log(id, "The module failed while stopping", e);
            }
        }

        public void Publish(IslandContent content)
        {
            if (!Allowed() || Check(content) is not { } valid)
                return;
            lock (_published)
            {
                if (_published.Count >= MaxContents && !_published.Contains(valid.Id))
                {
                    host._log(id, $"Ignored content: more than {MaxContents} at once", null);
                    return;
                }
                _published.Add(valid.Id);
            }
            // Arayüz kuyruğunda geçen süre konumu geciktirmesin diye an burada alınır.
            var entry = new ContentEntry(new ContentKey(id, valid.Id), valid, TimeProvider.System.GetTimestamp());
            Send(() => host._state.Publish(entry));
        }

        public void Remove(string contentId)
        {
            if (contentId is null || !Allowed())
                return;
            lock (_published)
                _published.Remove(contentId);
            Send(() => host._state.Remove(new ContentKey(id, contentId)));
        }

        public void Notify(IslandContent content, TimeSpan? duration = null, bool transient = false, bool dropWhenHidden = false)
        {
            if (!Allowed() || Check(content) is not { } valid)
                return;
            var time = duration ?? DefaultNotification;
            time = time < MinNotification ? MinNotification : time > MaxNotification ? MaxNotification : time;
            var entry = new NotificationEntry(new ContentKey(id, valid.Id), valid, time, TimeProvider.System.GetTimestamp());
            Send(() => host._state.Notify(entry, transient, dropWhenHidden));
        }

        public bool IsOn(string setting) => host.Settings(id, setting);

        public string? Choice(string setting) => host.Choices(id, setting);

        public bool InGame => host.InGame();

        public uint GameProcess => host.GameProcess();

        public uint ScalerProcess => host.ScalerProcess();

        public void ShowOverlay(IslandOverlay overlay)
        {
            if (!Allowed())
                return;
            IslandOverlay? valid = null;
            try
            {
                valid = ContentRules.NormalizeOverlay(overlay);
            }
            catch (Exception e)
            {
                host._log(id, $"Ignored a broken overlay: {e.GetType().Name}", null);
                return;
            }
            if (valid is null)
            {
                // Gösterecek satırı kalmayan tablo ekranda eski hâliyle durmasın.
                if (overlay?.Id is { } empty)
                    HideOverlay(empty);
                return;
            }
            Send(() =>
            {
                if (_overlays.Contains(valid.Id) || _overlays.Count < MaxOverlays && _overlays.Add(valid.Id))
                    host.OverlayChanged?.Invoke(new(id, valid.Id), valid);
            });
        }

        public void HideOverlay(string overlay)
        {
            if (overlay is null || !Allowed())
                return;
            Send(() =>
            {
                if (_overlays.Remove(overlay))
                    host.OverlayChanged?.Invoke(new(id, overlay), null);
            });
        }

        public void Log(string message, Exception? error = null)
        {
            if (Allowed())
                host._log(id, message is { Length: > MaxLogMessage } ? message[..MaxLogMessage] + "…" : message ?? "", error);
        }

        private void Send(Action action)
        {
            if (_stopped != 0)
                return;
            host._post(() =>
            {
                if (_stopped == 0)
                    action();
            });
        }
    }
}
