namespace Masthead.Core.Clipboard;

/// <summary>Kopyalananların ne kadar durduğu.</summary>
public enum ClipKeep { Hour, TenMinutes, Day, UntilClosed }

/// <param name="SkipSecrets">Kart numarası ve erişim anahtarı içeren yazılar geçmişe girmez.</param>
/// <param name="Keep">Sabitlenenler için geçerli değildir.</param>
public sealed record ClipSettings(bool SkipSecrets = true, ClipKeep Keep = ClipKeep.Hour)
{
    public static ClipSettings Default { get; } = new();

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
