using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using Masthead.App.Logging;
using Masthead.App.Platform;
using Masthead.Core.Display;
using Windows.System;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace Masthead.App.Island;

/// <summary>
/// Saydam adanın arkasındaki buzlu cam: Windows'un kendi bulanıklığı, yalnızca hapların biçiminde. WPF penceresi bunu
/// yapamadığı için en altta, fareyi geçiren ayrı bir penceredir. Kurulamazsa ada bulanıklık olmadan saydam kalır.
/// </summary>
internal sealed partial class GlassWindow : IDisposable
{
    private static object? _queue;

    private readonly CompositionRoundedRectangleGeometry[] _shapes = new CompositionRoundedRectangleGeometry[4];
    private readonly SpriteVisual[] _panes = new SpriteVisual[4];
    private DesktopWindowTarget? _target;
    private Compositor? _compositor;
    private ContainerVisual? _root;
    private bool _failed, _visible;
    private double _scale = 1;

    public GlassWindow() => Handle = CreateWindowEx(NativeMethods.WS_EX_TOPMOST | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE
        | NativeMethods.WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_NOREDIRECTIONBITMAP, "Static", "Masthead glass", WS_POPUP, 0, 0, 1, 1, 0, 0, 0, 0);

    public nint Handle { get; }

    public double Opacity
    {
        set
        {
            if (_root is not null)
                _root.Opacity = (float)value;
        }
    }

    public void Place(PixelRect target, double scale)
    {
        _scale = scale;
        NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST, target.Left, target.Top, target.Width, target.Height, NativeMethods.SWP_NOACTIVATE);
    }

    /// <param name="shown">Ada ekranda ve zemini saydam.</param>
    public void Follow(bool shown, params ReadOnlySpan<PillView> pills)
    {
        if (shown && _compositor is null && !_failed)
            Start();
        shown &= _compositor is not null;
        if (shown != _visible)
            ShowWindow(Handle, (_visible = shown) ? SW_SHOWNOACTIVATE : SW_HIDE);
        if (!shown)
            return;
        for (int i = 0; i < pills.Length; i++)
        {
            var bounds = pills[i].Bounds;
            _panes[i].IsVisible = bounds is { Width: > 2, Height: > 2 };
            if (!_panes[i].IsVisible)
                continue;
            // Kenardaki yarım piksel adanın çizgisinin altında kalır.
            var size = new Vector2((float)((bounds.Width - 1) * _scale), (float)((bounds.Height - 1) * _scale));
            _panes[i].Offset = new Vector3((float)((bounds.X + 0.5) * _scale), (float)((bounds.Y + 0.5) * _scale), 0);
            _panes[i].Size = _shapes[i].Size = size;
            _shapes[i].CornerRadius = new Vector2((float)(Math.Max(0, pills[i].Radius - 0.5) * _scale));
        }
    }

    private void Start()
    {
        try
        {
            if (_queue is null)
            {
                var options = new QueueOptions { Size = Marshal.SizeOf<QueueOptions>(), ThreadType = 2, ApartmentType = 0 };
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out nint queue));
                _queue = DispatcherQueueController.FromAbi(queue);
            }
            int on = 1;
            Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(Handle, DWMWA_USE_HOSTBACKDROPBRUSH, ref on, sizeof(int)));
            var compositor = new Compositor();
            _target = CreateTarget(compositor, Handle);
            _root = compositor.CreateContainerVisual();
            _root.RelativeSizeAdjustment = Vector2.One;
            var glass = compositor.CreateHostBackdropBrush();
            for (int i = 0; i < _panes.Length; i++)
            {
                _shapes[i] = compositor.CreateRoundedRectangleGeometry();
                _panes[i] = compositor.CreateSpriteVisual();
                _panes[i].Brush = glass;
                _panes[i].Clip = compositor.CreateGeometricClip(_shapes[i]);
                _root.Children.InsertAtTop(_panes[i]);
            }
            _target.Root = _root;
            _compositor = compositor;
        }
        catch (Exception e) // Bulanıklık yalnızca süstür; ada onsuz da çalışmalı.
        {
            _failed = true;
            FileLog.Write("glass", "Couldn't blur the background", e);
        }
    }

    private static unsafe DesktopWindowTarget CreateTarget(Compositor compositor, nint hwnd)
    {
        using var interop = ((IWinRTObject)compositor).NativeObject.As(new Guid("29E691FA-4567-4DCA-B319-D0F207EB6807")); // ICompositorDesktopInterop
        nint self = interop.ThisPtr, target;
        // IUnknown'ın üç işlevinden sonraki ilk işlev: CreateDesktopWindowTarget.
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, int, nint*, int>)(*(void***)self)[3])(self, hwnd, 1, &target));
        try
        {
            return DesktopWindowTarget.FromAbi(target);
        }
        finally
        {
            Marshal.Release(target);
        }
    }

    public void Dispose()
    {
        _target?.Dispose();
        _compositor?.Dispose();
        _compositor = null;
        _failed = true;
        DestroyWindow(Handle);
    }

    private const nint WS_EX_LAYERED = 0x80000, WS_EX_NOREDIRECTIONBITMAP = 0x200000;
    private const uint WS_POPUP = 0x80000000;
    private const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4, DWMWA_USE_HOSTBACKDROPBRUSH = 17;

    private struct QueueOptions
    {
        public int Size, ThreadType, ApartmentType;
    }

    [LibraryImport("coremessaging.dll")]
    private static partial int CreateDispatcherQueueController(QueueOptions options, out nint controller);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(nint exStyle, string kind, string name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hwnd, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint hwnd);
}
