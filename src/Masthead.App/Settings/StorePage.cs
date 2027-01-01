using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Masthead.App.Logging;
using Masthead.App.Island;
using Masthead.App.Platform;
using Masthead.App.Store;
using Masthead.Core.Display;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using Masthead.Core.Plugins;
using Masthead.Core.State;
using Masthead.Core.Store;
using static Masthead.App.Settings.SettingsParts;

namespace Masthead.App.Settings;

/// <summary>Sayfanın çalışan adayla bağı.</summary>
/// <param name="OverlayKey">Oyun üstü tabloları gizleyip gösteren kısayol.</param>
/// <param name="Restart">Bekleyen güncelleme ve kaldırmalar için adayı yeniden açar.</param>
internal sealed record StoreLinks(PluginStore Store, StoreAccount Account, PluginList Plugins, ModuleSwitches Switches, PluginOptions Options, HotKey OverlayKey, IslandScreens Screens, IslandStateMachine State, Action<Uri> OpenPage, Action Restart)
{
    private const string Site = "https://ahmetelcin.github.io/Masthead/";

    public static Uri Terms => new(Site + Texts.Get("site.terms"));

    public static Uri Privacy => new(Site + Texts.Get("site.privacy"));
}

/// <summary>Yüklü eklentiler veya mağaza; birine girilince ayarları, mağazada puanları ve yorumları da.</summary>
internal sealed class StorePage : StackPanel
{
    private enum Shelf { Masthead, Community, Account }

    private readonly StoreLinks _links;
    /// <summary>Yüklü olanlar; bu görünüm internete bağlanmaz.</summary>
    private readonly bool _installed;
    private readonly PluginStore _store;
    private readonly StoreAccount _account;
    private IReadOnlyDictionary<string, PluginStats> _stats = new Dictionary<string, PluginStats>();
    /// <summary>İçine girilen eklenti.</summary>
    private string? _open;
    /// <summary>Açık ayar bölümü; ilk sayfada <c>null</c>.</summary>
    private string? _group;
    private List<StoreReview>? _reviews;
    private bool _more, _busy, _naming;
    private string _problem = "";
    private string? _asking;
    private Shelf _shelf;
    /// <summary>Yazılmakta olan; sayfa yenilenince kaybolmaz.</summary>
    private int _stars;
    private string? _text;

    public StorePage(StoreLinks links, bool installed)
    {
        (_installed, _links, _store, _account) = (installed, links, links.Store, links.Account);
        Loaded += (_, _) =>
        {
            _store.Changed += Refresh;
            _account.Changed += Refresh;
            _links.Switches.Changed += Refresh;
            _links.Switches.Faulted += Refresh;
            Refresh();
            if (installed)
                return;
            _ = _store.LoadAsync();
            _ = LoadStatsAsync();
            if (_account.Profile is null)
                _ = _account.LoadProfileAsync();
        };
        Unloaded += (_, _) =>
        {
            _store.Changed -= Refresh;
            _account.Changed -= Refresh;
            _links.Switches.Changed -= Refresh;
            _links.Switches.Faulted -= Refresh;
        };
    }

    private void Refresh()
    {
        Children.Clear();
        if (_open is { } id && (Entry(id) is not null || Plugin(id) is not null))
            ShowDetails(id);
        else if (_installed)
            ShowInstalled();
        else
            ShowList();
    }

    private StoreEntry? Entry(string id) => _store.Catalog?.Plugins.FirstOrDefault(p => p.Id == id);

    private PluginInfo? Plugin(string id) => _links.Plugins.Found.FirstOrDefault(p => p.Folder == id);

    // Yüklü olanlar

