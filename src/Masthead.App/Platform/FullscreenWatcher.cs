using System.Windows.Threading;
using Masthead.App.Logging;
using Masthead.Core.Display;
using Masthead.Core.State;

namespace Masthead.App.Platform;

/// <summary>
/// Ekranda tam ekran pencere veya oyun olup olmadığını izler. Yoklama yapmaz; konum olaylarını
/// yalnızca öndeki pencerenin (ve adayı gizleyen pencerenin) thread'inden dinler, çünkü genel
/// dinlenirse her fare hareketi olay üretir.
/// </summary>
internal sealed class FullscreenWatcher : IDisposable
{
    // Pencereler tam ekrana birkaç adımda geçer. Öteki ekrandan dönülen oyunun öne gelmesi ve çözünürlüğü
    // değiştirmesi saniyeler sürebilir, stil değişince de olay gelmez; bu yüzden giderek seyrelerek yeniden bakılır.
    private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan[] RecheckDelays = [.. new[] { 0.4, 0.6, 1, 2, 4 }.Select(TimeSpan.FromSeconds)];

    /// <summary>Bundan küçük pencere kullanıcıya görünmez; oyunların ve katmanların odak alan yardımcı pencereleri böyledir.</summary>
    private const int SmallestApp = 40;

    /// <summary>Ekranı kaplayıp gizlemeyenler; günlüğe bir kez yazılır.</summary>
    private static readonly HashSet<string> Passed = [];

    /// <summary>Tüm ekranı kaplayabilen ama uygulama olmayan kabuk pencereleri.</summary>
    private static readonly HashSet<string> ShellClasses =
    [
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "XamlExplorerHostIslandWindow",
        "MultitaskingViewFrame", "ForegroundStaging", "Windows.UI.Core.CoreWindow", "TopLevelWindowForOverflowXamlIsland",
    ];

    /// <summary>
    /// Lossless Scaling penceredeki oyunu, oyunun önünde duran ve tıklamayı geçiren kendi penceresiyle büyütür; öndeki pencere
    /// oyun olarak kalır. Bu pencereler (ikincisi kenarlardaki siyah bant) görünürken oyun ekranı kaplıyor demektir.
    /// </summary>
    private static readonly string[] ScalerClasses = ["LosslessScaling", "LosslessScalingBlk"];

    private const string ScalerTitle = "Lossless Scaling";

    private readonly Action<ScreenApp?> _changed;
    private readonly Action<bool> _coveredChanged;
    private readonly Action _windowsMoved;
    private readonly Func<ScreenInfo> _screen;
    private readonly Func<PixelRect, double, PixelRect> _area;
    private readonly NativeMethods.WinEventProc _callback;
    private readonly DispatcherTimer _settle = new() { Interval = SettleDelay };
    private readonly DispatcherTimer _recheck = new();
    private int _rechecks;
    private readonly nint _foregroundHook;
    private WindowWatch? _foreground, _hiding;
    private ScreenApp? _app;
    private uint _scaler;
    private nint _scalerHook;

    /// <param name="changed">Ekrandaki tam ekran program veya oyun; yoksa <c>null</c>.</param>
    /// <param name="screen">İzlenen ekran.</param>
    /// <param name="area">Monitör ve ölçeğinden, sözün duracağı yer.</param>
    /// <param name="coveredChanged">O yerde bir pencere var mı.</param>
    /// <param name="windowsMoved">Öndeki pencere değişti veya oynadı.</param>
    public FullscreenWatcher(Action<ScreenApp?> changed, Func<ScreenInfo> screen, Func<PixelRect, double, PixelRect> area, Action<bool> coveredChanged, Action windowsMoved)
    {
        _changed = changed;
        _screen = screen;
        _area = area;
        _coveredChanged = coveredChanged;
        _windowsMoved = windowsMoved;
        _callback = OnEvent;
        _settle.Tick += (_, _) => { _settle.Stop(); Evaluate(); };
        _recheck.Tick += (_, _) =>
        {
            Recheck(_rechecks + 1);
            WatchScaler();
            Evaluate();
        };
        _foregroundHook = NativeMethods.HookEvents(
            NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND, _callback);
        WatchScaler();
        Evaluate();
    }

    /// <summary>Büyütme başlayınca öndeki pencere değişmez; bu yüzden programın kendi pencereleri de izlenir.</summary>
    private void WatchScaler()
    {
        nint window = NativeMethods.FindWindowEx(0, 0, null, ScalerTitle);
        uint process = 0;
        if (window != 0)
            NativeMethods.GetWindowThreadProcessId(window, out process);
        if (process == 0 || process == _scaler)
            return;
        if (_scalerHook != 0)
            NativeMethods.UnhookWinEvent(_scalerHook);
        _scaler = process;
        _scalerHook = NativeMethods.HookEvents(NativeMethods.EVENT_OBJECT_DESTROY, NativeMethods.EVENT_OBJECT_HIDE, _callback, process);
    }

