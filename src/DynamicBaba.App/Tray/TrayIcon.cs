using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Security;
using System.Windows.Forms;
using DynamicBaba.App.Logging;
using DynamicBaba.App.Modules;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.Notifications;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Tray;

public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;

    public TrayIcon(IslandStateMachine state, ModuleSwitches switches, NoticeOptions notices, TestModule test, Action exit)
    {
        var show = new ToolStripMenuItem("Adayı göster");
        show.Click += (_, _) => state.SetHidden(HideReasons.User, !state.Hidden.HasFlag(HideReasons.User));
        var autoStart = new ToolStripMenuItem("Windows ile başlat");
        autoStart.Click += (_, _) => ToggleAutoStart(!autoStart.Checked);

        var modules = new ToolStripMenuItem("Modüller");
        foreach (var choice in switches.Choices)
            modules.DropDownItems.Add(new ToolStripMenuItem(choice.Name, null, (_, _) => switches.Set(choice.Id, !switches.IsOn(choice.Id))) { Tag = choice.Id });

        var closed = new ToolStripMenuItem("Kapalı ada");
        closed.DropDownItems.Add(SlotMenu("Boşta", state, l => l.Idle, (l, v) => l with { Idle = v }, music: false));
        closed.DropDownItems.Add(SlotMenu("Müzik çalarken", state, l => l.Music, (l, v) => l with { Music = v }, music: true));
        closed.DropDownItems.Add(new ToolStripSeparator());
        closed.DropDownItems.Add("Varsayılana dön", null, (_, _) => state.SetLayouts(ClosedLayouts.Default));

        var lyrics = new ToolStripMenuItem("Şarkı sözü");
        AddChoices(lyrics, () => state.Lyrics.Mode, v => state.SetLyrics(state.Lyrics with { Mode = v }),
            (LyricsMode.Off, "Kapalı"), (LyricsMode.PanelOnly, "Yalnızca ada açıkken"),
            (LyricsMode.WhenClear, "Orada pencere yokken"), (LyricsMode.Always, "Her zaman"));
        lyrics.DropDownItems.Add(new ToolStripSeparator());
        AddChoices(lyrics, () => state.Lyrics.Place, v => state.SetLyrics(state.Lyrics with { Place = v }),
            (LyricsPlace.Below, "Altta"), (LyricsPlace.Left, "Solda"), (LyricsPlace.Right, "Sağda"));

        var notice = new ToolStripMenuItem("Bildirimler");
        notice.DropDownItems.Add("Metni gizle"); // Alt menü oku görünsün diye; açılırken yeniden kurulur.
        notice.DropDownOpening += (_, _) => FillNotices(notice, notices);

        var tests = new ToolStripMenuItem("Test");
        tests.DropDownItems.Add("Sahte bildirim gönder", null, (_, _) => test.SendNotification());
        tests.DropDownItems.Add("İkiye böl", null, (_, _) => test.Split());
        tests.DropDownItems.Add("Sahte şarkı", null, (_, _) => test.PlaySong());
        tests.DropDownItems.Add("Geri sayım", null, (_, _) => test.StartCountdown());
        tests.DropDownItems.Add("Ses kanalları", null, (_, _) => test.ShowMixer());
        tests.DropDownItems.Add("Birleştir", null, (_, _) => test.Merge());
        tests.DropDownItems.Add("Adayı aç/kapat", null, (_, _) => state.TogglePinned());

        _menu = new ContextMenuStrip();
        _menu.Items.AddRange([show, autoStart, modules, closed, lyrics, notice, new ToolStripSeparator(), tests, new ToolStripSeparator(),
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

    private static void FillNotices(ToolStripMenuItem menu, NoticeOptions options)
    {
        menu.DropDownItems.Clear();
        var settings = options.Settings;
        menu.DropDownItems.Add(new ToolStripMenuItem("Metni gizle", null,
            (_, _) => options.Set(options.Settings with { HideText = !options.Settings.HideText })) { Checked = settings.HideText });
        if (options.Apps is not { Count: > 0 } apps)
            return;
        menu.DropDownItems.Add(new ToolStripSeparator());
        foreach (var app in apps)
            menu.DropDownItems.Add(new ToolStripMenuItem(app.Name.Replace("&", "&&", StringComparison.Ordinal), null,
                (_, _) => options.Set(options.Settings.Toggle(app))) { Checked = settings.Shows(app.Id) });
    }

    private static void AddChoices<T>(ToolStripMenuItem menu, Func<T> get, Action<T> set, params (T Value, string Name)[] choices) where T : struct
    {
        foreach (var (value, name) in choices)
        {
            var item = new ToolStripMenuItem(name, null, (_, _) => set(value));
            menu.DropDownItems.Add(item);
            menu.DropDownOpening += (_, _) => item.Checked = EqualityComparer<T>.Default.Equals(get(), value);
        }
    }

    /// <param name="music">Müzik bölümleri de seçilebilir.</param>
    private static ToolStripMenuItem SlotMenu(string name, IslandStateMachine state, Func<ClosedLayouts, ClosedLayout> get,
        Func<ClosedLayouts, ClosedLayout, ClosedLayouts> set, bool music)
    {
        ToolStripMenuItem Position(string title, Func<ClosedLayout, ClosedSlot> read, Func<ClosedLayout, ClosedSlot, ClosedLayout> write)
        {
            var menu = new ToolStripMenuItem(title);
            foreach (var slot in Enum.GetValues<ClosedSlot>().Where(s => music || !ClosedSlots.NeedsMusic(s)))
                menu.DropDownItems.Add(new ToolStripMenuItem(ClosedSlots.Name(slot), null,
                    (_, _) => state.SetLayouts(set(state.Layouts, write(get(state.Layouts), slot)))) { Tag = slot });
            menu.DropDownOpening += (_, _) =>
            {
                foreach (ToolStripMenuItem item in menu.DropDownItems)
                    item.Checked = (ClosedSlot)item.Tag! == read(get(state.Layouts));
            };
            return menu;
        }
        var parent = new ToolStripMenuItem(name);
        parent.DropDownItems.AddRange([
            Position("Sol", l => l.Left, (l, s) => l with { Left = s }),
            Position("Orta", l => l.Center, (l, s) => l with { Center = s }),
            Position("Sağ", l => l.Right, (l, s) => l with { Right = s })]);
        return parent;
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
