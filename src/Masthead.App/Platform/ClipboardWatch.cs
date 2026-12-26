using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Masthead.Core.Clipboard;

namespace Masthead.App.Platform;

/// <summary>
/// Panoyu dinler ve yazar. Panoya kopyalayan program yanıt vermezse okuma bekler; ada donmasın diye
/// kendi thread'inde çalışır.
/// </summary>
internal sealed partial class ClipboardWatch : IDisposable
{
    private const int ClipboardUpdate = 0x031D, MessageOnly = -3, Owner = 4;
    private const int MaxPixels = 9_000_000, ThumbSide = 280;

    /// <summary>Programlar bir kopyalamada panoyu art arda birkaç kez yazabilir.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(120);

    /// <summary>Şifre yöneticilerinin "bunu kaydetme" işaretleri; ilk ikisinin varlığı yeter.</summary>
    private static readonly uint Excluded = RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing"),
        Ignored = RegisterClipboardFormatW("Clipboard Viewer Ignore");
    private const string AllowFormat = "CanIncludeInClipboardHistory", PngFormat = "PNG";

    private readonly Action<string> _text;
    private readonly Action<ClipImage> _image;
    private readonly Action<string> _log;
    private readonly Dispatcher _dispatcher;
    private uint _own;
    private bool _private;

    /// <param name="log">Yalnızca hatanın türü yazılır, kopyalanan şey asla.</param>
    public ClipboardWatch(Action<string> text, Action<ClipImage> image, Action<string> log)
    {
        (_text, _image, _log) = (text, image, log);
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Clipboard" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        _dispatcher = ready.Task.GetAwaiter().GetResult();
    }

    private void Run(TaskCompletionSource<Dispatcher> ready)
    {
        try
        {
            using var window = new HwndSource(new HwndSourceParameters("Masthead.Clipboard") { ParentWindow = MessageOnly, Width = 0, Height = 0, WindowStyle = 0 });
            var settle = new DispatcherTimer { Interval = SettleTime };
            settle.Tick += (_, _) => { settle.Stop(); Read(); };
            window.AddHook((nint _, int msg, nint _, nint _, ref bool _) =>
            {
                if (msg == ClipboardUpdate)
                {
                    _private |= PrivateWindow(); // Okunana kadar kapanmış olabilir.
                    settle.Stop();
                    settle.Start();
                }
                return 0;
            });
            if (!AddClipboardFormatListener(window.Handle))
                throw new InvalidOperationException("Windows didn't allow listening to the clipboard");
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
            settle.Stop();
            RemoveClipboardFormatListener(window.Handle);
        }
        catch (Exception e) when (!ready.Task.IsCompleted)
        {
            ready.SetException(e);
        }
    }

    /// <returns>Pano başka programda açıksa <c>false</c>.</returns>
    public async Task<bool> CopyAsync(Clip clip) => await _dispatcher.InvokeAsync(() =>
    {
        try
        {
            var data = new DataObject();
            if (clip.Text is { } text)
            {
                data.SetText(text);
            }
            else
            {
                data.SetImage(Decode(clip.Image!.Png));
                data.SetData(PngFormat, new MemoryStream(clip.Image.Png));
            }
            System.Windows.Clipboard.SetDataObject(data, copy: true);
            _own = GetClipboardSequenceNumber(); // Geçmişe yeniden girmesin.
            return true;
        }
        catch (ExternalException e)
        {
            _log($"Couldn't copy to the clipboard: 0x{e.HResult:X}");
            return false;
        }
    });

