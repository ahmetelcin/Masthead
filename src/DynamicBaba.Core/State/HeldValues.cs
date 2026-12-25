using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.State;

/// <summary>Kullanıcının sürükleyebildiği bir denetim.</summary>
/// <param name="SliderId"><c>null</c> ise içeriğin süre çubuğu.</param>
public readonly record struct ControlRef(ContentKey Key, string? SliderId = null);

/// <summary>
/// Bırakılan denetimin değerini kısa süre korur. Modülün yolda olan eski değerleri bu sürede
/// gösterilmez; yoksa kaydırıcı önce geri, sonra yeniden ileri zıplardı.
/// </summary>
internal sealed class HeldValues(TimeProvider time)
{
    /// <summary>Değer tutsa bile beklenir: ileri geri sürüklemede aynı değer yolda iki kez olabilir.</summary>
    public static readonly TimeSpan MinHold = TimeSpan.FromSeconds(1);
    /// <summary>Modül isteği uygulamadıysa onun değerine dönülür.</summary>
    public static readonly TimeSpan MaxHold = TimeSpan.FromSeconds(3);

    private const double SliderTolerance = 0.02;
    private static readonly TimeSpan SeekTolerance = TimeSpan.FromSeconds(1.5);

    private sealed record Held(double Value, string Title, IslandTimeline? Timeline, long At);

    private readonly Dictionary<ControlRef, Held> _held = [];

    public bool Any => _held.Count > 0;

    public void Hold(ControlRef control, double value, IslandContent content)
    {
        var timeline = control.SliderId is null && content.Timeline is { } t ? t with { Position = t.Duration * value } : null;
        _held[control] = new Held(value, content.Title, timeline, time.GetTimestamp());
    }

    public void Drop(ControlRef control) => _held.Remove(control);

    /// <summary>Süresi dolan veya modülün doğruladığı değerleri bırakır.</summary>
    public bool Release(IReadOnlyDictionary<ContentKey, ContentEntry> contents)
    {
        bool released = false;
        foreach (var (control, held) in _held)
        {
            if (contents.TryGetValue(control.Key, out var entry) && !IsSettled(control, held, entry))
                continue;
            _held.Remove(control);
            released = true;
        }
        return released;
    }

    private bool IsSettled(ControlRef control, Held held, ContentEntry entry)
    {
        var elapsed = time.GetElapsedTime(held.At);
        if (elapsed >= MaxHold)
            return true;
        if (held.Timeline is { } wanted)
        {
            // Şarkı değiştiyse eski şarkının konumu tutulmaz.
            if (entry.Content.Timeline is not { } actual || !IsSameTrack(held.Title, wanted, entry.Content))
                return true;
            var gap = actual.PositionAt(time.GetElapsedTime(entry.ReceivedAt)) - wanted.PositionAt(elapsed);
            return elapsed >= MinHold && gap.Duration() <= SeekTolerance;
        }
        return Slider(entry.Content, control.SliderId) is not { } slider
            || (elapsed >= MinHold && Math.Abs(slider.Value - held.Value) <= SliderTolerance);
    }

    public ContentEntry Overlay(ContentEntry entry)
    {
        if (_held.Count == 0)
            return entry;

        var content = entry.Content;
        if (content.Sliders is { } sliders)
        {
            content = content with
            {
                Sliders = sliders.Select(s => _held.TryGetValue(new(entry.Key, s.Id), out var h) ? s with { Value = h.Value } : s).ToArray(),
            };
        }
        if (content.Timeline is { } timeline && _held.TryGetValue(new(entry.Key), out var held) && held.Timeline is { } wanted)
        {
            content = content with { Timeline = timeline with { Position = wanted.PositionAt(time.GetElapsedTime(held.At)) } };
            return new ContentEntry(entry.Key, content, time.GetTimestamp());
        }
        return entry with { Content = content };
    }

    public static IslandSlider? Slider(IslandContent content, string? id) => content.Sliders?.FirstOrDefault(s => s.Id == id);

    public static bool IsSameTrack(string title, IslandTimeline timeline, IslandContent content) =>
        content.Title == title && content.Timeline?.Duration == timeline.Duration;
}