    private static nint ScalerOn(nint monitor)
    {
        foreach (string name in ScalerClasses)
        {
            nint window = 0;
            while ((window = NativeMethods.FindWindowEx(0, window, name, null)) != 0)
            {
                if (NativeMethods.IsWindowVisible(window) && NativeMethods.MonitorOf(window) == monitor)
                    return window;
            }
        }
        return 0;
    }

    private void Recheck(int step)
    {
        _recheck.Stop();
        _rechecks = step;
        if (step >= RecheckDelays.Length)
            return;
        _recheck.Interval = RecheckDelays[step];
        _recheck.Start();
    }

    /// <summary>Ada başka ekrana geçti.</summary>
    public void Refresh() => Evaluate();

    private void OnEvent(nint hook, uint evt, nint hwnd, int objectId, int childId, uint thread, uint time)
    {
        if (evt == NativeMethods.EVENT_SYSTEM_FOREGROUND)
        {
            Recheck(0);
            WatchScaler();
        }
        else if (objectId != NativeMethods.OBJID_WINDOW || (hook != _scalerHook && hwnd != _foreground?.Hwnd && hwnd != _hiding?.Hwnd))
        {
            return;
        }
        // Çalışıyorsa yeniden başlatılmaz: pencere sürüklenirken de en geç 120 ms'de bir bakılır.
        if (!_settle.IsEnabled)
            _settle.Start();
    }

    private void Evaluate()
    {
        _windowsMoved();
        var (monitor, bounds) = (_screen().Handle, _screen().Bounds);
        _coveredChanged(IsCovered(_area(bounds, _screen().Scale)));
        nint front = NativeMethods.GetForegroundWindow();
        nint scaler = ScalerOn(monitor);

        // Odak öteki monitörde veya kabuktaysa video veya oyun hâlâ açık olabilir.
        nint hiding = IsAppOn(front, monitor) && !(scaler != 0 && IsLeavingScaled(front)) ? front : _hiding?.Hwnd ?? 0;
        var app = hiding == 0 ? null : Read(hiding, bounds, scaler != 0);
        if (app is null)
            hiding = 0;
        // Oyunun penceresi bulunamasa da ekranı büyütülmüş oyun kaplıyor.
        uint scaling = 0;
        if (scaler != 0)
            NativeMethods.GetWindowThreadProcessId(scaler, out scaling);
        if (app is not null)
            app = app with { Scaler = scaling };
        else if (scaler != 0)
            app = new ScreenApp(_app is { Scaled: true } ? _app.Process : _scaler, _app is { Scaled: true } ? _app.Game : ScalerTitle, Scaled: true) { Scaler = scaling };

        if (app is { Game: { } game, Full: true, Scaled: false } && front == hiding)
            SetExclusive(game, NativeMethods.IsExclusive());

        Watch(ref _hiding, hiding, withLifetime: true);
        Watch(ref _foreground, front == hiding ? 0 : front, withLifetime: false);

        if (app == _app)
            return;
        var (before, last) = (_app, _app = app);
        if (last is not null && before is not null && last with { Window = before.Window } == before)
        {
            _changed(last); // Pencere yalnızca oynadı.
            return;
        }
        if (last is not null)
            FileLog.Write("fullscreen", $"{(last.Full ? "Hiding" : "Game in a window")}: program {NativeMethods.ProcessName(hiding)}, game {last.Game is not null}, scaled {last.Scaled}, class {NativeMethods.GetClassName(hiding)}, {ReadFacts(hiding)}");
        else
            FileLog.Write("fullscreen", $"Showing: in front {(front == 0 ? "nothing" : $"{NativeMethods.ProcessName(front)}, class {NativeMethods.GetClassName(front)}, {ReadFacts(front)}")}");
        _changed(last);
    }

    /// <summary>
    /// Ekrana tek başına çizen ("exclusive fullscreen") son oyunun adı; onun üstünde hiçbir pencere görünemez. Arayüz thread'inde okunur.
    /// </summary>
    public static string? Exclusive { get; private set; }

    private static void SetExclusive(string game, bool on)
    {
        if (on && Exclusive != game)
            FileLog.Write("fullscreen", "The game is in exclusive full screen, so nothing can appear over it");
        Exclusive = on ? game : Exclusive == game ? null : Exclusive;
    }

    private bool IsLeavingScaled(nint front)
    {
        if (_hiding is null || !NativeMethods.IsWindow(_hiding.Hwnd))
            return false;
        NativeMethods.GetWindowThreadProcessId(front, out uint process);
        return GameRule.IsStillScaled(_app, process, GameList.Contains(front, full: true));
    }

