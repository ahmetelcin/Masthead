using System.Windows;
using System.Windows.Threading;
using Masthead.App.Platform;
using Masthead.Core.Display;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Adanın durduğu ekranlar. İlk pencere hep durur ve ekran değiştirir; ötekiler yalnızca "bütün ekranlar"da açılır.</summary>
internal sealed class IslandScreens
{
    /// <summary>Fare bu arayla iki kez aynı yeni ekranda görülürse ada oraya geçer; yoldan geçerken oynamaz.</summary>
    private static readonly TimeSpan FollowCheck = TimeSpan.FromMilliseconds(250);

    private readonly IslandStateMachine _state;
    private readonly Func<IslandWindow> _create;
    private readonly Func<IReadOnlyList<ScreenInfo>> _read;
    private readonly Func<(int X, int Y)> _mouse;
    private readonly bool _testing, _watch;
    private readonly List<IslandController> _islands = [];
    private readonly DispatcherTimer _follow = new(DispatcherPriority.Background) { Interval = FollowCheck };
    /// <summary>Tam ekran, ada o ekranda olmasa da izlenir: ada oraya ne zaman dönebileceğini bilsin.</summary>
    private readonly Dictionary<string, Watch> _watches = [];
    private readonly HashSet<string> _blocked = [], _covered = [];
    private string? _next;

    private sealed class Watch(ScreenInfo screen)
    {
        public ScreenInfo Screen { get; set; } = screen;
        public FullscreenWatcher? Watcher { get; set; }
    }

    /// <param name="watch">Tam ekran pencereler izlensin.</param>
    public IslandScreens(IslandStateMachine state, ScreenChoice choice, Func<IslandWindow> create, Func<IReadOnlyList<ScreenInfo>> read,
        Func<(int X, int Y)> mouse, bool testing, bool watch)
    {
        (_state, Choice, _create, _read, _mouse, _testing, _watch) = (state, choice, create, read, mouse, testing, watch);
        _follow.Tick += (_, _) => Follow();
        _ = new IslandTimers(state);
        Available = read();
        // Ekran hiç yoksa (ör. uyanırken) pencere yine kurulur; ekran gelince yerine geçer.
        var picked = Pick();
        Active = Add(picked.Count > 0 ? picked[0] : new ScreenInfo("", 0, 0, new(0, 0, 1920, 1080), 1, true));
        Active.Window.DisplayChanged += Arrange;
        Arrange();
    }

    public ScreenChoice Choice { get; private set; }

    /// <summary>Bağlı ekranlar.</summary>
    public IReadOnlyList<ScreenInfo> Available { get; private set; }

    /// <summary>Hep duran pencerenin adası.</summary>
    public IslandController Main => _islands[0];

    public IslandController Last => _islands[^1];

    public IReadOnlyList<IslandController> Islands => _islands;

    /// <summary>Farenin son geldiği ada; açılınca yalnızca o açılır.</summary>
    public IslandController Active { get; private set; }

    /// <summary>Kullanıcı başka bir seçim yaptı.</summary>
    public event Action? Changed;

    /// <summary>Bağlı ekranlar değişti.</summary>
    public event Action? AvailableChanged;

    /// <summary>Yeni bir ekranda ada açıldı; baştan açılanlar için verilmez, onlar <see cref="Islands"/> içindedir.</summary>
    public event Action<IslandController>? Added;

    public void Set(ScreenChoice choice)
    {
        if (choice == Choice)
            return;
        Choice = choice;
        Arrange();
        Changed?.Invoke();
    }

    /// <summary>Görünüm değişti; bütün adalar yeniden çizilir.</summary>
    public void Refresh()
    {
        foreach (var island in _islands)
            island.Refresh();
    }

    public void Activate(IslandController island)
    {
        if (Active == island)
            return;
        var before = Active;
        Active = island;
        before.Refresh();
        island.Refresh();
    }

    /// <summary>Bu ekranda tam ekran bir pencere var.</summary>
    public bool IsBlocked(ScreenInfo screen) => _blocked.Contains(screen.Id);

    /// <summary>Bu ekranda kapalı adanın çevresinde bir pencere var.</summary>
    public bool IsCovered(ScreenInfo screen) => _covered.Contains(screen.Id);

