using System.Buffers.Binary;

namespace Masthead.Core.Content;

/// <summary>Modüllerden gelen veriyi adanın çizebileceği sınırlara indirger. Verinin kendisi hata fırlatmıyorsa hata fırlatmaz.</summary>
public static class ContentRules
{
    public const int MaxId = 64;
    public const int MaxTitle = 80;
    public const int MaxText = 300;
    public const int MaxLongText = 4000;
    public const int MaxLabel = 24;
    public const int MaxActions = 9;
    public const int MaxSliders = 8;
    public const int MaxSources = 12;
    public const int MaxRows = 8;
    /// <summary>Satırları sırayla gelen listede.</summary>
    public const int MaxInboxRows = 21;
    public const int MaxRowText = 40;
    public const int MaxFacts = 4;
    public const int MaxFactText = 24;
    public const int MaxGraphPoints = 240;
    public const int MaxFiles = 100, MaxPath = 32_767;
    /// <summary>Bundan yavaş çalan durmuş sayılır.</summary>
    public const double MinRate = 0.01, MaxRate = 16;
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(99);
    public const int MaxPngBytes = 256 * 1024;
    public const int MaxPngSide = 512;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static double? Fraction(double? value) => value is { } v && double.IsFinite(v) ? Math.Clamp(v, 0, 1) : null;

    /// <returns>Temizlenmiş içerik; kimliği geçersizse <c>null</c>.</returns>
    public static IslandContent? Normalize(IslandContent? content)
    {
        if (content is null || !IsValidId(content.Id))
            return null;

        return content with
        {
            Title = Clip(content.Title, MaxTitle) ?? "",
            Text = Clip(content.Text, MaxText),
            LongText = ClipLines(content.LongText, MaxLongText),
            Badge = Normalize(content.Badge),
            PageIcon = Normalize(content.PageIcon),
            BadgeProgress = Fraction(content.BadgeProgress),
            Icon = Normalize(content.Icon),
            Progress = Fraction(content.Progress),
            Actions = Normalize(content.Actions),
            Timeline = Normalize(content.Timeline),
            Sliders = Normalize(content.Sliders),
            Rows = Normalize(content.Rows, content.Layout == IslandLayout.Inbox, content.Layout == IslandLayout.Apps ? Apps.AppContent.Max : null),
            Facts = Normalize(content.Facts),
            Sources = Normalize(content.Sources),
            Layout = Enum.IsDefined(content.Layout) ? content.Layout : IslandLayout.Auto,
            JoinTo = Normalize(content.JoinTo),
            CompanionOf = Normalize(content.CompanionOf),
            Replaces = Normalize(content.Replaces),
            Calendar = Normalize(content.Calendar),
            Weather = content.Weather is { } weather ? weather with { Place = Clip(weather.Place, MaxTitle) ?? "", Feels = Clip(weather.Feels, MaxTitle) ?? "", Hours = Normalize(weather.Hours, inbox: false) ?? [], Days = Normalize(weather.Days, inbox: false) ?? [] } : null,
            OfRow = IsValidId(content.OfRow) ? content.OfRow : null,
            Reply = content.Reply is { } reply && IsValidId(reply.Id) ? reply with { Placeholder = Clip(reply.Placeholder, MaxRowText) ?? "" } : null,
        };
    }

    /// <returns>Temizlenmiş katman; kimliği geçersizse veya gösterecek bir şeyi yoksa <c>null</c>.</returns>
    public static IslandOverlay? NormalizeOverlay(IslandOverlay? overlay)
    {
        if (overlay is null || !IsValidId(overlay.Id))
            return null;
        var (title, rows) = (Clip(overlay.Title, MaxTitle), Normalize(overlay.Rows, inbox: false) ?? []);
        return title is null && rows.Length == 0 ? null : overlay with { Title = title, Rows = rows };
    }

    private static ContentKey? Normalize(ContentKey? key) => key is { } k && IsValidId(k.ModuleId) && IsValidId(k.ContentId) ? k : null;

    private static IslandCalendar? Normalize(IslandCalendar? calendar)
    {
        // Izgara tam altı haftadır; eksik veya boş gün varsa hiç çizilmez.
        if (calendar?.Days?.Take(Calendar.CalendarContent.GridDays + 1).ToArray() is not { Length: Calendar.CalendarContent.GridDays } days
            || days.Any(d => d is null || !IsValidId(d.Id)))
            return null;
        return calendar with
        {
            Month = Clip(calendar.Month, MaxTitle) ?? "",
            Days = [.. days.Select(d => d with { Label = Clip(d.Label, MaxLabel) ?? "", Name = Clip(d.Name, MaxTitle) ?? "" })],
            DayTitle = Clip(calendar.DayTitle, MaxTitle) ?? "",
            Events = Normalize(calendar.Events, inbox: true) ?? [],
            Empty = Clip(calendar.Empty, MaxText) ?? "",
        };
    }

    private static IslandTimeline? Normalize(IslandTimeline? timeline)
    {
        if (timeline is null || timeline.Duration <= TimeSpan.Zero)
            return null;
        var duration = timeline.Duration > MaxDuration ? MaxDuration : timeline.Duration;
        return timeline with
        {
            Duration = duration,
            Position = TimeSpan.FromTicks(Math.Clamp(timeline.Position.Ticks, 0, duration.Ticks)),
            Rate = double.IsFinite(timeline.Rate) && timeline.Rate >= MinRate ? Math.Min(timeline.Rate, MaxRate) : 0,
        };
    }

