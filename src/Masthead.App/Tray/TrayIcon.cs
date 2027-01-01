using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Masthead.App.Island;
using Masthead.App.Modules;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.App.Tray;

internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;

    public TrayIcon(IslandStateMachine state, IslandScreens screens, TestModule test, Action openSettings, Action exit)
    {
        var show = new ToolStripMenuItem(Texts.Get("general.show"), null,
            (_, _) => state.SetHidden(HideReasons.User, !state.Hidden.HasFlag(HideReasons.User)));
        // Ada oyunda gizliyken de ulaşılabilen yer.
        var game = new ToolStripMenuItem(Texts.Get("game.mode"), null, (_, _) => screens.ToggleGame());
        _menu = new ContextMenuStrip();
        _menu.Items.AddRange([show, game, new ToolStripMenuItem(Texts.Get("menu.settings"), null, (_, _) => openSettings()), new ToolStripSeparator(),
            new ToolStripMenuItem(Texts.Get("tray.exit"), null, (_, _) => exit())]);
        _menu.Opening += (_, _) =>
        {
            show.Checked = !state.Hidden.HasFlag(HideReasons.User);
            game.Checked = screens.Play.IsOn(state.GameOptions);
        };
        AddTests(state, test);

        _icon = new NotifyIcon { Icon = DrawIcon(), Text = "Masthead", ContextMenuStrip = _menu, Visible = true };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                openSettings();
        };
    }

    [Conditional("DEBUG")]
    private void AddTests(IslandStateMachine state, TestModule test)
    {
        var tests = new ToolStripMenuItem("Test");
        tests.DropDownItems.Add("Send fake notification", null, (_, _) => test.SendNotification());
        tests.DropDownItems.Add("Split", null, (_, _) => test.Split());
        tests.DropDownItems.Add("Fake song", null, (_, _) => test.PlaySong());
        tests.DropDownItems.Add("Countdown", null, (_, _) => test.StartCountdown());
        tests.DropDownItems.Add("Volume channels", null, (_, _) => test.ShowMixer());
        tests.DropDownItems.Add("Merge", null, (_, _) => test.Merge());
        tests.DropDownItems.Add("Open or close the island", null, (_, _) => state.TogglePinned());
        _menu.Items.Insert(3, tests);
    }

    /// <summary>Açık ve koyu görev çubuğunda seçilebilen, beyaz çerçeveli siyah hap.</summary>
    private static Icon DrawIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        using (var line = new Pen(Color.White, 16) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var fill = new Pen(Color.Black, 11) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawLine(line, 9, 16, 23, 16);
            g.DrawLine(fill, 9, 16, 23, 16);
        }
        // Tanıtıcı uygulama kapanana kadar kullanılır, Windows süreçle birlikte serbest bırakır.
        return Icon.FromHandle(bitmap.GetHicon());
    }

    public void Dispose()
    {
        _icon.Visible = false; // Yoksa simge, üzerine gelinene kadar tray'de kalır.
        _icon.Dispose();
        _menu.Dispose();
    }
}
