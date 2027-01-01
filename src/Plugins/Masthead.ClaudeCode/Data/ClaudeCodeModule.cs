using System.Globalization;
using System.Net.Sockets;
using System.Text.Json;
using Masthead.Core.Content;
using Masthead.Core.Modules;

namespace Masthead.ClaudeCode;

/// <summary>
/// Claude Code'un yanıtları, soruları ve izin istekleri adada. Claude Code'un ayarına yalnızca "Bağla" ve "Kaldır"
/// düğmeleriyle yazar; yanıtları ve komutları diske ve loga yazmaz.
/// </summary>
public sealed class ClaudeCodeModule : IIslandModule
{
    private const int FixedPort = 47613;
    private static readonly TimeSpan Look = TimeSpan.FromSeconds(5);

    private readonly string _settings, _data;
    private readonly int _port;
    private readonly ClaudeSessions _sessions;
    private readonly object _publishing = new();
    private readonly SemaphoreSlim _setup = new(1);
    private IIslandContext? _context;
    private HookServer? _server;
    private Connection _connection = Connection.NotConnected;
    private string? _main, _detail;
    private bool _disposed;

    public ClaudeCodeModule()
        : this(Path.Combine(SettingsFolder(), "settings.json"), DataFolder(), FixedPort, ClaudeWaits.Default, TimeProvider.System)
    {
    }

    public ClaudeCodeModule(string settingsPath, string dataFolder, int port, ClaudeWaits waits, TimeProvider time)
    {
        (_settings, _data, _port) = (settingsPath, dataFolder, port);
        _sessions = new(id => _context?.IsOn(id) ?? true, waits, time);
        _sessions.Changed += Refresh;
        _sessions.Notice += content => _context?.Notify(content, TimeSpan.FromSeconds(6));
    }

    public string Id => "claude-code";

    // Denemede gerçek ayar dosyasına dokunulmasın diye klasörler değiştirilebilir.
    private static string SettingsFolder() => Environment.GetEnvironmentVariable("MASTHEAD_CLAUDE_DIR")
        ?? Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");

    private static string DataFolder() => Environment.GetEnvironmentVariable("MASTHEAD_CLAUDE_DATA")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Masthead", "plugin-data", "claude-code");

    private string Url => $"http://127.0.0.1:{(_server?.Port ?? _port).ToString(CultureInfo.InvariantCulture)}{HookServer.Path}";

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        while (true)
        {
            await _setup.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                // Anahtar yoksa hiç bağlanılmamıştır; dinlemeye gerek yok.
                _sessions.ForgetClosed(ClaudeProcess.IsRunning);
                if (!_disposed && TokenFile.Read(_data) is { } token)
                {
                    if (_server is null && !Listen(token))
                        _connection = Connection.PortBusy;
                    else if (_server is not null)
                        _connection = Installed(token);
                }
                else if (_connection == Connection.Connected)
                    _connection = Connection.NotConnected;
            }
            finally
            {
                _setup.Release();
            }
            // Aynı içerik yeniden yayınlanmaz.
            Refresh();
            await Task.Delay(Look, ct).ConfigureAwait(false);
        }
    }

    private Connection Installed(string token) => !HookSettings.IsInstalled(_settings, _data, Url, token)
        ? _connection is Connection.Invalid or Connection.Failed ? _connection : Connection.NotConnected
        : HookSettings.Blocked(_settings) ? Connection.Blocked : Connection.Connected;

    private bool Listen(string token)
    {
        var server = new HookServer(_port, token, _sessions.HandleAsync);
        try
        {
            server.Start();
        }
        catch (SocketException e)
        {
            if (_connection != Connection.PortBusy)
                _context?.Log($"Cannot listen on port {_port.ToString(CultureInfo.InvariantCulture)}: {e.SocketErrorCode}");
            return false;
        }
        _server = server;
        _connection = Installed(token);
        return true;
    }

    public async Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        if (actionId is not (ClaudeSessions.ConnectAction or ClaudeSessions.DisconnectAction))
        {
            _sessions.Action(actionId);
            return;
        }
        await _setup.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_disposed)
                return;
            var result = actionId == ClaudeSessions.ConnectAction ? Connect() : HookSettings.Remove(_settings, _data);
            _context?.Log($"Claude Code hooks, {actionId}: {result}");
            _connection = result switch
            {
                SetupResult.Invalid => Connection.Invalid,
                SetupResult.Failed => Connection.Failed,
                null => Connection.PortBusy,
                _ when actionId == ClaudeSessions.DisconnectAction => Connection.NotConnected,
                _ => HookSettings.Blocked(_settings) ? Connection.Blocked : Connection.Connected,
            };
        }
        finally
        {
            _setup.Release();
        }
        if (actionId == ClaudeSessions.DisconnectAction)
            _sessions.Clear();
        Refresh();
    }

    /// <returns>Dinlenemiyorsa <c>null</c>; o zaman ayara dokunulmaz.</returns>
    private SetupResult? Connect()
    {
        string token;
        try
        {
            token = TokenFile.Ensure(_data);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SetupResult.Failed;
        }
        return _server is null && !Listen(token) ? null : HookSettings.Install(_settings, _data, Url, token);
    }

    public Task OnReplyAsync(string contentId, string replyId, string text, CancellationToken ct)
    {
        _sessions.Reply(replyId, text);
        return Task.CompletedTask;
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        _sessions.PanelOpen(open);
        return Task.CompletedTask;
    }

    public Task OnSettingsAsync(CancellationToken ct)
    {
        Refresh();
        return Task.CompletedTask;
    }

    /// <summary>Claude Code, eklenti gittikten sonra her adımda boşuna program çalıştırmasın.</summary>
    public async Task CleanUpAsync(CancellationToken ct)
    {
        await _setup.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (HookSettings.Remove(_settings, _data) is var result and (SetupResult.Invalid or SetupResult.Failed))
                throw new IOException($"Claude Code's settings are unchanged ({result})");
        }
        finally
        {
            _setup.Release();
        }
    }

    private void Refresh()
    {
        if (_context is not { } context)
            return;
        lock (_publishing)
        {
            if (_disposed)
                return;
            var view = _sessions.View(_connection, _port);
            Publish(context, view.Main, ClaudeSessions.MainId, ref _main);
            Publish(context, view.Detail, ClaudeSessions.DetailId, ref _detail);
        }
    }

    private static void Publish(IIslandContext context, IslandContent? content, string id, ref string? shown)
    {
        string? next = content is null ? null : JsonSerializer.Serialize(content);
        if (next == shown)
            return;
        shown = next;
        if (content is null)
            context.Remove(id);
        else
            context.Publish(content);
    }

    public async ValueTask DisposeAsync()
    {
        lock (_publishing)
            _disposed = true;
        // Önce istekler karar verilmeden yanıtlanır, sonra sunucu kapanır.
        _sessions.Close();
        // Tam o sırada açılan sunucu da kapansın.
        await _setup.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_server is { } server)
                await server.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _setup.Release();
        }
    }
}