    /// <summary>Bir ekranda tam ekran pencere açıldı veya kapandı.</summary>
    internal void SetBlocked(string id, bool blocked)
    {
        if (!(blocked ? _blocked.Add(id) : _blocked.Remove(id)))
            return;
        if (blocked && Active.Screen.Id == id)
            _state.Close();
        if (Choice.Fallback && Pick() is [var target] && target.Id != Main.Screen.Id)
        {
            // Kaplanan ekrandan hemen çıkılır; geri dönüş, açık ada kapanana kadar bekler.
            if (IsBlocked(Main.Screen))
                Arrange();
            else
                _follow.Start();
        }
        UpdateHidden();
    }

    private void SetCovered(string id, bool covered)
    {
        if (covered ? _covered.Add(id) : _covered.Remove(id))
            UpdateHidden();
    }

    /// <summary>Bir ekranda tam ekran program var veya artık yok.</summary>
    public event Action<bool>? BlockedChanged;

    /// <summary>Bir ekrandaki tam ekran pencere öteki ekrandaki adayı etkilemez.</summary>
    private void UpdateHidden()
    {
        _state.SetCovered(_islands.TrueForAll(i => IsCovered(i.Screen)));
        BlockedChanged?.Invoke(_blocked.Count > 0);
        _state.SetHidden(HideReasons.Fullscreen, _islands.TrueForAll(i => IsBlocked(i.Screen)));
        foreach (var island in _islands)
            island.Refresh();
    }

    private void WatchScreens()
    {
        foreach (string gone in _watches.Keys.Where(id => Available.All(s => s.Id != id)).ToArray())
        {
            _watches[gone].Watcher?.Dispose();
            _watches.Remove(gone);
            _blocked.Remove(gone);
            _covered.Remove(gone);
        }
        foreach (var screen in Available)
        {
            if (_watches.TryGetValue(screen.Id, out var known))
            {
                bool changed = known.Screen != screen;
                known.Screen = screen;
                if (changed)
                    known.Watcher?.Refresh();
                continue;
            }
            var watch = _watches[screen.Id] = new Watch(screen);
            watch.Watcher = new FullscreenWatcher(blocked => SetBlocked(screen.Id, blocked), () => watch.Screen,
                // Sözün durabileceği bant: üst orta, kapalı adanın altı ve iki yanı.
                (bounds, scale) => IslandPlacement.TopCenter(bounds, scale, 700, 76),
                covered => SetCovered(screen.Id, covered),
                () => _islands.Find(i => i.Screen.Id == screen.Id)?.Window.KeepOnTop());
        }
    }

    private IReadOnlyList<ScreenInfo> Pick() => Choice.Pick(Available, _mouse(), _islands.Count > 0 ? Main.Screen.Id : null, _blocked);

    private void Arrange()
    {
        var before = Available;
        Available = _read();
        if (_watch)
            WatchScreens();
        var picked = Pick();
        if (picked.Count > 0)
        {
            while (_islands.Count > picked.Count)
            {
                var gone = _islands[^1];
                if (Active == gone)
                {
                    _state.Close();
                    Active = Main;
                }
                _islands.RemoveAt(_islands.Count - 1);
                gone.Dispose();
            }
            for (int i = 0; i < _islands.Count; i++)
                _islands[i].MoveTo(picked[i], slide: Available.Any(s => s.Id == _islands[i].Screen.Id));
            while (_islands.Count < picked.Count)
            {
                // Ayrı satırda: dinleyen yokken "?." içindeki Add çağrılmaz, döngü bitmezdi.
                var island = Add(picked[_islands.Count]);
                Added?.Invoke(island);
            }
            UpdateHidden();
        }
        _next = null;
        _follow.IsEnabled = Choice.Mode == ScreenMode.Mouse && Available.Count > 1;
        if (!Available.SequenceEqual(before))
            AvailableChanged?.Invoke();
    }

    private IslandController Add(ScreenInfo screen)
    {
        var island = new IslandController(_state, this, _create(), screen, _testing);
        _islands.Add(island);
        island.Refresh();
        return island;
    }

    private void Follow()
    {
        // Açık ada kullanılırken yer değiştirmesin.
        string? next = _state.Current.Mode == IslandMode.Expanded || Pick() is not [var screen] || screen.Id == Main.Screen.Id ? null : screen.Id;
        if (next is not null && next == _next)
            Arrange();
        else if (next is null && Choice.Mode != ScreenMode.Mouse && Pick() is [var home] && home.Id == Main.Screen.Id)
            _follow.Stop();
        else
            _next = next;
    }

    public void Close()
    {
        _follow.Stop();
        foreach (var watch in _watches.Values)
            watch.Watcher?.Dispose();
        foreach (var island in _islands)
            island.Dispose();
    }
}
