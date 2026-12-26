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

    /// <summary>"Bunu kaydetme" işaretleri. İlk ikisinin varlığı yeter, öteki ikisi 0 ise geçerlidir.</summary>
    private static readonly uint Excluded = RegisterClipboardFormatW(ExcludedFormat),
        Ignored = RegisterClipboardFormatW(IgnoredFormat);
    private const string ExcludedFormat = "ExcludeClipboardContentFromMonitorProcessing", IgnoredFormat = "Clipboard Viewer Ignore";
    private const string AllowFormat = "CanIncludeInClipboardHistory", CloudFormat = "CanUploadToCloudClipboard", PngFormat = "PNG";

    private readonly Action<string> _text;
    private readonly Action<ClipImage> _image;
    private readonly Action<string> _skipped, _log;
    private readonly Action _cleared;
    private readonly ClipOptions _options;
    private readonly Dispatcher _dispatcher;
    private uint _own;
    private bool _program, _extension;

    /// <param name="skipped">Geçmişe girmeyen kopyanın takıldığı kural.</param>
    /// <param name="cleared">Pano boşaltıldı.</param>
    /// <param name="log">Yalnızca hatanın türü yazılır, kopyalanan şey asla.</param>
    public ClipboardWatch(ClipOptions options, Action<string> text, Action<ClipImage> image, Action<string> skipped, Action cleared, Action<string> log)
    {
        (_options, _text, _image, _skipped, _cleared, _log) = (options, text, image, skipped, cleared, log);
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Clipboard" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        _dispatcher = ready.Task.GetAwaiter().GetResult();
    }

    /// <summary>Windows'un pano geçmişi (Win+V), bulut panosu ve başka pano programları bunu kaydetmez.</summary>
    public static void MarkPrivate(DataObject data)
    {
        foreach (string format in new[] { ExcludedFormat, IgnoredFormat, AllowFormat, CloudFormat })
            data.SetData(format, new MemoryStream(new byte[sizeof(int)]));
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
                    _program |= FromListed(); // Okunana kadar kapanmış olabilir.
                    _extension |= ExtensionPanel();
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
        bool program = _program || FromListed(), extension = _extension || ExtensionPanel();
        _program = _extension = false;
        if (GetClipboardSequenceNumber() == _own)
            return;
        // Kurallar sırayla; ilk uyan geçerlidir. İçerik ancak hepsi geçilince okunur.
        if (IsClipboardFormatAvailable(Excluded) || IsClipboardFormatAvailable(Ignored))
        {
            _skipped("marked-private");
            return;
        }
        if (CountClipboardFormats() == 0)
        {
            _cleared();
            return;
        }
        try
        {
            if (System.Windows.Clipboard.GetDataObject() is not { } data)
                return;
            if (Forbidden(data, AllowFormat) || Forbidden(data, CloudFormat))
                _skipped("marked-private");
            else if (program)
                _skipped("program");
            else if (extension || data.GetDataPresent(ClipSource.UrlFormat) && data.GetData(ClipSource.UrlFormat) is MemoryStream url && ClipSource.IsExtension(url.ToArray()))
                _skipped("browser-extension");
            else if (data.GetDataPresent(DataFormats.UnicodeText))
            {
                // Kimi program panoyu boş yazıyla temizler.
                if (data.GetData(DataFormats.UnicodeText) is not string { Length: > 0 } text)
                    _cleared();
                else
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
    private static bool Forbidden(IDataObject data, string format)
    {
        if (!data.GetDataPresent(format))
            return false;
        return data.GetData(format) is not MemoryStream { Length: >= sizeof(int) } stream || BitConverter.ToInt32(stream.ToArray()) == 0;
    }

    /// <summary>
    /// Panoyu yazan veya öndeki program kullanıcının listesinde. İkisine de bakılır: kimi program panoyu yardımcı süreciyle yazar.
    /// </summary>
    private bool FromListed() => new[] { GetClipboardOwner(), NativeMethods.GetForegroundWindow() }
        .Any(w => w != 0 && ClipSource.IsListed(NativeMethods.ProcessName(w), _options.Settings.Programs));

    /// <summary>Firefox kopyanın kaynağını yazmaz; öndeki penceresinde eklentininki açıksa oradan gelmiş sayılır.</summary>
    private static bool ExtensionPanel()
    {
        nint front = NativeMethods.GetForegroundWindow();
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

    [LibraryImport("user32.dll")]
    private static partial nint GetClipboardOwner();

    [LibraryImport("user32.dll")]
    private static partial int CountClipboardFormats();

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
