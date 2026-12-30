using System.Runtime.InteropServices;
using Masthead.App.Platform;
using Masthead.Core.Indicators;
using Masthead.Core.Modules;

namespace Masthead.App.Modules;

/// <summary>Caps Lock, Num Lock ve laptop parlaklığı değişince kısa bir hap.</summary>
public sealed partial class IndicatorModule : IIslandModule
{
    private const int CapsLock = 0x14, NumLock = 0x90;
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100), GamePoll = TimeSpan.FromMilliseconds(500), NoticeTime = TimeSpan.FromSeconds(1.5);

    private LaptopBrightness? _brightness;
    private int? _level;

    public string Id => IndicatorContent.ModuleId;

    public Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _brightness = new LaptopBrightness(level =>
        {
            if (IndicatorContent.Brightness(_level, level) is { } notice)
                context.Notify(notice, NoticeTime, transient: true);
            _level = level;
        });
        // Tuşların durumu, pencere iletisi almayan ayrı bir thread'den sorulunca hep günceldir. Yalnızca bu iki
        // tuşun açık olup olmadığı okunur; basılan tuşları dinleyen bir kanca kurulmaz.
        return Task.Factory.StartNew(() =>
        {
            LockKeys? before = null;
            do
            {
                var now = new LockKeys(IsOn(CapsLock), IsOn(NumLock));
                if (now == before)
                    continue;
                foreach (var notice in IndicatorContent.Locks(before, now))
                    context.Notify(notice, NoticeTime, transient: true);
                before = now;
            }
            while (!ct.WaitHandle.WaitOne(GameMode.Slower(Poll, GamePoll)));
        }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;

    public ValueTask DisposeAsync()
    {
        _brightness?.Dispose();
        return ValueTask.CompletedTask;
    }

    private static bool IsOn(int key) => (GetKeyState(key) & 1) != 0;

    [LibraryImport("user32.dll")]
    private static partial short GetKeyState(int key);
}
