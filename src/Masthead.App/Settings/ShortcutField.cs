using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Masthead.App.Platform;
using Masthead.Core.Languages;
using Masthead.Core.State;
using static Masthead.App.Settings.SettingsParts;

namespace Masthead.App.Settings;

/// <summary>Kısayolun düğmesi: basınca yeni tuşları bekler, Esc vazgeçer.</summary>
internal sealed class ShortcutField : StackPanel
{
    private readonly HotKey _hotKey;
    private readonly string _name, _about;
    private readonly Button _keys, _remove;
    private readonly TextBlock _note = Note("");
    private bool _waiting;

    /// <param name="name">Ekran okuyucunun söylediği ad.</param>
    /// <param name="about">Kısayolun ne yaptığı.</param>
    public ShortcutField(HotKey hotKey, string name, string about)
    {
        (_hotKey, _name, _about) = (hotKey, name, about);
        _keys = TextButton("", () => Wait(true));
        _remove = TextButton(Texts.Get("shortcut.remove"), () =>
        {
            _hotKey.Set(null);
            Show();
        });
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { _keys, _remove } });
        Children.Add(_note);
        _keys.PreviewKeyDown += OnKey;
        _keys.LostKeyboardFocus += (_, _) => Wait(false);
        Unloaded += (_, _) => Wait(false);
        Show();
    }

    private void Wait(bool waiting)
    {
        if (_waiting == waiting)
            return;
        _waiting = waiting;
        _hotKey.Pause(waiting);
        if (waiting)
            _keys.Focus();
        Show();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!_waiting)
            return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            Wait(false);
            return;
        }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;
        var pressed = Keyboard.Modifiers;
        var shortcut = new Shortcut(
            (pressed.HasFlag(ModifierKeys.Alt) ? ShortcutModifiers.Alt : 0) | (pressed.HasFlag(ModifierKeys.Control) ? ShortcutModifiers.Ctrl : 0)
            | (pressed.HasFlag(ModifierKeys.Shift) ? ShortcutModifiers.Shift : 0) | (pressed.HasFlag(ModifierKeys.Windows) ? ShortcutModifiers.Win : 0),
            KeyInterop.VirtualKeyFromKey(key));
        if (!_hotKey.Accepts(shortcut))
        {
            _note.Text = _hotKey.AllowsSingle ? Texts.Get("shortcut.unusableSingle") : Texts.Get("shortcut.unusable");
            return;
        }
        _hotKey.Set(shortcut);
        Wait(false);
    }

    private void Show()
    {
        _keys.Content = _waiting ? Texts.Get("shortcut.waiting") : _hotKey.Shortcut?.ToString() ?? Texts.Get("shortcut.choose");
        AutomationProperties.SetName(_keys, $"{_name}: {_keys.Content}");
        _remove.Visibility = _hotKey.Shortcut is null || _waiting ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        _note.Text = _waiting ? _hotKey.AllowsSingle ? Texts.Get("shortcut.waitingSingle") : Texts.Get("shortcut.waitingNote") : _hotKey.IsTaken ? Texts.Get("shortcut.taken")
            : _hotKey.Shortcut is not null && _hotKey.Unreachable() is { } game ? Texts.Format("shortcut.elevated", ("game", game))
            : _hotKey.Shortcut is { IsSingle: true } ? $"{_about} {Texts.Get("shortcut.singleNote")}" : _about;
    }
}
