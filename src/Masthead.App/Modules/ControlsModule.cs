using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Masthead.App.Platform;
using Masthead.Core.Controls;
using Masthead.Core.Modules;
using Windows.Devices.Radios;

namespace Masthead.App.Modules;

/// <summary>Wi-Fi, Bluetooth, mikrofon, oyun modu, parlaklık, ses çıkışı, ekran görüntüsü ve kilit. Yalnızca kullanıcı basınca değiştirir.</summary>
/// <param name="game">Oyun modu; okumak her thread'den, değiştirmek arayüz thread'ine bırakılarak.</param>
/// <param name="closePanel">Açık ada ekran görüntüsüne girmesin.</param>
internal sealed partial class ControlsModule(Microphones microphones, GameModeSwitch game, Action closePanel) : IIslandModule
{
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(2), ConfirmTime = TimeSpan.FromSeconds(4), CloseTime = TimeSpan.FromMilliseconds(450);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly Lock _gate = new();
    private IIslandContext? _context;
    private LaptopBrightness? _brightness;
    private IReadOnlyList<Radio> _radios = [];
    private ControlsState? _shown;
    private volatile bool _open, _outputs, _newRadios = true;
    private int? _level;
    private string? _confirm;
    private long _confirmAt;

    public string Id => ControlsContent.ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        if (LaptopBrightness.CanSet)
            _brightness = new LaptopBrightness(level => { _level = level; Wake(); });
        microphones.Changed += Wake;
        game.Changed += Wake;
        while (true)
        {
            if (_newRadios)
            {
                _newRadios = false;
                _radios = await ReadRadiosAsync();
            }
            Refresh();
            // Panel kapalıyken yalnızca susturulmuş mikrofon izlenir: başka yerden açılırsa kırmızı nokta kalkmalı.
            await _wake.WaitAsync(_open || _shown?.Microphone == false ? Poll : Timeout.InfiniteTimeSpan, ct);
        }
    }

    /// <returns>Windows'un radyo hizmeti çalışmıyorsa boş; öteki düğmeler yine çalışır.</returns>
    private async Task<IReadOnlyList<Radio>> ReadRadiosAsync()
    {
        try
        {
            return await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed ? await Radio.GetRadiosAsync() : [];
        }
        catch (Exception e)
        {
            _context!.Log($"Couldn't read Wi-Fi and Bluetooth: {e.Message}");
            return [];
        }
    }

    private void Refresh()
    {
        lock (_gate)
        {
            if (_confirm is not null && Stopwatch.GetElapsedTime(_confirmAt) > ConfirmTime)
                _confirm = null;
            var state = new ControlsState(IsOn(RadioKind.WiFi), IsOn(RadioKind.Bluetooth), ReadMicrophone(), _brightness is null ? null : _level, _confirm) { Game = game.IsOn };
            if (state == _shown)
                return;
            _shown = state;
            _context!.Publish(ControlsContent.Build(state));
        }
    }

    private bool? IsOn(RadioKind kind) => Find(kind)?.State switch
    {
        RadioState.On => true,
        RadioState.Off => false,
        _ => null, // Tuşla veya BIOS'tan kapatılmış; buradan açılamaz.
    };

    private Radio? Find(RadioKind kind) => _radios.FirstOrDefault(r => r.Kind == kind);

    private bool? ReadMicrophone()
    {
        try
        {
            return microphones.Refresh() is { } muted ? !muted : null;
        }
        catch (COMException)
        {
            return _shown?.Microphone; // Aygıt tam o anda çıkarıldı; sonraki okumada düzelir.
        }
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        _open = open;
        if (open)
            _newRadios = true;
        else
            _confirm = null;
        if (!open && _outputs)
        {
            _outputs = false;
            _context?.Remove(ControlsContent.OutputsId);
        }
        Wake();
        return Task.CompletedTask;
    }

    public Task OnSliderAsync(string contentId, string sliderId, double value, CancellationToken ct)
    {
        int level = (int)Math.Round(value * 100);
        if (!LaptopBrightness.Set(level))
            _context!.Log("Couldn't change the brightness");
        _level = level;
        Refresh();
        return Task.CompletedTask;
    }

    public async Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        try
        {
            switch (actionId)
            {
                case ControlsContent.Wifi:
                    await ToggleAsync(RadioKind.WiFi, actionId);
                    break;
                case ControlsContent.Bluetooth:
                    await ToggleAsync(RadioKind.Bluetooth, actionId);
                    break;
                case ControlsContent.Microphone:
                    microphones.Set(mute: _shown?.Microphone == true);
                    break;
                case ControlsContent.Game:
                    game.Toggle();
                    break;
                case ControlsContent.Output:
                    _outputs = !_outputs;
                    ShowOutputs();
                    break;
                case ControlsContent.Capture:
                    closePanel();
                    await Task.Delay(CloseTime, ct);
                    Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true })?.Dispose();
                    break;
                case ControlsContent.Lock:
                    if (!LockWorkStation())
                        throw new Win32Exception();
                    break;
                case var _ when ControlsContent.Chosen(actionId) is { } device:
                    OutputDevices.Select(device);
                    ShowOutputs();
                    break;
            }
        }
        catch (Exception e) when (e is COMException or Win32Exception)
        {
            _context!.Log($"Action failed ({(ControlsContent.Chosen(actionId) is null ? actionId : ControlsContent.Output)}): {e.Message}");
        }
        Refresh();
        Wake();
    }

    private void ShowOutputs()
    {
        if (_outputs)
            _context!.Publish(ControlsContent.Outputs(OutputDevices.Read()));
        else
            _context!.Remove(ControlsContent.OutputsId);
    }

    /// <summary>Açmak hemen olur, kapatmak ikinci basışı bekler.</summary>
    private async Task ToggleAsync(RadioKind kind, string id)
    {
        if (Find(kind) is not { } radio)
            return;
        bool on = radio.State != RadioState.On;
        lock (_gate)
        {
            bool confirmed = _confirm == id && Stopwatch.GetElapsedTime(_confirmAt) <= ConfirmTime;
            (_confirm, _confirmAt) = on || confirmed || !ControlsContent.NeedsConfirm(id) ? (null, 0) : (id, Stopwatch.GetTimestamp());
            if (_confirm is not null)
                return;
        }
        var result = await radio.SetStateAsync(on ? RadioState.On : RadioState.Off);
        if (result != RadioAccessStatus.Allowed)
            _context!.Log($"Couldn't switch {kind}: {result}");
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
        microphones.Changed -= Wake;
        game.Changed -= Wake;
        _brightness?.Dispose();
        return ValueTask.CompletedTask;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LockWorkStation();
}