    private void ShowInstalled()
    {
        var found = _links.Plugins.Found;
        if (_store.Status.Length > 0)
            Children.Add(Note(_store.Status));
        // Mağazadan gelenler ile kullanıcının klasöre kendi ekledikleri.
        foreach (var group in found.OrderBy(p => p.Manifest?.Name ?? p.Folder, StringComparer.CurrentCultureIgnoreCase).GroupBy(p => _store.State.Installed.Contains(p.Folder)).OrderByDescending(g => g.Key))
        {
            Children.Add(Heading(group.Key ? Texts.Get("plugins.fromStore") : Texts.Get("plugins.fromFolder")));
            foreach (var plugin in group)
                Children.Add(Card(plugin.Folder, details: false));
        }
        Children.Add(Note((found.Count == 0 ? Texts.Get("programs.noPlugins") : Texts.Get("programs.newPlugin")) + " " + Texts.Get("programs.pluginNote")));
        Children.Add(TextButton(Texts.Get("programs.openFolder"), OpenFolder));
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(_links.Plugins.Folder);
            Process.Start(new ProcessStartInfo(_links.Plugins.Folder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            FileLog.Write("settings", "Couldn't open the plugin folder", e);
        }
    }

    /// <summary>Eklentinin bildirdiği ayarlar ve sayfalarının hangi menüde görüneceği.</summary>
    private StackPanel Settings(PluginManifest plugin)
    {
        var section = Stack(Heading(Texts.Get("plugins.settings")));
        // İçinde bir şey olmayan bölümün düğmesi de olmaz.
        PluginGroup[] groups = [.. plugin.Groups.Where(g => plugin.Settings.Any(s => s.Group == g.Id) || plugin.Overlays.Any(o => o.Group == g.Id))];
        string? open = Array.Exists(groups, g => g.Id == _group) ? _group : null;
        if (groups.Length > 0)
            section.Children.Add(Segments(Texts.Get("plugins.settings"), [(null, Texts.Get("plugins.general")), .. groups.Select(g => ((string?)g.Id, g.Name))], open, group =>
            {
                _group = group;
                Refresh();
            }));
        var options = _links.Options;
        foreach (var setting in plugin.Settings.Where(s => s.Group == open))
        {
            if (setting.Options is null)
            {
                section.Children.Add(Tiles(1, [new SettingsTile(setting.Name, null, options.IsOn(plugin.Id, setting.Id), on => options.Set(plugin.Id, setting.Id, on)) { Note = setting.Note }]));
                continue;
            }
            section.Children.Add(Label(setting.Name));
            section.Children.Add(Chips(setting.Name, setting.Options.Select(o => (o.Id, o.Name)), options.Choice(plugin.Id, setting.Id)!, option => options.Choose(plugin.Id, setting.Id, option)));
            if (setting.Note is not null)
                section.Children.Add(Note(setting.Note));
        }
        foreach (var overlay in plugin.Overlays.Where(o => o.Group == open))
            section.Children.Add(Place(plugin.Id, overlay));
        if (open is not null)
            return section;
        var state = _links.State;
        foreach (var page in plugin.Pages)
        {
            section.Children.Add(Note(Texts.Format("plugins.page", ("name", page.Name))));
            section.Children.Add(Tiles(2, new[] { (Menu: PageMenu.Small, Name: Texts.Get("menus.small")), (Menu: PageMenu.Big, Name: Texts.Get("menu.big")) }
                .Select(m => new SettingsTile(m.Name, page.Glyph, state.Choices.Shows(m.Menu, page.Key), on => state.SetChoices(state.Choices.Set(m.Menu, page.Key, on))))));
        }
        return section;
    }

    private static TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 12, 4, 7) };

    /// <summary>Katmanın ekranı ve ekrandaki yeri.</summary>
    private StackPanel Place(string plugin, PluginOverlay overlay)
    {
        var options = _links.Options;
        var screens = _links.Screens.Available;
        var place = options.Place(plugin, overlay.Id);
        List<(OverlayPlace Value, string Name)> where = [.. new[] { OverlayScreen.Game, OverlayScreen.Other }.Select(s => (new OverlayPlace(s), Texts.Get($"overlay.{s}")))];
        // Tek ekranda seçecek bir ekran yoktur; çıkarılmış ekranın seçimi yine de görünür.
        if (screens.Count > 1)
            where.AddRange(screens.Select(s => (new OverlayPlace(OverlayScreen.Chosen, Id: s.Id),
                Texts.Format("screen.one", ("number", s.Number), ("width", s.Bounds.Width), ("height", s.Bounds.Height)))));
        var chosen = place with { Position = default };
        void Move(Func<OverlayPlace, OverlayPlace> change) => options.Move(plugin, overlay.Id, change(options.Place(plugin, overlay.Id)));
        return Stack(Label(Texts.Format("overlay.where", ("name", overlay.Name))),
            Chips(overlay.Name, where, chosen, to => Move(p => to with { Position = p.Position })),
            Label(Texts.Get("overlay.position")),
            Chips(overlay.Name, Enum.GetValues<OverlayPosition>().Select(p => (p, Texts.Get($"overlay.{p}"))), place.Position, to => Move(p => p with { Position = to })),
            Note(Texts.Get("overlay.note")),
            Label(Texts.Get("overlay.shortcut")),
            new ShortcutField(_links.OverlayKey, Texts.Get("overlay.shortcut"), Texts.Get("overlay.shortcutNote")));
    }

    // Mağaza

    private void ShowList()
    {
        Children.Add(Segments(Texts.Get("store.title"), [(Shelf.Masthead, Texts.Get("store.own")), (Shelf.Community, Texts.Get("store.community")), (Shelf.Account, Texts.Get("store.account"))], _shelf, shelf =>
        {
            (_shelf, _asking, _problem) = (shelf, null, "");
            Refresh();
        }));
        if (_shelf == Shelf.Account)
        {
            Children.Add(Account(_links));
            if (_account.SignedIn)
                Children.Add(OwnAccount());
            return;
        }
        if (_shelf == Shelf.Community)
        {
            Children.Add(Heading(Texts.Get("store.soonTitle")));
            Children.Add(Note(Texts.Get("store.soon")));
            return;
        }
        Children.Add(Note(Texts.Get("store.about")));
        if (_store.Status.Length > 0)
            Children.Add(Note(_store.Status));
        if (_store.Loading)
            Children.Add(Note(Texts.Get("store.loading")));
        // Yüklü olanlar "Yüklü"de de var; burada önce yenileri gelsin.
        foreach (var entry in (_store.Catalog?.Plugins ?? []).OrderBy(e => Plugin(e.Id) is not null))
            Children.Add(Card(entry.Id, details: false));
        if (_store.Catalog is null && !_store.Loading)
            Children.Add(TextButton(Texts.Get("store.retry"), () => _ = _store.LoadAsync(force: true)));
    }

    private Border Card(string id, bool details)
    {
        var (entry, plugin) = (Entry(id), Plugin(id));
        var manifest = plugin?.Manifest;
        var facts = new List<string?> { VersionText(entry, manifest), entry?.Author ?? manifest?.Author };
        if (!_installed && _stats.GetValueOrDefault(id) is { } stats)
        {
            if (stats.Rating is { } rating)
                facts.Add(Texts.Format("store.rating", ("rating", rating.ToString("0.0", Core.Languages.Language.Culture)), ("count", stats.Ratings)));
            if (stats.Downloads > 0)
                facts.Add(Texts.Count("store.downloads", stats.Downloads));
            if (stats.Reports > 0)
                facts.Add(Texts.Count("store.reports", stats.Reports));
        }
        var buttons = Buttons(id, entry);
        void Open() => _ = OpenAsync(id);
        // Bozuk eklentinin içinde gösterilecek bir şey yoktur.
        bool opens = !details && (manifest is not null || entry is not null);
        if (opens)
            buttons.Children.Add(TextButton(_installed ? Texts.Get("plugins.settings") : Texts.Get("store.details"), Open));
        return Frame(entry?.Glyph ?? manifest?.Pages.FirstOrDefault()?.Glyph, entry?.Name ?? manifest?.Name ?? id, string.Join(" · ", facts.Where(f => !string.IsNullOrEmpty(f))),
            plugin?.Error ?? entry?.Description ?? manifest?.Description ?? "", buttons, opens ? Open : null);
    }

    /// <summary>Yüklüyse yüklü olanın, değilse mağazadakinin sürümü.</summary>
    private static string? VersionText(StoreEntry? entry, PluginManifest? manifest) =>
        (manifest?.Version ?? (entry is null ? null : Short(entry.Version))) is { } version ? Texts.Format("programs.version", ("version", version)) : null;

    private static string Short(Version version) => version.Build > 0 ? version.ToString(3) : version.ToString(2);

    private static Border Frame(string? glyph, string name, string facts, string text, WrapPanel buttons, Action? open)
    {
        var icon = new TextBlock { Text = glyph ?? "\uE71D", FontSize = 20, Width = 38, Margin = new Thickness(2, 3, 0, 0) };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
        var body = Stack(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold }, Small(facts));
        if (text.Length > 0)
            body.Children.Add(new TextBlock { Text = text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        body.Children.Add(buttons);
        var box = Box(new DockPanel { Children = { icon, body } });
        if (open is null)
            return box;
        box.Cursor = Cursors.Hand;
        // Pencere basılınca taşınmaya başlar; kutuda başlamasın ki bırakınca açılabilsin.
        box.MouseLeftButtonDown += (_, e) => e.Handled = true;
        box.MouseLeftButtonUp += (_, _) => open();
        return box;
    }

    private static TextBlock Small(string text) => new() { Text = text, FontSize = 11.5, Opacity = 0.65, TextWrapping = TextWrapping.Wrap };

    private WrapPanel Buttons(string id, StoreEntry? entry)
    {
        var row = new WrapPanel { Margin = new Thickness(-4, 2, 0, 0) };
        var installed = _links.Plugins.Usable.FirstOrDefault(p => p.Id == id);
        bool exists = installed is not null || _links.Plugins.Found.Any(p => p.Folder == id);
        if (_store.Installing == id)
        {
            row.Children.Add(Note(Texts.Get("store.installing")));
            return row;
        }
        if (_store.IsQueued(id))
        {
            row.Children.Add(Note(Texts.Get("store.queued")));
            return row;
        }
        if (_store.IsWaiting(id))
        {
            row.Children.Add(Note(exists ? Texts.Get("store.waitUpdate") : Texts.Get("store.waitRemove")));
            row.Children.Add(TextButton(Texts.Get("store.restart"), _links.Restart));
            return row;
        }
        if (entry is not null && !_store.Fits(entry))
            row.Children.Add(Note(Texts.Format("store.needsApp", ("version", Short(entry.MinApp)))));
        else if (entry is not null && !exists)
            row.Children.Add(Primary(TextButton(Texts.Get("store.install"), () => _ = _store.InstallAsync(entry))));
        else if (entry is not null && (installed is null || StoreCatalog.ReadVersion(installed.Version) is not { } own || own < entry.Version))
            row.Children.Add(Primary(TextButton(Texts.Format("store.update", ("version", Short(entry.Version))), () => _ = _store.InstallAsync(entry))));
        if (installed is not null)
        {
            bool on = _links.Switches.IsOn(id);
            var turn = TextButton(on ? Texts.Get("store.turnOff") : Texts.Get("store.turnOn"), () => _links.Switches.Set(id, !on));
            row.Children.Add(on ? turn : Primary(turn));
        }
        if (exists)
            row.Children.Add(Ask("remove:" + id, Texts.Get("store.remove"), Texts.Get("store.removeSure"), () => _store.Remove(id)));
        if (_links.Switches.FaultOf(id) is { } fault)
            row.Children.Add(Note(fault));
        return row;
    }

    private static Button Primary(Button button)
    {
        button.SetResourceReference(StyleProperty, "MainButton");
        return button;
    }

    /// <summary>Geri alınamayan işler ikinci basışta yapılır.</summary>
    private Button Ask(string what, string text, string sure, Action act) => TextButton(_asking == what ? sure : text, () =>
    {
        if (_asking == what)
        {
            _asking = null;
            act();
        }
        else
        {
            _asking = what;
            Refresh();
        }
    });

    // Hesap

    /// <summary>Misafir seçeneği ve giriş düğmeleri; ilk kurulumda da kullanılır.</summary>
    public static StackPanel Account(StoreLinks links)
    {
        var account = links.Account;
        var section = new StackPanel();
        if (account.Status.Length > 0)
            section.Children.Add(Note(account.Status));
        if (account.SignedIn)
        {
            section.Children.Add(Note(account.Profile is { } me && (me.Name ?? me.Suggested) is { } name ? Texts.Format("store.signedInAs", ("name", name)) : Texts.Get("store.signedIn")));
            section.Children.Add(TextButton(Texts.Get("store.signOut"), () => _ = account.SignOutAsync()));
            section.Children.Add(Note(Texts.Get("store.otherAccount")));
            return section;
        }
        if (account.SigningIn)
        {
            section.Children.Add(TextButton(Texts.Get("general.googleCancel"), account.CancelSignIn));
            return section;
        }
        section.Children.Add(Note(Texts.Get("store.guest")));
        section.Children.Add(new WrapPanel
        {
            Children =
            {
                TextButton(Texts.Get("store.discord"), () => _ = account.SignInAsync("discord")),
                TextButton(Texts.Get("store.github"), () => _ = account.SignInAsync("github")),
                TextButton(Texts.Get("store.terms"), () => links.OpenPage(StoreLinks.Terms)),
                TextButton(Texts.Get("store.privacy"), () => links.OpenPage(StoreLinks.Privacy)),
            },
        });
        section.Children.Add(Note(Texts.Get("store.signInNote")));
        return section;
    }

    private StackPanel OwnAccount()
    {
        var section = new StackPanel();
        if (_problem.Length > 0 && _open is null)
            section.Children.Add(Note(_problem));
        if (_account.Profile?.Name is not null && !_naming)
        {
            section.Children.Add(TextButton(Texts.Get("store.changeName"), () =>
            {
                _naming = true;
                Refresh();
            }));
        }
        else if (_naming)
            section.Children.Add(NameField());
        section.Children.Add(Ask("account", Texts.Get("store.deleteAccount"), Texts.Get("store.deleteSure"), () => Run(async () =>
        {
            await _account.DeleteAsync();
            (_stars, _text) = (0, null);
            await LoadStatsAsync();
        })));
        section.Children.Add(Note(Texts.Get("store.deleteNote")));
        return section;
    }

    private StackPanel NameField() => Stack(Note(Texts.Get("store.nameNote")), Field(Texts.Get("store.name"), Texts.Get("store.saveName"), text =>
    {
        if (StoreReviews.Clean(text, 100) is not { Length: >= StoreReviews.MinName and <= StoreReviews.MaxName } name)
            return Texts.Get("store.errorName");
        Run(async () =>
        {
            await _account.SetNameAsync(name);
            _naming = false;
        });
        return null;
    }, _account.Profile?.Name ?? _account.Profile?.Suggested ?? ""));

    // Yorumlar

    private async Task OpenAsync(string id)
    {
        (_open, _reviews, _problem, _asking, _stars, _text) = (id, null, "", null, 0, null);
        Refresh();
        if (!_installed && Entry(id) is not null)
            await LoadReviewsAsync();
    }

    private void ShowDetails(string id)
    {
        Children.Add(TextButton(Texts.Get("setup.back"), () =>
        {
            (_open, _group, _problem, _asking) = (null, null, "", null);
            Refresh();
        }));
        Children.Add(Card(id, details: true));
        if (_links.Plugins.Usable.FirstOrDefault(p => p.Id == id) is { } plugin)
            Children.Add(Settings(plugin));
        if (_installed || Entry(id) is not { } entry)
            return;
        if (_problem.Length > 0)
            Children.Add(Note(_problem));
        if (_reviews is null)
        {
            if (_busy)
                Children.Add(Note(Texts.Get("store.loading")));
            return;
        }
        Children.Add(Heading(Texts.Get("store.yourReview")));
        Children.Add(Form(entry));
        Children.Add(Heading(Texts.Get("store.reviews")));
        if (_reviews.Count == 0)
            Children.Add(Note(Texts.Get("store.noReviews")));
        foreach (var review in _reviews)
            Children.Add(Row(review));
        if (_more)
            Children.Add(TextButton(Texts.Get("store.more"), () => _ = LoadReviewsAsync(more: true)));
    }

    private StackPanel Form(StoreEntry entry)
    {
        if (!_account.SignedIn)
            return Account(_links);
        if (_links.Plugins.Usable.All(p => p.Id != entry.Id))
            return Stack(Note(Texts.Get("store.installFirst")));
        if (_account.Profile is null)
            return Stack(Note(_account.Status.Length > 0 ? _account.Status : Texts.Get("store.loading")));
        if (_account.Profile.Name is null)
            return NameField();
        var mine = _reviews!.FirstOrDefault(r => r.Mine);
        if (_stars == 0)
            _stars = mine?.Stars ?? 0;
        _text ??= mine?.Text ?? "";
        var box = new TextBox
        {
            Text = _text,
            MaxLength = StoreReviews.MaxText,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 54,
            MaxHeight = 130,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            Background = Brushes.Transparent,
            BorderThickness = default,
        };
        AutomationProperties.SetName(box, Texts.Get("store.comment"));
        box.TextChanged += (_, _) => _text = box.Text;
        var form = Stack(
            Chips(Texts.Get("store.stars"), Enumerable.Range(1, 5).Select(n => (n, $"{n} \u2605")), _stars, n => _stars = n),
            Note(Texts.Get("store.comment")), Box(box),
            TextButton(mine is null ? Texts.Get("store.send") : Texts.Get("store.sendAgain"), () =>
            {
                if (_stars == 0)
                {
                    _problem = Texts.Get("store.starsFirst");
                    Refresh();
                    return;
                }
                Run(async () =>
                {
                    await _account.CallAsync("store_save_review", new { plugin_id = entry.Id, new_stars = _stars, new_body = StoreReviews.Clean(_text!, StoreReviews.MaxText) });
                    await ReloadAsync();
                });
            }),
            Note(Texts.Get("store.rules")));
        return form;
    }

    private Border Row(StoreReview review)
    {
        string name = review.Owner ? Texts.Format("store.developer", ("name", review.Name)) : review.Name;
        var body = Stack(
            new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
            Small($"{new string('\u2605', review.Stars)}{new string('\u2606', 5 - review.Stars)}  ·  {review.At.LocalDateTime.ToString("d", Core.Languages.Language.Culture)}"));
        if (review.Text.Length > 0)
            body.Children.Add(new TextBlock { Text = review.Text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 2) });
        if (!_account.SignedIn)
            return Box(body);
        var row = new WrapPanel { Margin = new Thickness(-4, 0, 0, 0) };
        bool owner = _account.Profile?.Owner == true;
        if (review.Mine || owner)
            row.Children.Add(Ask("review:" + review.Id, Texts.Get("store.delete"), Texts.Get("store.deleteReviewSure"), () => Run(async () =>
            {
                await _account.CallAsync("store_delete_review", new { review_id = review.Id });
                if (review.Mine)
                    (_stars, _text) = (0, null);
                await ReloadAsync();
            })));
        if (review.Reports > 0)
            row.Children.Add(TextButton(Texts.Count("store.clearReports", review.Reports), () => Run(async () =>
            {
                await _account.CallAsync("store_clear_reports", new { review_id = review.Id });
                await ReloadAsync();
            })));
        else if (!review.Mine && !owner)
            row.Children.Add(Ask("report:" + review.Id, Texts.Get("store.report"), Texts.Get("store.reportSure"), () => Run(async () =>
            {
                await _account.CallAsync("store_report_review", new { review_id = review.Id });
                _problem = Texts.Get("store.reported");
            })));
        body.Children.Add(row);
        return Box(body);
    }

    private async Task ReloadAsync()
    {
        await LoadReviewsAsync();
        await LoadStatsAsync();
    }

    private async Task LoadReviewsAsync(bool more = false)
    {
        string? id = _open;
        _busy = true;
        Refresh();
        try
        {
            int skip = more ? _reviews?.Count ?? 0 : 0;
            var rows = StoreReviews.ReadReviews(await _account.CallAsync("store_reviews", new { plugin_id = id, skip }));
            if (id != _open)
                return;
            _more = rows.Count > StoreReviews.PageSize;
            var page = rows.Take(StoreReviews.PageSize);
            _reviews = skip == 0 ? [.. page] : [.. _reviews!.Concat(page).DistinctBy(r => r.Id)];
            _problem = "";
        }
        catch (Exception e) when (e is StoreException or JsonException)
        {
            if (id == _open)
                _problem = e is StoreException ? e.Message : Texts.Get("store.serverDown");
        }
        finally
        {
            _busy = false;
        }
        Refresh();
    }

    /// <summary>Puanlar gelmese de mağaza çalışır.</summary>
    private async Task LoadStatsAsync()
    {
        try
        {
            _stats = StoreReviews.ReadStats(await _account.CallAsync("store_plugins", new { }));
            Refresh();
        }
        catch (Exception e) when (e is StoreException or JsonException)
        {
        }
    }

    private async void Run(Func<Task> work)
    {
        if (_busy)
            return;
        (_busy, _problem) = (true, "");
        try
        {
            await work();
        }
        catch (StoreException e)
        {
            _problem = e.Message;
        }
        finally
        {
            _busy = false;
        }
        Refresh();
    }
}