    /// <returns>Pencere ekranı kaplamıyor ve oyun da değilse <c>null</c>.</returns>
    private ScreenApp? Read(nint hwnd, PixelRect monitor, bool scaled)
    {
        bool full = IsFullscreen(hwnd, monitor);
        if (!full && (NativeMethods.MonitorOf(hwnd) != _screen().Handle || !NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd) || NativeMethods.IsCloaked(hwnd)
            || !NativeMethods.GetWindowRect(hwnd, out var bounds) || !GameRule.IsPlayable(bounds)))
            return null;
        bool game = GameList.Contains(hwnd, full, scaled);
        if (!full && !scaled && !game)
            return null;
        NativeMethods.GetWindowThreadProcessId(hwnd, out uint process);
        // Oyunların başlığı oynarken değişebilir; ilk ad kalır.
        string? name = !game ? null : _app is { Game: { } known } && _app.Process == process ? known
            : GameRule.Name(NativeMethods.GetTitle(hwnd), NativeMethods.ProcessName(hwnd));
        return new ScreenApp(process, name, full || scaled, scaled, full || scaled ? null : NativeMethods.ClientArea(hwnd));
    }

    private static bool IsCovered(PixelRect area)
    {
        nint hwnd = NativeMethods.GetTopWindow(0);
        // Pencereler gezilirken sıra değişebilir; sınır sonsuz döngüyü önler.
        for (int i = 0; hwnd != 0 && i < 2000; i++, hwnd = NativeMethods.GetWindow(hwnd, NativeMethods.GW_HWNDNEXT))
        {
            const nint overlay = NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
            if (NativeMethods.IsWindowVisible(hwnd) && !NativeMethods.IsIconic(hwnd)
                && (NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE) & overlay) == 0
                && NativeMethods.GetWindowRect(hwnd, out var rect) && rect.Intersects(area)
                && !NativeMethods.IsCloaked(hwnd) && !ShellClasses.Contains(NativeMethods.GetClassName(hwnd)))
                return true;
        }
        return false;
    }

    private static bool IsAppOn(nint hwnd, nint monitor)
    {
        if (hwnd == 0 || NativeMethods.MonitorOf(hwnd) != monitor || !NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsCloaked(hwnd)
            || !NativeMethods.IsIconic(hwnd) && NativeMethods.GetWindowRect(hwnd, out var rect) && (rect.Width < SmallestApp || rect.Height < SmallestApp))
            return false;
        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        return pid != Environment.ProcessId && !ShellClasses.Contains(NativeMethods.GetClassName(hwnd));
    }

    private static bool IsFullscreen(nint hwnd, PixelRect monitor)
    {
        if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd) || NativeMethods.IsCloaked(hwnd))
            return false;
        if (ReadFacts(hwnd) is not { } facts || !FullscreenRule.Covers(facts, monitor))
            return false;
        // Oyun listesine yalnızca pencerenin biçimi yetmeyince bakılır.
        if (FullscreenRule.IsFullscreen(facts, monitor) || FullscreenRule.IsFullscreen(facts with { IsGame = GameList.Contains(hwnd, full: true) }, monitor))
            return true;
        if (Passed.Count < 50 && Passed.Add($"{NativeMethods.GetClassName(hwnd)} {facts}"))
            FileLog.Write("fullscreen", $"Not hiding: program {NativeMethods.ProcessName(hwnd)}, class {NativeMethods.GetClassName(hwnd)}, {facts}");
        return false;
    }

    private static WindowFacts? ReadFacts(nint hwnd)
    {
        if (!NativeMethods.GetWindowRect(hwnd, out var rect))
            return null;
        nint style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE);
        return new WindowFacts(rect, NativeMethods.IsZoomed(hwnd),
            (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION,
            (style & NativeMethods.WS_THICKFRAME) != 0,
            (NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE) & NativeMethods.WS_EX_TRANSPARENT) != 0);
    }

    private void Watch(ref WindowWatch? watch, nint hwnd, bool withLifetime)
    {
        if ((watch?.Hwnd ?? 0) == hwnd)
            return;
        watch?.Dispose();
        watch = hwnd == 0 ? null : new WindowWatch(hwnd, _callback, withLifetime);
    }

    public void Dispose()
    {
        _settle.Stop();
        _recheck.Stop();
        NativeMethods.UnhookWinEvent(_foregroundHook);
        if (_scalerHook != 0)
            NativeMethods.UnhookWinEvent(_scalerHook);
        _foreground?.Dispose();
        _hiding?.Dispose();
        GC.KeepAlive(_callback);
    }

    private sealed class WindowWatch : IDisposable
    {
        private readonly nint _location, _lifetime;

        public WindowWatch(nint hwnd, NativeMethods.WinEventProc callback, bool withLifetime)
        {
            Hwnd = hwnd;
            uint tid = NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            // Süreç alınamazsa 0 genel dinleme demektir; o durumda hiç bağlanma.
            if (tid == 0 || pid == 0)
                return;
            _location = NativeMethods.HookEvents(
                NativeMethods.EVENT_OBJECT_LOCATIONCHANGE, NativeMethods.EVENT_OBJECT_LOCATIONCHANGE, callback, pid, tid);
            if (withLifetime)
                _lifetime = NativeMethods.HookEvents(
                    NativeMethods.EVENT_OBJECT_DESTROY, NativeMethods.EVENT_OBJECT_HIDE, callback, pid, tid);
        }

        public nint Hwnd { get; }

        public void Dispose()
        {
            if (_location != 0)
                NativeMethods.UnhookWinEvent(_location);
            if (_lifetime != 0)
                NativeMethods.UnhookWinEvent(_lifetime);
        }
    }
}
