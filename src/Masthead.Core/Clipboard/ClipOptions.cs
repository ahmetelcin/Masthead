namespace Masthead.Core.Clipboard;

/// <summary>Kopyalananların ne kadar durduğu.</summary>
public enum ClipKeep { Hour, TenMinutes, Day, UntilClosed }

/// <param name="SkipSecrets"><see cref="ClipSecret"/> kesin biçimlerini içeren yazılar geçmişe girmez.</param>
/// <param name="Keep">Sabitlenenler için geçerli değildir.</param>
public sealed record ClipSettings(bool SkipSecrets = true, ClipKeep Keep = ClipKeep.Hour)
{
    public static ClipSettings Default { get; } = new();

    // Kurucuya yeni parametre eklenmez; bkz. IslandContent.

    /// <summary><see cref="ClipSuspect"/> yazıları gizlenir, tutulmazsa kısa sürede silinir.</summary>
    public bool MaskSuspects { get; init; } = true;

    /// <summary>Ekran kilitlenince sabitlenenler dahil hepsi silinir.</summary>
    public bool ClearOnLock { get; init; }

    /// <summary>Bunlardan kopyalananlar tutulmaz.</summary>
    public IReadOnlyList<string> Programs { get; init; } = ClipSource.DefaultPrograms;

    /// <summary><c>null</c> ise ada kapanana kadar.</summary>
    public TimeSpan? Lifetime => Keep switch
    {
        ClipKeep.TenMinutes => TimeSpan.FromMinutes(10),
        ClipKeep.Hour => TimeSpan.FromHours(1),
        ClipKeep.Day => TimeSpan.FromDays(1),
        _ => null,
    };
}

/// <summary>Ayarlar ile pano modülünün ortak hâli. Her thread'den kullanılabilir.</summary>
public sealed class ClipOptions(ClipSettings settings)
{
    private volatile ClipSettings _settings = settings;

    public ClipSettings Settings => _settings;

    public event Action? Changed;

    public void Set(ClipSettings value)
    {
        if (value == _settings)
            return;
        _settings = value;
        Changed?.Invoke();
    }
}
