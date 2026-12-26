using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Masthead.Core.Content;
using Masthead.Core.State;

namespace Masthead.App.Platform;

/// <summary>
/// Adaya bırakılan ve adadan sürüklenen dosyalar. Dosya adanın üstüne gelince ada raf sayfasıyla açılır.
/// Yalnızca dosyanın yeri alınır; taşımayı veya kopyalamayı bırakılan program yapar.
/// </summary>
internal sealed partial class FileDrops
{
    /// <summary>Hap büyürken veya kenarında gezinirken ada açılıp kapanmasın.</summary>
    private static readonly TimeSpan LeaveDelay = TimeSpan.FromMilliseconds(350);
    /// <summary>Bırakılanın listeye girdiği görülsün.</summary>
    private static readonly TimeSpan ShowDelay = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Sayfa değişirken WPF altındaki öğeyi kaybeder ve "gitti" olayını hiç vermeyebilir; ada açık kalmasın diye
    /// imlece ara sıra bakılır.
    /// </summary>
    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(1);

    private static bool _dragsOut;

    private readonly DispatcherTimer _close = new();
    private IslandStateMachine? _state;
    private Window? _at;
    private bool _over, _watching;

    /// <summary>Raf kapalıysa ada dosya kabul etmez.</summary>
    public volatile bool Enabled;

    /// <summary>Arayüz thread'inde: dosya adanın üstüne geldi veya gitti.</summary>
    public event Action<bool>? Hovering;

    /// <summary>Arayüz thread'inde: dosyaların tam yolları.</summary>
    public event Action<IReadOnlyList<string>>? Dropped;

    public FileDrops() => _close.Tick += (_, _) =>
    {
        if (!_watching || _at is not { } window || !IsCursorOver(new WindowInteropHelper(window).Handle))
            Leave();
    };

    private void Leave()
    {
        _close.Stop();
        if (_over)
            Hovering?.Invoke(_over = false);
        _state?.SetDropping(null);
    }

    /// <summary>Her ekrandaki ada penceresi için bir kez.</summary>
    /// <param name="page">Dosya üstteyken gösterilecek sayfa.</param>
    /// <param name="passThrough">Ekrandaki yer ve Ctrl basılı mı; ada sürükleneni alttakine geçiriyorsa <c>true</c>.</param>
    /// <param name="activate">Dosya bu pencerenin üstünde; açılan ada o olsun.</param>
    public void Attach(Window window, IslandStateMachine state, ContentKey page, Func<int, int, bool, bool> passThrough, Action activate)
    {
        _state = state;
        window.AllowDrop = true;
        window.DragEnter += OnOver;
        window.DragOver += OnOver;
        window.DragLeave += (_, _) => CloseAfter(LeaveDelay);
        window.Drop += (_, e) =>
        {
            e.Handled = true;
            e.Effects = Passes(e) ? DragDropEffects.None : Accept(e);
            if (e.Effects == DragDropEffects.None)
                return;
            _over = false;
            Hovering?.Invoke(false);
            if (Read(e.Data) is { Length: > 0 } paths)
                Dropped?.Invoke(paths);
            CloseAfter(ShowDelay);
        };
        // Sürüklerken fare ve klavye olayları gelmez; Ctrl'yi yalnızca sürüklemenin kendisi söyler.
        bool Passes(DragEventArgs e)
        {
            if (_dragsOut)
                return false;
            bool ctrl = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey) && !e.KeyStates.HasFlag(DragDropKeyStates.AltKey);
            var at = window.PointToScreen(e.GetPosition(window));
            if (!passThrough((int)at.X, (int)at.Y, ctrl))
                return false;
            Leave();
            return true;
        }

        void OnOver(object sender, DragEventArgs e)
        {
            e.Handled = true;
            e.Effects = Passes(e) ? DragDropEffects.None : Accept(e);
            if (e.Effects == DragDropEffects.None)
                return;
            CloseAfter(WatchInterval);
            _watching = true;
            _at = window;
            activate();
            if (_over)
                return;
            _over = true;
            Hovering?.Invoke(true);
            // Sayfa da sıraya girerek yayınlanır; ada ondan sonra açılır.
            window.Dispatcher.BeginInvoke(() =>
            {
                if (_over)
                    state.SetDropping(page);
            });
        }
    }

    private void CloseAfter(TimeSpan delay)
    {
        _watching = false;
        _close.Stop();
        _close.Interval = delay;
        _close.Start();
    }

    private DragDropEffects Accept(DragEventArgs e) => !Enabled || _dragsOut || !e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.None
        // Taşıma hiç kabul edilmez: kaynak program dosyayı silerdi.
        : e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link
        : e.AllowedEffects & DragDropEffects.Copy;

    private static string[]? Read(IDataObject data)
    {
        try
        {
            return data.GetData(DataFormats.FileDrop) as string[];
        }
        catch (COMException)
        {
            return null; // Kaynak program vazgeçti.
        }
    }

    private static bool IsCursorOver(nint window) => GetCursorPos(out long at) && WindowFromPoint(at) == window;

    // Windows'un POINT'i iki 32 bit sayıdır; olduğu gibi taşınır.
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out long at);

    [LibraryImport("user32.dll")]
    private static partial nint WindowFromPoint(long at);

    /// <summary>Dosyaları başka bir pencereye sürükler; bırakılana kadar döner. Dosya Gezgini'nden sürüklemekle aynıdır.</summary>
    public static void DragOut(DependencyObject source, IReadOnlyList<string> files)
    {
        _dragsOut = true;
        try
        {
            DragDrop.DoDragDrop(source, new DataObject(DataFormats.FileDrop, files.ToArray()), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }
        catch (COMException)
        {
            // Hedef program kabul ederken hata verdi; dosya yerinde duruyor.
        }
        finally
        {
            _dragsOut = false;
        }
    }
}
