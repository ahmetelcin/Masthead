using System.Windows;
using System.Windows.Threading;
using Masthead.App.Platform;
using Masthead.Core.Display;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Adanın durduğu ekranlar. İlk pencere hep durur ve ekran değiştirir; ötekiler yalnızca "bütün ekranlar"da açılır.</summary>
internal sealed class IslandScreens
{
    /// <summary>
    /// Fare bu arayla iki kez aynı yeni ekranda görülürse ada oraya geçer; yoldan geçerken oynamaz.
    /// "Anında" seçiliyken bir kez yeter. Oyun açıkken daha seyrek bakılır.
    /// </summary>
    private TimeSpan FollowCheck => TimeSpan.FromMilliseconds((Choice.Speed, Play.IsPlaying) switch
    {
        (FollowSpeed.Calm, false) => 80, (FollowSpeed.Calm, true) => 250,
        (FollowSpeed.Fast, false) => 40, (FollowSpeed.Fast, true) => 90,
        (_, false) => 30, _ => 60,
    });

    private readonly IslandStateMachine _state;
    private readonly Func<IslandWindow> _create;
    private readonly Func<IReadOnlyList<ScreenInfo>> _read;
    private readonly Func<(int X, int Y)> _mouse;
    private readonly bool _testing, _watch;
    private readonly List<IslandController> _islands = [];
    private readonly DispatcherTimer _follow = new(DispatcherPriority.Background);
    /// <summary>Tam ekran, ada o ekranda olmasa da izlenir: ada oraya ne zaman dönebileceğini bilsin.</summary>
    private readonly Dictionary<string, Watch> _watches = [];
    /// <summary>Adanın gizlendiği ekranlar.</summary>
    private readonly HashSet<string> _blocked = [], _covered = [];
    /// <summary>Oyun moduna geçildiğini yazan ekran; ada orada yazı bitince gizlenir.</summary>
    private string? _announcing;
    private readonly DispatcherTimer _announced = new() { Interval = GameNotice.Time };
    private string? _next;
    /// <summary>Oyun olmasa adanın duracağı ekran.</summary>
    private string? _home;
    /// <summary>Bundan sonrakiler yalnızca oyunun üstünde bildirim gösterir.</summary>
    private int _picked = 1;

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
        _follow.Interval = FollowCheck;
        _follow.Tick += (_, _) => Follow();
        _announced.Tick += (_, _) =>
        {
            _announced.Stop();
            _announcing = null;
            _state.Remove(GameNotice.Build(on: true, null).Key);
            Reconsider();
        };
        _ = new IslandTimers(state);
        Available = read();
        // Ekran hiç yoksa (ör. uyanırken) pencere yine kurulur; ekran gelince yerine geçer.
        var picked = Pick();
        Active = Add(picked.Count > 0 ? picked[0] : new ScreenInfo("", 0, 0, new(0, 0, 1920, 1080), 1, true));
        Active.Window.DisplayChanged += Arrange;
        Arrange();
        state.GameOptionsChanged += () =>
        {
            FindBlocked();
            Arrange();
        };
        GameList.Changed += () =>
        {
            foreach (var screen in _watches.Values)
                screen.Watcher?.Refresh();
        };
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
        _follow.Interval = FollowCheck;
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

    public GamePlay Play { get; } = new();

    /// <summary>Tam ekran program veya oyun olan ekranların kimlikleri.</summary>
    public IReadOnlySet<string> Playing => Play.Apps.Keys.ToHashSet();

    /// <summary>Oyun yüzünden ada bu ekranda nasıl durmalı?</summary>
    public GameIsland IslandOn(ScreenInfo screen) => Play.Island(screen.Id, _state.GameOptions);

    public bool IsAnnouncing(ScreenInfo screen) => _announcing == screen.Id;

    /// <summary>Bu ekranda başka bir program oyunu büyütüyor.</summary>
    public bool IsScaled(ScreenInfo screen) => Play.Apps.GetValueOrDefault(screen.Id) is { Scaled: true };

    private bool IsBlocked(ScreenInfo screen) => _blocked.Contains(screen.Id);

    /// <summary>Oyun olmasa adanın duracağı ekran.</summary>
    public string? HomeId => _home;

    /// <summary>Ada oyun yüzünden öteki ekrana geçti; bu, oyunun ekranında bildirim için kalandır.</summary>
    public bool IsExtra(IslandController island) => _islands.IndexOf(island) >= _picked;

    /// <summary>İzin verilen bildirimler oyunun ekranında görünüyor, ötekilerde görünmemeli.</summary>
    public bool ShowsOnlyInGame => _state.GameOptions.OnlyThere && _home is not null && _blocked.Contains(_home) && _islands.Exists(i => i.Screen.Id == _home);

    /// <summary>Bu ekranda kapalı adanın çevresinde bir pencere var.</summary>
    public bool IsCovered(ScreenInfo screen) => _covered.Contains(screen.Id);

    /// <summary>Bir ekranda tam ekran program veya oyun açıldı, değişti veya kapandı.</summary>
    internal void SetApp(string id, ScreenApp? app)
    {
        var before = Play.Apps.GetValueOrDefault(id);
        if (!Play.Set(id, app))
            return;
        if (before is not null && app is not null && app with { Window = before.Window } == before)
        {
            PlayChanged?.Invoke();
            return;
        }
        if (Play.Tells(app, _state.GameOptions))
            Announce(id, on: true, app!.Game);
        Reconsider();
    }

