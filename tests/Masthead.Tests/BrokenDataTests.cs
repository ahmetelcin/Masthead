using System.Collections;
using System.Collections.Concurrent;
using System.Text;
using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Core.Plugins;
using Masthead.Core.State;

namespace Masthead.Tests;

/// <summary>Bozuk veri adayı düşürmemeli.</summary>
public class BrokenDataTests
{
    private sealed class Sender : IIslandModule
    {
        public IIslandContext? Context;
        public readonly TaskCompletionSource Closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string Id => "bozuk";
        public Task StartAsync(IIslandContext context, CancellationToken ct) { Context = context; return Task.CompletedTask; }
        public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;
        public ValueTask DisposeAsync() { Closed.TrySetResult(); return ValueTask.CompletedTask; }
    }

    private sealed class ThrowingList : IReadOnlyList<IslandRow>
    {
        public IslandRow this[int index] => throw new InvalidOperationException();
        public int Count => 3;
        public IEnumerator<IslandRow> GetEnumerator() => throw new InvalidOperationException();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private readonly IslandStateMachine _state = new(new ContentOrder([]));
    private readonly ConcurrentQueue<Action> _ui = [];
    private readonly ConcurrentQueue<string> _log = [];
    private readonly Sender _sender = new();
    private readonly ModuleHost _host;

    public BrokenDataTests()
    {
        _host = new(_state, _ui.Enqueue, (_, message, _) => _log.Enqueue(message));
        _host.Start(_sender);
        Assert.True(SpinWait.SpinUntil(() => _sender.Context is not null, 5000));
    }

    private void Pump()
    {
        while (_ui.TryDequeue(out var action))
            action();
    }

    [Fact]
    public void Random_content_is_cleaned_or_ignored()
    {
        int shown = 0;
        for (int seed = 0; seed < 4000; seed++)
        {
            if (ContentRules.Normalize(new RandomContent(seed).Next()) is not { } clean)
                continue;
            shown++;
            Assert.True(Enum.IsDefined(clean.Layout), $"{seed}");
            Assert.True(clean.Title.Length <= ContentRules.MaxTitle && (clean.Text?.Length ?? 0) <= ContentRules.MaxText, $"{seed}");
            Assert.True(clean.Progress is null or (>= 0 and <= 1), $"{seed}");
            Assert.All(clean.Rows ?? [], r => Assert.True(r is { Label: not null, Text: not null, Value: null or (>= 0 and <= 1) }, $"{seed}"));
            Assert.All(clean.Calendar?.Days ?? [], d => Assert.True(d is { Label.Length: <= ContentRules.MaxLabel, Name: not null }, $"{seed}"));
            // Temizlenmiş içerik yeniden temizlenince değişmemeli.
            Assert.NotNull(ContentRules.Normalize(clean));
        }
        Assert.True(shown > 2000, $"{shown}");
    }

    [Fact]
    public void Random_content_goes_through_the_island()
    {
        for (int seed = 0; seed < 140; seed++)
        {
            var random = new RandomContent(seed);
            _sender.Context!.Publish(random.Next());
            _sender.Context.Notify(random.Next(), TimeSpan.FromTicks(seed % 3 == 0 ? long.MinValue : seed));
        }
        Pump();
        Assert.True(_host.IsRunning("bozuk"));
        Assert.NotEmpty(_state.Current.Contents);
    }

    [Fact]
    public void Content_that_throws_while_read_is_ignored()
    {
        _sender.Context!.Publish(new("a", "a", Rows: new ThrowingList()));
        _sender.Context.Publish(null!);
        _sender.Context.Remove(null!);
        _sender.Context.Log(null!);
        Pump();
        Assert.True(_host.IsRunning("bozuk"));
        Assert.Empty(_state.Current.Contents);
    }

    [Fact]
    public void Too_many_contents_are_ignored()
    {
        for (int i = 0; i < ModuleHost.MaxContents + 20; i++)
            _sender.Context!.Publish(new($"c{i}", "x"));
        Pump();
        Assert.Equal(ModuleHost.MaxContents, _state.Current.Contents.Count);
        _sender.Context!.Remove("c0");
        _sender.Context.Publish(new("yeni", "x"));
        Pump();
        Assert.Contains(_state.Current.Contents, c => c.Key.ContentId == "yeni");
    }

    [Fact]
    public async Task Module_that_sends_too_fast_is_turned_off()
    {
        for (int i = 0; i < 20_000; i++)
            _sender.Context!.Publish(new("a", "a"));
        await _sender.Closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(SpinWait.SpinUntil(() => { Pump(); return _state.Current.Contents.Count == 0; }, 5000));
        // Saniye dönerken en çok iki pay geçer.
        Assert.True(_log.Count < 20, $"{_log.Count}");
    }

    [Fact]
    public void Long_log_message_is_cut()
    {
        _sender.Context!.Log(new string('x', 100_000));
        Assert.All(_log, l => Assert.True(l.Length < 1100));
    }

    [Fact]
    public void Random_manifest_is_read_or_refused()
    {
        byte[] good = Encoding.UTF8.GetBytes("""{ "id": "ornek", "name": "Ornek", "names": { "tr": "Örnek" }, "version": "1.0", "api": 1, "file": "Ornek.dll", "pages": [{ "id": "a", "name": "A", "glyph": "x" }, null] }""");
        string[] tokens = ["null", "[]", "{}", "-1", "1e999", "\"\"", "\"..\\\\x.dll\"", "\u0000", "[[[[[[[[", "\"id\":", "9999999999999"];
        var random = new Random(1);
        int read = 0;
        for (int i = 0; i < 20_000; i++)
        {
            byte[] bytes = [.. good];
            for (int n = random.Next(4); n >= 0; n--)
                bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
            string json = Encoding.UTF8.GetString(bytes);
            if (i % 3 == 0)
                json = json.Insert(random.Next(json.Length), tokens[random.Next(tokens.Length)]);
            if (i % 5 == 0)
                json = json[..random.Next(json.Length)];
            try
            {
                var manifest = PluginManifest.Parse(json, "ornek");
                Assert.Equal(("ornek", Path.GetFileName(manifest.File)), (manifest.Id, manifest.File));
                read++;
            }
            catch (PluginException)
            {
            }
        }
        Assert.InRange(read, 1, 19_999);
    }
}
