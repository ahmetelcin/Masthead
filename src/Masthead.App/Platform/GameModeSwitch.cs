namespace Masthead.App.Platform;

/// <summary>Modüllerin gördüğü oyun modu düğmesi.</summary>
/// <param name="toggle">Her thread'den çağrılabilmeli.</param>
internal sealed class GameModeSwitch(Action toggle)
{
    private volatile bool _on;

    /// <summary>Her thread'den okunabilir.</summary>
    public bool IsOn => _on;

    public event Action? Changed;

    public void Toggle() => toggle();

    public void Show(bool on)
    {
        if (_on == on)
            return;
        _on = on;
        Changed?.Invoke();
    }
}