    private void Read()
    {
        bool hidden = _private || PrivateWindow();
        _private = false;
        if (GetClipboardSequenceNumber() == _own || IsClipboardFormatAvailable(Excluded) || IsClipboardFormatAvailable(Ignored))
            return;
        try
        {
            if (System.Windows.Clipboard.GetDataObject() is not { } data || Forbidden(data))
                return;
            if (hidden || data.GetDataPresent(ClipSource.UrlFormat) && data.GetData(ClipSource.UrlFormat) is MemoryStream url && ClipSource.IsExtension(url.ToArray()))
            {
                _log("Skipped a copy from a password manager or browser extension");
                return;
            }
            if (data.GetDataPresent(DataFormats.UnicodeText))
            {
                if (data.GetData(DataFormats.UnicodeText) is string text)
                    _text(text);
            }
            else if (ReadImage(data) is { } image)
            {
                _image(image);
            }
        }
        catch (Exception e) // Panodaki veri başka programındır; bozuksa çok farklı hata türleri çıkar.
        {
            _log($"Couldn't read the clipboard: {e.GetType().Name} 0x{e.HResult:X}");
        }
    }

    /// <summary>Program, geçmişe girmesin diye 0 yazmış; okunamayan değer de öyle sayılır.</summary>
    private static bool Forbidden(IDataObject data)
    {
        if (!data.GetDataPresent(AllowFormat))
            return false;
        return data.GetData(AllowFormat) is not MemoryStream { Length: >= sizeof(int) } stream || BitConverter.ToInt32(stream.ToArray()) == 0;
    }

    /// <summary>
    /// Önde şifre yöneticisi var. Firefox da kopyanın kaynağını yazmaz; öndeki penceresinde eklentininki açıksa oradan
    /// gelmiş sayılır.
    /// </summary>
    private static bool PrivateWindow()
    {
        nint front = NativeMethods.GetForegroundWindow();
        if (ClipSource.IsPasswordManager(NativeMethods.ProcessName(front)))
            return true;
        for (nint panel = 0; (panel = FindWindowExW(0, panel, ClipSource.PanelClass, null)) != 0;)
        {
            if (NativeMethods.IsWindowVisible(panel) && GetWindow(panel, Owner) == front
                && NativeMethods.GetWindowRect(panel, out var rect) && ClipSource.IsExtensionPanel(rect.Width, rect.Height))
                return true;
        }
        return false;
    }

    private static ClipImage? ReadImage(IDataObject data)
    {
        BitmapSource source;
        byte[]? png = null;
        if (data.GetDataPresent(PngFormat) && data.GetData(PngFormat) is MemoryStream stream)
        {
            png = stream.ToArray();
            if (png.Length > ClipHistory.MaxImageBytes)
                return null;
            // Boyutu başlıktan okunur; dev resim hiç açılmaz.
            var frame = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            if ((long)frame.PixelWidth * frame.PixelHeight > MaxPixels)
                return null;
            source = frame;
        }
        else if (data.GetDataPresent(DataFormats.Bitmap) && System.Windows.Clipboard.GetImage() is { } bitmap)
        {
            if ((long)bitmap.PixelWidth * bitmap.PixelHeight > MaxPixels)
                return null;
            // Bu biçimdeki saydamlık çoğu programda boştur, resim görünmez olurdu.
            source = new FormatConvertedBitmap(bitmap, PixelFormats.Bgr24, null, 0);
        }
        else
        {
            return null;
        }
        double scale = Math.Min(1, (double)ThumbSide / Math.Max(source.PixelWidth, source.PixelHeight));
        var thumb = Encode(scale < 1 ? new TransformedBitmap(source, new ScaleTransform(scale, scale)) : source);
        return new ClipImage(png ?? Encode(source), thumb, source.PixelWidth, source.PixelHeight);
    }

    private static byte[] Encode(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static BitmapFrame Decode(byte[] png) =>
        BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);

    public void Dispose() => _dispatcher.InvokeShutdown();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AddClipboardFormatListener(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RemoveClipboardFormatListener(nint window);

    [LibraryImport("user32.dll")]
    private static partial uint GetClipboardSequenceNumber();

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint after, string className, string? title);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, int which);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsClipboardFormatAvailable(uint format);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string name);
}