    private static IslandSlider[]? Normalize(IReadOnlyList<IslandSlider>? sliders)
    {
        var valid = sliders?
            .Where(s => s is not null && IsValidId(s.Id) && double.IsFinite(s.Value))
            .DistinctBy(s => s.Id)
            .Take(MaxSliders)
            .Select(s => s with { Label = Clip(s.Label, MaxLabel) ?? s.Id, Value = Math.Clamp(s.Value, 0, 1), Action = Normalize(s.Action) })
            .ToArray();
        return valid is { Length: > 0 } ? valid : null;
    }

    private static IslandRow[]? Normalize(IReadOnlyList<IslandRow>? rows, bool inbox, int? max = null)
    {
        var valid = rows?
            .Where(r => r is not null && IsValidId(r.Id))
            .DistinctBy(r => r.Id)
            .Take(max ?? (inbox ? MaxInboxRows : MaxRows))
            .Select(r => r with
            {
                // Notu olmayan liste satırında ad bütün satırı kullanır.
                Label = Clip(r.Label, inbox && r.Note is null ? MaxTitle : MaxLabel) ?? r.Id,
                Text = Clip(r.Text, MaxRowText) ?? "",
                Icon = Normalize(r.Icon),
                Note = Clip(r.Note, MaxRowText),
                Action = IsValidId(r.Action) ? r.Action : null,
                Peek = IsValidId(r.Peek) ? r.Peek : null,
                Files = r.Files?.Where(f => f is { Length: > 0 and <= MaxPath }).Take(MaxFiles).ToArray(),
                Graph = NormalizeGraph(r.Graph),
                Value = r.Value is { } v && double.IsFinite(v) ? Math.Clamp(v, 0, 1) : null,
            })
            .ToArray();
        return valid is { Length: > 0 } ? valid : null;
    }

    /// <summary>Eklentinin sonradan değiştirebileceği liste kopyalanır.</summary>
    private static double[]? NormalizeGraph(IReadOnlyList<double>? points) =>
        points?.TakeLast(MaxGraphPoints).Select(p => double.IsFinite(p) ? Math.Clamp(p, 0, 1) : 0).ToArray() is { Length: > 1 } valid ? valid : null;

    private static IslandSource[]? Normalize(IReadOnlyList<IslandSource>? sources)
    {
        var valid = sources?
            .Where(s => s is not null && IsValidId(s.Id))
            .DistinctBy(s => s.Id)
            .Take(MaxSources)
            .Select(s => s with { Label = Clip(s.Label, MaxLabel) ?? s.Id, Icon = Normalize(s.Icon) })
            .ToArray();
        return valid is { Length: > 0 } ? valid : null;
    }

    private static IslandFact[]? Normalize(IReadOnlyList<IslandFact>? facts)
    {
        var valid = facts?
            .Where(f => f is not null && !string.IsNullOrWhiteSpace(f.Text))
            .Take(MaxFacts)
            .Select(f => f with { Text = Clip(f.Text, MaxFactText)!, Icon = Normalize(f.Icon) })
            .ToArray();
        return valid is { Length: > 0 } ? valid : null;
    }

    private static IslandAction[]? Normalize(IReadOnlyList<IslandAction>? actions)
    {
        // Modül listeyi sonradan değiştirebilir; kopyası alınır.
        var valid = actions?
            .Select(Normalize)
            .OfType<IslandAction>()
            .Take(MaxActions)
            .ToArray();
        return valid is { Length: > 0 } ? valid : null;
    }

    private static IslandAction? Normalize(IslandAction? action) => action is not null && IsValidId(action.Id)
        ? action with { Label = Clip(action.Label, MaxLabel) ?? action.Id, Icon = Normalize(action.Icon) }
        : null;

    private static IslandIcon? Normalize(IslandIcon? icon)
    {
        if (icon is null)
            return null;
        if (icon.Png is { } png && IsAcceptablePng(png))
            return new IslandIcon(Png: png);
        return icon.Glyph is { Length: > 0 and <= 2 } glyph ? new IslandIcon(glyph) : null;
    }

    /// <summary>Boyutu çözmeden, başlıktaki genişlik/yükseklikten okur; dev resimler hiç açılmaz.</summary>
    private static bool IsAcceptablePng(ReadOnlySpan<byte> png)
    {
        if (png.Length is < 24 or > MaxPngBytes || !png.StartsWith(PngSignature))
            return false;
        uint width = BinaryPrimitives.ReadUInt32BigEndian(png[16..]);
        uint height = BinaryPrimitives.ReadUInt32BigEndian(png[20..]);
        return width is > 0 and <= MaxPngSide && height is > 0 and <= MaxPngSide;
    }

    private static bool IsValidId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= MaxId;

    private static string? Clip(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        return Cut(text.ReplaceLineEndings(" ").Trim(), max);
    }

    private static string? ClipLines(string? text, int max) =>
        string.IsNullOrWhiteSpace(text) ? null : Cut(text.ReplaceLineEndings("\n").Trim(), max);

    private static string Cut(string text, int max)
    {
        if (text.Length <= max)
            return text;
        int cut = max - 1;
        if (char.IsHighSurrogate(text[cut - 1]))
            cut--;
        return text[..cut] + "…";
    }
}
