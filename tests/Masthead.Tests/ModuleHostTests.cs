using System.Collections.Concurrent;
using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Core.State;

namespace Masthead.Tests;

public class ModuleHostTests
{
    private sealed class FakeModule(string id, Func<IIslandContext, CancellationToken, Task> start) : IIslandModule
    {
        public readonly TaskCompletionSource Disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Func<string, Task> Action = _ => Task.CompletedTask;
        public Func<string, double, Task> Slider = (_, _) => Task.CompletedTask;
        public TimeSpan? SoughtTo;
        public bool ThrowOnDispose;
        public IIslandContext? Context;
        public string Id => id;
        public Task StartAsync(IIslandContext context, CancellationToken ct) { Context = context; return start(context, ct); }
        public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Action(actionId);
        public Task OnSliderAsync(string contentId, string sliderId, double value, CancellationToken ct) => Slider(sliderId, value);
        public Task OnSeekAsync(string contentId, TimeSpan position, CancellationToken ct) { SoughtTo = position; return Task.CompletedTask; }
        public ValueTask DisposeAsync()
        {
            Disposed.TrySetResult();
            return ThrowOnDispose ? throw new InvalidOperationException("dispose") : ValueTask.CompletedTask;
        }
    }

    private readonly IslandStateMachine _state = new(new ContentOrder([]));
    private readonly BlockingCollection<Action> _ui = [];
    private readonly ConcurrentQueue<string> _log = [];
    private readonly ModuleHost _host;

    public ModuleHostTests() => _host = new(_state, _ui.Add, (id, message, _) => _log.Enqueue($"{id}: {message}"));

