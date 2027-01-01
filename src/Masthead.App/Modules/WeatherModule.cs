using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using Masthead.App.Platform;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using Masthead.Core.Weather;

namespace Masthead.App.Modules;

/// <summary>Open-Meteo'dan hava durumu. İnternete ancak şehir yazıldıysa çıkar.</summary>
/// <param name="openCity">Şehrin yazıldığı ayarı açar.</param>
/// <param name="host">Denemede sahte sunucu.</param>
internal sealed class WeatherModule(WeatherCity city, Action openCity, string? host = null) : IIslandModule
{
    private static readonly TimeSpan Refresh = TimeSpan.FromMinutes(30), Retry = TimeSpan.FromMinutes(2);
    /// <summary>Bundan eski hava gösterilmez.</summary>
    private static readonly TimeSpan TooOld = TimeSpan.FromHours(3);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1024 * 1024 };
    private readonly SemaphoreSlim _wake = new(0, 1);
    private IIslandContext? _context;
    private WeatherReport? _report;
    private string? _query;
    private long _readAt, _triedAt;
    private int _edits;
    private TimeSpan _again;

    public string Id => WeatherContent.ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("weather-client/1.0");
        city.Changed += Wake;
        GameMode.Changed += Wake;
        while (true)
        {
            if (_edits != city.Edits || _query != city.Query)
                (_edits, _query, _report, _again) = (city.Edits, city.Query, null, TimeSpan.Zero);
            if (_report is null)
                Show();
            if (_query is not null && (!GameMode.Quiet || _again == TimeSpan.Zero) && Stopwatch.GetElapsedTime(_triedAt) >= _again)
                await ReadAsync(_query, ct);
            Show();
            var wait = Timeout.InfiniteTimeSpan;
            if (_query is not null)
            {
                // Saat başında ilk saat düşer; sayfa o zaman da yenilenir.
                var hour = TimeSpan.FromHours(1) - TimeSpan.FromTicks(DateTime.UtcNow.TimeOfDay.Ticks % TimeSpan.TicksPerHour);
                var next = _again - Stopwatch.GetElapsedTime(_triedAt);
                // Oyun bitince ayrıca uyandırılır.
                wait = next < hour && !GameMode.Quiet ? next : hour;
                wait = wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
            }
            await _wake.WaitAsync(wait, ct);
        }
    }

    private async Task ReadAsync(string query, CancellationToken ct)
    {
        string status;
        try
        {
            var place = city.Place;
            if (place is null)
            {
                place = OpenMeteo.ReadPlace(await _http.GetStringAsync(OpenMeteo.Search(query, host ?? OpenMeteo.SearchHost), ct));
                if (place is null)
                {
                    (_again, _triedAt) = (TimeSpan.FromDays(1), Stopwatch.GetTimestamp());
                    Report(query, Texts.Get("weather.noCity"));
                    return;
                }
                city.Found(query, place);
            }
            _report = OpenMeteo.ReadForecast(await _http.GetStringAsync(OpenMeteo.Forecast(place, host ?? OpenMeteo.ForecastHost), ct));
            _readAt = Stopwatch.GetTimestamp();
            (status, _again) = ($"{place.Name}, {place.Region}", Refresh);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException or JsonException)
        {
            (status, _again) = (Texts.Get("weather.unreachable"), Retry);
            _context!.Log($"Couldn't get the weather: {(e as HttpRequestException)?.StatusCode?.ToString() ?? e.GetType().Name}");
        }
        _triedAt = Stopwatch.GetTimestamp();
        Report(query, status);
    }

    private void Report(string query, string status)
    {
        if (city.Query == query)
            city.Report(status);
    }

    private void Show()
    {
        if (_report is not null && Stopwatch.GetElapsedTime(_readAt) > TooOld)
            _report = null;
        _context!.Publish(_report is { } report && city.Place is { } place ? WeatherContent.Build(place, report, DateTimeOffset.UtcNow)
            : WeatherContent.Empty(_query is null ? Texts.Get("weather.chooseCity") : city.Status, choose: city.Place is null));
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        if (actionId == WeatherContent.CityAction)
            openCity();
        return Task.CompletedTask;
    }

    /// <summary>Uzun uykudan sonra beklenmeden tazelenir.</summary>
    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        if (open)
            Wake();
        return Task.CompletedTask;
    }

    private void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // Zaten uyanmak üzere.
        }
    }

    public ValueTask DisposeAsync()
    {
        city.Changed -= Wake;
        GameMode.Changed -= Wake;
        _http.Dispose();
        return ValueTask.CompletedTask;
    }
}
