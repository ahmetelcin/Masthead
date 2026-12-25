using System.Collections.Concurrent;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.State;

namespace DynamicBaba.Tests;

public class ModuleHostTests
{
    private sealed class FakeModule(string id, Func<IIslandContext, CancellationToken, Task> start) : IIslandModule
    {
        public readonly TaskCompletionSource Disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Func<string, Task> Action = _ => Task.CompletedTask;
        public bool ThrowOnDispose;
        public IIslandContext? Context;
        public string Id => id;
        public Task StartAsync(IIslandContext context, CancellationToken ct) { Context = context; return start(context, ct); }
        public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Action(actionId);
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
        Assert.Contains(_log, l => l.StartsWith("bad:"));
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
}