    /// <summary>Kullanıcı oyun modunu açtı veya kapattı.</summary>
    public void ToggleGame()
    {
        // Oyun yokken ada o an durduğu ekranda sayılır.
        string screen = Play.Apps.FirstOrDefault(a => a.Value.Game is not null).Key ?? Home()?.Id ?? Main.Screen.Id;
        bool on = Play.Toggle(_state.GameOptions, screen);
        Announce(screen, on, Play.Game?.Game);
        Reconsider();
    }

    /// <summary>Gizlenecek ada önce nedenini yazar. Oyunun ekranında ada yoksa yazı adanın durduğu yerde çıkar.</summary>
    private void Announce(string id, bool on, string? game)
    {
        _announced.Stop();
        _announcing = null;
        if (on && Play.Island(id, _state.GameOptions) == GameIsland.Hidden && _islands.Exists(i => i.Screen.Id == id && !IsExtra(i)) && !_blocked.Contains(id))
        {
            _announcing = id;
            _announced.Start();
        }
        // Açık adada kısa yazı görünmez.
        if (on && Active.Screen.Id == id && Play.Island(id, _state.GameOptions) != GameIsland.Normal)
            _state.Close();
        _state.Notify(GameNotice.Build(on, game), transient: true);
    }

    /// <returns>Adanın yeni gizlendiği ekranlar.</returns>
    private string[] FindBlocked()
    {
        string[] hidden = [.. Available.Select(s => s.Id).Where(id => id != _announcing && Play.Island(id, _state.GameOptions) == GameIsland.Hidden)];
        string[] added = [.. hidden.Where(id => !_blocked.Contains(id))];
        _blocked.Clear();
        _blocked.UnionWith(hidden);
        return added;
    }

    private void Reconsider()
    {
        string[] added = FindBlocked();
        if (added.Contains(Active.Screen.Id) || IslandOn(Active.Screen) == GameIsland.Slim && _state.Current.Mode == IslandMode.Expanded)
            _state.Close();
        if (_state.GameOptions.OnlyThere && Home()?.Id is { } home && added.Contains(home))
        {
            Arrange();
            return;
        }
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

    /// <summary>Oynanan oyun, tam ekran program veya oyun modu değişti.</summary>
    public event Action? PlayChanged;

    /// <summary>Bir ekrandaki tam ekran pencere öteki ekrandaki adayı etkilemez.</summary>
    private void UpdateHidden()
    {
        _state.SetCovered(_islands.Take(_picked).All(i => IsCovered(i.Screen)));
        PlayChanged?.Invoke();
        var check = FollowCheck;
        if (_follow.Interval != check)
            _follow.Interval = check;
        _state.SetHidden(HideReasons.Fullscreen, _islands.Take(_picked).All(i => IsBlocked(i.Screen)));
        foreach (var island in _islands)
            island.Refresh();
    }

    private void WatchScreens()
    {
        foreach (string gone in _watches.Keys.Where(id => Available.All(s => s.Id != id)).ToArray())
        {
            _watches[gone].Watcher?.Dispose();
            _watches.Remove(gone);
            Play.Set(gone, null);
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
            watch.Watcher = new FullscreenWatcher(app => SetApp(screen.Id, app), () => watch.Screen,
                // Sözün durabileceği bant: üst orta, kapalı adanın altı ve iki yanı.
                (bounds, scale) => IslandPlacement.TopCenter(bounds, scale, 700, 76),
                covered => SetCovered(screen.Id, covered),
                () => _islands.Find(i => i.Screen.Id == screen.Id)?.Window.KeepOnTop());
        }
    }

    private ScreenInfo? Home() => Choice.Home(Available, _mouse(), _islands.Count > 0 ? Main.Screen.Id : null);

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
            _picked = picked.Count;
            var home = Home();
            _home = home?.Id;
            if (_state.GameOptions.OnlyThere && home is not null && IsBlocked(home) && picked.All(s => s.Id != home.Id))
                picked = [.. picked, home];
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
        // Çoğu zaman fare zaten adanın ekranındadır; gerisine bakmaya gerek yok.
        if (Choice.Mode == ScreenMode.Mouse && !IsBlocked(Main.Screen) && _mouse() is var (x, y) && Main.Screen.Bounds.Contains(x, y))
        {
            _next = null;
            return;
        }
        // Açık ada kullanılırken yer değiştirmesin.
        string? next = _state.Current.Mode == IslandMode.Expanded || Pick() is not [var screen] || screen.Id == Main.Screen.Id ? null : screen.Id;
        if (next is not null && (next == _next || Choice.Speed == FollowSpeed.Instant))
            Arrange();
        else if (next is null && Choice.Mode != ScreenMode.Mouse && Pick() is [var home] && home.Id == Main.Screen.Id)
            _follow.Stop();
        else
            _next = next;
    }

    public void Close()
    {
        _follow.Stop();
        _announced.Stop();
        foreach (var watch in _watches.Values)
            watch.Watcher?.Dispose();
        foreach (var island in _islands)
            island.Dispose();
    }
}