    /// <summary>Arayüz thread'inin yerine geçer: koşul sağlanana kadar kuyruktaki işleri çalıştırır.</summary>
    private void PumpUntil(Func<bool> done)
    {
        var limit = DateTime.UtcNow.AddSeconds(5);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < limit, "zaman aşımı");
            if (_ui.TryTake(out var action, 20)) action();
        }
    }

    private static Task Publish(IIslandContext c, string id = "x") { c.Publish(new(id, id)); return Task.CompletedTask; }

    [Fact]
    public async Task Failing_module_is_closed_and_others_continue()
    {
        var bad = new FakeModule("bad", async (c, _) => { await Publish(c); c.Notify(new("n", "n")); await Task.Yield(); throw new InvalidOperationException(); });
        var good = new FakeModule("good", (c, _) => Publish(c));
        _host.Start(bad);
        _host.Start(good);
        await bad.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        PumpUntil(() => _ui.Count == 0 && _state.Current.Contents.Count == 1 && _state.Current.Mode == IslandMode.Closed);
        Assert.Equal("good", _state.Current.Main!.Key.ModuleId);
        Assert.Contains(_log, l => l.StartsWith("bad:", StringComparison.Ordinal));
    }

    [Fact]
    public void Synchronous_throw_in_start_is_caught()
    {
        var bad = new FakeModule("bad", (_, _) => throw new InvalidOperationException()) { ThrowOnDispose = true };
        _host.Start(bad);
        PumpUntil(() => _log.Count == 2);
    }

    [Fact]
    public void Failing_action_closes_module()
    {
        var bad = new FakeModule("bad", (c, _) => Publish(c)) { Action = _ => throw new InvalidOperationException() };
        _host.Start(bad);
        PumpUntil(() => _state.Current.Main is not null);
        _host.InvokeAction(_state.Current.Main!.Key, "go");
        PumpUntil(() => _state.Current.Main is null);
    }

    [Fact]
    public void Action_reaches_owner_with_its_id()
    {
        string? got = null;
        var module = new FakeModule("m", (c, _) => Publish(c)) { Action = id => { got = id; return Task.CompletedTask; } };
        _host.Start(module);
        PumpUntil(() => _state.Current.Main is not null);
        _host.InvokeAction(_state.Current.Main!.Key, "go");
        PumpUntil(() => got == "go");
    }

    [Fact]
    public void Slow_module_gets_latest_value_of_each_slider_in_order()
    {
        var got = new ConcurrentQueue<string>();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var module = new FakeModule("m", (c, _) => Publish(c))
        {
            Slider = async (id, value) => { got.Enqueue($"{id}{value}"); await gate.Task; },
        };
        _host.Start(module);
        PumpUntil(() => _state.Current.Main is not null);
        var key = _state.Current.Main!.Key;
        _host.ChangeSlider(key, "a", 0);
        PumpUntil(() => got.Count == 1);
        for (int i = 1; i <= 50; i++)
            _host.ChangeSlider(key, "a", i);
        _host.ChangeSlider(key, "b", 7);
        _host.Seek(key, TimeSpan.FromSeconds(9));
        gate.SetResult();
        PumpUntil(() => module.SoughtTo is not null);
        Assert.Equal(["a0", "a50", "b7"], got);
        Assert.Equal(TimeSpan.FromSeconds(9), module.SoughtTo);
    }

    [Fact]
    public void Failing_slider_closes_module()
    {
        var bad = new FakeModule("bad", (c, _) => Publish(c)) { Slider = (_, _) => throw new InvalidOperationException() };
        _host.Start(bad);
        PumpUntil(() => _state.Current.Main is not null);
        _host.ChangeSlider(_state.Current.Main!.Key, "a", 1);
        PumpUntil(() => _state.Current.Main is null);
    }

    [Fact]
    public async Task Closed_module_cannot_publish_even_if_already_queued()
    {
        var module = new FakeModule("m", (c, _) => Publish(c));
        _host.Start(module);
        PumpUntil(() => _state.Current.Main is not null);
        module.Context!.Publish(new("queued", "x"));
        await _host.StopAsync("m");
        module.Context.Publish(new("late", "x"));
        PumpUntil(() => _ui.Count == 0);
        Assert.Empty(_state.Current.Contents);
    }

    [Fact]
    public async Task Long_running_start_is_cancelled_without_error()
    {
        var module = new FakeModule("m", (_, ct) => Task.Delay(Timeout.Infinite, ct));
        _host.Start(module);
        await _host.DisposeAsync();
        Assert.True(module.Disposed.Task.IsCompleted);
        Assert.Empty(_log);
    }

    [Fact]
    public void Invalid_content_is_ignored_not_fatal()
    {
        var module = new FakeModule("m", (c, _) => { c.Publish(null!); c.Publish(new("", "x")); return Publish(c, "ok"); });
        _host.Start(module);
        PumpUntil(() => _state.Current.Main is not null);
        Assert.Equal("ok", _state.Current.Main!.Key.ContentId);
    }

    [Fact]
    public async Task Overlays_go_away_with_their_module()
    {
        var shown = new List<string>();
        _host.OverlayChanged += (key, overlay) => shown.Add($"{key.ContentId}:{overlay?.Rows.Count}");
        IslandOverlay Overlay(string id, int rows = 1) => new(id, [.. Enumerable.Range(0, rows).Select(i => new IslandRow($"{i}", "a", "b"))]);
        var module = new FakeModule("m", (c, _) =>
        {
            c.ShowOverlay(Overlay("a", 20));
            c.ShowOverlay(null!);
            c.ShowOverlay(Overlay("b"));
            c.HideOverlay("yok");
            c.ShowOverlay(Overlay("b", 0));
            for (int i = 0; i < 9; i++)
                c.ShowOverlay(Overlay($"c{i}"));
            return Task.CompletedTask;
        });
        _host.Start(module);
        PumpUntil(() => shown.Count == 6);
        Assert.Equal(["a:8", "b:1", "b:", "c0:1", "c1:1", "c2:1"], shown);
        shown.Clear();
        await _host.StopAsync("m");
        module.Context!.ShowOverlay(Overlay("a"));
        PumpUntil(() => _ui.Count == 0);
        Assert.Equal(["a:", "c0:", "c1:", "c2:"], shown.Order());
    }

    private sealed class SettingsModule(string id) : IIslandModule
    {
        public int Heard;
        public string Id => id;
        public Task StartAsync(IIslandContext context, CancellationToken ct) => Task.CompletedTask;
        public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;
        public Task OnSettingsAsync(CancellationToken ct) { Interlocked.Increment(ref Heard); return Task.CompletedTask; }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public void Changed_setting_reaches_only_its_own_module()
    {
        SettingsModule one = new("one"), other = new("other");
        _host.Start(one);
        _host.Start(other);
        _host.ChangeSettings("one");
        _host.ChangeSettings("missing");
        PumpUntil(() => Volatile.Read(ref one.Heard) == 1);
        Assert.Equal(0, other.Heard);
    }
}
