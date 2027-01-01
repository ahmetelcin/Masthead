using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Masthead.Performance;

/// <summary>
/// Bir programın çizdiği kareleri Windows'un olay kaydından (ETW) dinler; programa dokunmaz. PresentMon'un kullandığı olaylardır.
/// Yönetici veya "Performance Log Users" grubunun üyesi olmayan kullanıcıya Windows izin vermez.
/// </summary>
internal sealed unsafe partial class FrameTrace : IDisposable
{
    private const string Name = "Masthead frames";
    private const int Denied = 5, AlreadyExists = 183;
    private const uint Stop = 1, Enable = 1;
    /// <summary>Kayıtlar bu aralıkla gelir (ms); çizgi akıcı görünsün diye kısa.</summary>
    private const uint Flush = 200;
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(30), RetryFailed = TimeSpan.FromSeconds(5);
    /// <summary>Öne dönen oyunun arkadayken çizdiği kareler bu kadar geç gelebilir (saatin adımı).</summary>
    private static readonly long Settling = Stopwatch.Frequency / 2;

    private static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), Direct3D9 = new("783ACA0A-790E-4D7F-8451-AA850511C6B9"),
        Kernel = new("802EC45A-1E99-4B83-9920-87C98277BA9D");
    private const ushort DxgiPresent = 42, DxgiPresentOverlay = 55, Direct3D9Present = 1, KernelPresent = 184;
    private const ulong KernelPresents = 0x8000000;
    /// <summary>Yalnızca deneyen, ekrana kare göndermeyen çağrı.</summary>
    private const uint PresentTest = 1;

    [StructLayout(LayoutKind.Explicit, Size = 120 + 2 * 128)]
    private struct Session
    {
        [FieldOffset(0)] public uint Size;
        [FieldOffset(40)] public uint Clock;
        [FieldOffset(44)] public uint Flags;
        [FieldOffset(48)] public uint BufferKilobytes;
        [FieldOffset(64)] public uint Mode;
        [FieldOffset(68)] public uint FlushTimer;
        [FieldOffset(116)] public uint NameAt;
    }

    [StructLayout(LayoutKind.Explicit, Size = 448)]
    private struct Log
    {
        [FieldOffset(8)] public char* Name;
        [FieldOffset(28)] public uint Mode;
        [FieldOffset(424)] public delegate* unmanaged<Record*, void> Callback;
        [FieldOffset(440)] public nint Context;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct Record
    {
        [FieldOffset(4)] public ushort Flags;
        [FieldOffset(12)] public uint Process;
        [FieldOffset(16)] public long Time;
        [FieldOffset(24)] public Guid Provider;
        [FieldOffset(40)] public ushort Id;
        [FieldOffset(86)] public ushort DataLength;
        [FieldOffset(96)] public byte* Data;
        [FieldOffset(104)] public nint Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Filter
    {
        public ulong Data;
        public uint Size, Type;
    }

    [StructLayout(LayoutKind.Explicit, Size = 48)]
    private struct Parameters
    {
        [FieldOffset(0)] public uint Version;
        [FieldOffset(32)] public Filter* Filters;
        [FieldOffset(40)] public uint Count;
    }

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int StartTraceW(out ulong session, string name, Session* properties);

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int ControlTraceW(ulong session, string? name, Session* properties, uint command);

    [LibraryImport("advapi32.dll")]
    private static partial int EnableTraceEx2(ulong session, in Guid provider, uint command, byte level, ulong any, ulong all, uint timeout, Parameters* parameters);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    private static partial ulong OpenTraceW(Log* log);

    [LibraryImport("advapi32.dll")]
    private static partial int ProcessTrace(in ulong trace, uint count, void* from, void* to);

    [LibraryImport("advapi32.dll")]
    private static partial int CloseTrace(ulong trace);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    private ulong _session, _trace;
    private Thread? _reader;
    private GCHandle _self;
    private volatile bool _ended;
    private volatile Source _game = new(0);
    /// <summary>Oyunu büyüten program; kare üretiyorsa ekrana giden kareler onunkilerdir.</summary>
    private volatile Source? _scaler;
    private long? _tried;
    /// <summary>Oyunun önde olmadığı görülen son an.</summary>
    private long _away;

    /// <summary>Kareleri sayılan bir program.</summary>
    private sealed class Source(uint process)
    {
        public uint Process { get; } = process;
        public FrameStats Stats { get; } = new(Stopwatch.Frequency);
        /// <summary>Programın çizim sisteminden gelen son kare; yalnızca okuyan thread kullanır.</summary>
        public long Runtime { get; set; }
        public bool IsFresh => Stats.Newest is { } at && Stopwatch.GetElapsedTime(at) < TimeSpan.FromSeconds(3);
    }

    /// <summary>Windows izin vermedi. İzin ancak yeni oturumda geçerli olacağı için yeniden denenmez.</summary>
    public bool IsDenied { get; private set; }

    public bool IsRunning => _reader is not null && !_ended;

    /// <summary>Kayıt son denemede neden açılamadı; açıldıysa <c>null</c>.</summary>
    public string? Fault { get; private set; }

    /// <summary>İzin var mı diye oturumu bir an açıp kapatır.</summary>
    public void Probe()
    {
        if (!IsRunning && !IsDenied && Open())
            Close();
    }

    /// <summary>Bu programın karelerini saymaya baştan başlar; aynı programsa sürdürür.</summary>
    /// <param name="scaler">Oyunu büyüten programın süreci; yoksa 0.</param>
    public void Watch(uint process, uint scaler = 0)
    {
        // Oturumu başkası (ikinci bir ada) kapattıysa hemen geri alınmaz, yoksa ikisi birbirini kapatıp dururdu.
        if (!IsRunning && (IsDenied || _tried is { } tried && Stopwatch.GetElapsedTime(tried) < (Fault is null ? Retry : RetryFailed)))
            return;
        if (!IsRunning)
            Close();
        if (process != _game.Process)
            _game = new(process);
        if (scaler != (_scaler?.Process ?? 0))
            _scaler = scaler == 0 ? null : new(scaler);
        if (IsRunning)
            return;
        _tried = Stopwatch.GetTimestamp();
        if (!Open())
            return;
        Listen(Dxgi, 0, DxgiPresent, DxgiPresentOverlay);
        Listen(Direct3D9, 0, Direct3D9Present);
        // Vulkan ve OpenGL oyunları yalnızca burada görünür.
        Listen(Kernel, KernelPresents, KernelPresent);
        _self = GCHandle.Alloc(this);
        fixed (char* name = Name)
        {
            // Gerçek zamanlı, olay kaydı biçiminde, ham saatle.
            var log = new Log { Name = name, Mode = 0x100 | 0x10000000 | 0x1000, Callback = &Receive, Context = GCHandle.ToIntPtr(_self) };
            _trace = OpenTraceW(&log);
        }
        if (_trace == ulong.MaxValue)
        {
            Fault = $"open error {Marshal.GetLastPInvokeError()}";
            _trace = 0;
            Close();
            return;
        }
        _ended = false;
        ulong trace = _trace;
        _reader = new Thread(() =>
        {
            _ = ProcessTrace(trace, 1, null, null);
            _ended = true;
        }) { IsBackground = true, Name = Name };
        _reader.Start();
    }

    /// <returns>Program son saniyelerde kare çizmediyse <c>null</c>.</returns>
    public FrameRates? Read() => IsRunning && _game.IsFresh ? _game.Stats.Read() : null;

    /// <summary>Büyüten programın ekrana gönderdiği kare hızı, ürettiği karelerle birlikte; yoksa <c>null</c>.</summary>
    public float? ReadScaled() => IsRunning && _scaler is { IsFresh: true } scaler ? scaler.Stats.Read()?.Fps : null;

    /// <summary>Son karelerin süreleri (ms), eskiden yeniye.</summary>
    public float[] Times(int most) => IsRunning && _game.IsFresh ? _game.Stats.Times(most) : [];

    private bool Open()
    {
        var properties = Properties();
        int result = StartTraceW(out _session, Name, &properties);
        if (result == AlreadyExists)
        {
            // Çöken adadan kalmış olabilir; oturumlar program kapanınca kendiliğinden kapanmaz.
            properties = Properties();
            _ = ControlTraceW(0, Name, &properties, Stop);
            properties = Properties();
            result = StartTraceW(out _session, Name, &properties);
        }
        if (result != 0)
            _session = 0;
        IsDenied = result == Denied;
        Fault = result is 0 or Denied ? null : $"start error {result}";
        return result == 0;
    }

    private static Session Properties() => new()
    {
        Size = (uint)sizeof(Session), Clock = 1, Flags = 0x20000, BufferKilobytes = 64,
        Mode = 0x100 | 0x10, // Gerçek zamanlı; boşaltma süresi milisaniye.
        FlushTimer = Flush, NameAt = 120,
    };

    /// <summary>Kaynağın yalnızca sayılacak olaylarını açar.</summary>
    private void Listen(Guid provider, ulong keywords, params ReadOnlySpan<ushort> events)
    {
        // EVENT_FILTER_EVENT_ID: içeri alınanlar, boş, sayı, olaylar
        byte* ids = stackalloc byte[4 + events.Length * sizeof(ushort)];
        (ids[0], ids[1], *(ushort*)(ids + 2)) = (1, 0, (ushort)events.Length);
        events.CopyTo(new Span<ushort>(ids + 4, events.Length));
        var filter = new Filter { Data = (ulong)ids, Size = (uint)(4 + events.Length * sizeof(ushort)), Type = 0x80000200 };
        var parameters = new Parameters { Version = 2, Filters = &filter, Count = 1 };
        _ = EnableTraceEx2(_session, provider, Enable, 4, keywords, 0, 0, &parameters);
    }

    [UnmanagedCallersOnly]
    private static void Receive(Record* record)
    {
        if (GCHandle.FromIntPtr(record->Context).Target is not FrameTrace trace)
            return;
        if (trace._game is var game && record->Process == game.Process)
        {
            if (IsFrame(record, game))
                game.Stats.Add(record->Time, trace.IsInFront(record->Time));
        }
        else if (trace._scaler is { } scaler && record->Process == scaler.Process && IsFrame(record, scaler))
            scaler.Stats.Add(record->Time);
    }

    private static bool IsFrame(Record* record, Source source)
    {
        if (record->Provider == Kernel)
        {
            // Aynı kare çizim sisteminden de gelir; iki kez sayılmaz.
            return record->Id == KernelPresent && record->Time - source.Runtime >= Stopwatch.Frequency;
        }
        else if (record->Provider == Dxgi && record->Id is DxgiPresent or DxgiPresentOverlay)
        {
            // Bayraklar, boyu programın 32 veya 64 bit oluşuna bağlı olan adresten sonra gelir.
            int at = (record->Flags & 0x20) != 0 ? 4 : 8;
            if (record->DataLength >= at + 4 && (*(uint*)(record->Data + at) & PresentTest) != 0)
                return false;
        }
        else if (record->Provider != Direct3D9 || record->Id != Direct3D9Present)
            return false;
        source.Runtime = record->Time;
        return true;
    }

    /// <summary>Dinlenen oyun arkada; çoğu oyun bu sırada kendini yavaşlatır.</summary>
    public bool IsAway
    {
        get
        {
            _ = GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
            return front != _game.Process;
        }
    }

    private bool IsInFront(long at)
    {
        if (IsAway)
        {
            _away = Stopwatch.GetTimestamp();
            return false;
        }
        return at - _away > Settling;
    }

    private void Close()
    {
        if (_session != 0)
        {
            var properties = Properties();
            _ = ControlTraceW(_session, null, &properties, Stop);
            _session = 0;
        }
        if (_trace != 0)
            _ = CloseTrace(_trace);
        _trace = 0;
        // Okuyan thread bitmeden adres geçersiz olmamalı.
        if (_reader is null || _reader.Join(TimeSpan.FromSeconds(5)))
        {
            if (_self.IsAllocated)
                _self.Free();
        }
        _self = default;
        _reader = null;
        _game = new(0);
        _scaler = null;
        _away = 0;
    }

    /// <summary>Oyun bitti. Hata olmadığı için sonraki oyun bekletilmez.</summary>
    public void Release()
    {
        Close();
        _tried = null;
    }

    public void Dispose() => Close();
}
