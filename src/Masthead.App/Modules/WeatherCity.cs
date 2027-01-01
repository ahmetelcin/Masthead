using System.IO;
using System.Text.Json;
using Masthead.Core.Languages;
using Masthead.Core.Weather;

namespace Masthead.App.Modules;

/// <summary>Kullanıcının yazdığı şehir. Windows'un konum izni kullanılmaz.</summary>
public sealed class WeatherCity
{
    private const int MaxLength = 80;

    private readonly string? _file;

    /// <param name="Place">Adı aranıp bulununca dolar.</param>
    private sealed record Saved(string Query, WeatherPlace? Place);

    private Saved? _saved;

    /// <param name="file"><c>null</c> ise saklanmaz.</param>
    public WeatherCity(string? file)
    {
        _file = file;
        try
        {
            _saved = file is not null && File.Exists(file) ? JsonSerializer.Deserialize<Saved>(File.ReadAllText(file)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            _saved = null;
        }
    }

    public string? Query => _saved?.Query;

    public WeatherPlace? Place => _saved?.Place;

    /// <summary>Her yazışta artar: aynı şehir yeniden yazılınca da yeniden aranmalı.</summary>
    public int Edits { get; private set; }

    /// <summary>Ayarlarda görünen durum.</summary>
    public string Status { get; private set; } = Texts.Get("weather.searching");

    public event Action? Changed;

    /// <summary>Herhangi bir thread'den gelebilir.</summary>
    public event Action? StatusChanged;

    /// <returns>Kabul edilmediyse nedeni.</returns>
    public string? Set(string text)
    {
        text = text.Trim();
        if (text.Length is < 2 or > MaxLength || !text.Any(char.IsLetterOrDigit))
            return Texts.Get("weather.writeCity");
        Status = Texts.Get("weather.searching");
        Save(new Saved(text, null));
        Edits++;
        Changed?.Invoke();
        return null;
    }

    public void Remove()
    {
        Save(null);
        Edits++;
        Changed?.Invoke();
    }

    /// <param name="query">Ararken kullanıcı başka şehir yazdıysa sonuç yok sayılır.</param>
    public void Found(string query, WeatherPlace place)
    {
        if (_saved is { } saved && saved.Query == query)
            Save(new Saved(query, place));
    }

    public void Report(string status)
    {
        if (status == Status)
            return;
        Status = status;
        StatusChanged?.Invoke();
    }

    private void Save(Saved? saved)
    {
        _saved = saved;
        if (_file is null)
            return;
        try
        {
            if (saved is null)
                File.Delete(_file);
            else
                File.WriteAllText(_file, JsonSerializer.Serialize(saved));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Logging.FileLog.Write("weather", "Couldn't save the city", e);
        }
    }
}
