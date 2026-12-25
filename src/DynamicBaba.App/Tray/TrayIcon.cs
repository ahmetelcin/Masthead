using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Security;
using System.Windows.Forms;
using DynamicBaba.App.Logging;
using DynamicBaba.App.Modules;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Tray;

public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;

    public TrayIcon(IslandStateMachine state, ModuleSwitches switches, TestModule test, Action exit)
    {
        var show = new ToolStripMenuItem("Adayı göster");
        show.Click += (_, _) => state.SetHidden(HideReasons.User, !state.Hidden.HasFlag(HideReasons.User));
        var autoStart = new ToolStripMenuItem("Windows ile başlat");
        autoStart.Click += (_, _) => ToggleAutoStart(!autoStart.Checked);

        var modules = new ToolStripMenuItem("Modüller");
        foreach (var choice in switches.Choices)
            modules.DropDownItems.Add(new ToolStripMenuItem(choice.Name, null, (_, _) => switches.Set(choice.Id, !switches.IsOn(choice.Id))) { Tag = choice.Id });

        var tests = new ToolStripMenuItem("Test");
        tests.DropDownItems.Add("Sahte bildirim gönder", null, (_, _) => test.SendNotification());
        tests.DropDownItems.Add("İkiye böl", null, (_, _) => test.Split());
        tests.DropDownItems.Add("Sahte şarkı", null, (_, _) => test.PlaySong());
        tests.DropDownItems.Add("Geri sayım", null, (_, _) => test.StartCountdown());
        tests.DropDownItems.Add("Ses kanalları", null, (_, _) => test.ShowMixer());
        tests.DropDownItems.Add("Birleştir", null, (_, _) => test.Merge());
        tests.DropDownItems.Add("Adayı aç/kapat", null, (_, _) => state.TogglePinned());

        _menu = new ContextMenuStrip();
        _menu.Items.AddRange([show, autoStart, modules, new ToolStripSeparator(), tests, new ToolStripSeparator(),
            new ToolStripMenuItem("Çıkış", null, (_, _) => exit())]);
        _menu.Opening += (_, _) =>
        {
            show.Checked = !state.Hidden.HasFlag(HideReasons.User);
            autoStart.Checked = AutoStart.IsEnabled;
            foreach (ToolStripMenuItem item in modules.DropDownItems)
                item.Checked = switches.IsOn((string)item.Tag!);
        };

        _icon = new NotifyIcon { Icon = DrawIcon(), Text = "DynamicBaba", ContextMenuStrip = _menu, Visible = true };
    }

    private static void ToggleAutoStart(bool enabled)
    {
        try
        {
            AutoStart.Set(enabled);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException)
        {
            FileLog.Write("tray", "Başlangıç kaydı değiştirilemedi", e);
        }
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
