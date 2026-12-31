using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Masthead.App.Island;
using Masthead.App.Modules;
using Masthead.App.Platform;
using Masthead.Core.Clipboard;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Setup;
using Masthead.Core.State;
using static Masthead.App.Settings.SettingsParts;

namespace Masthead.App.Settings;

/// <summary>İlk açılış ekranı. Ayarların kendi parçalarından kurulur; aynı pencerede, sekmeler yerine sırayla gezilir.</summary>
internal sealed partial class SettingsWindow
{
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly ContentControl _setupBar = new() { Focusable = false };

    private SetupIntro? _intro;

    /// <summary>Selam yalnızca kurulum açılırken bir kez görünür; dil değişip ada yeniden başlayınca değil.</summary>
    private void StartSetup()
    {
        ShowSetup();
        if (_setup.Greeted || Motion.Reduced)
            return;
        _setup.Greeted = true;
        _body.Opacity = 0;
        _intro = new SetupIntro(EndIntro);
        ((Grid)_body.Parent).Children.Add(_intro);
        PreviewKeyDown += SkipIntro;
        ContentRendered += (_, _) => _intro?.Play((FrameworkElement)((Panel)_page.Content).Children[0]);
    }

    private void SkipIntro(object sender, KeyEventArgs e)
    {
        // Pencere açılırken başka yere yazılıyor olabilir; her tuş geçmez.
        if (e.Key is not (Key.Enter or Key.Space or Key.Escape))
            return;
        e.Handled = true;
        _intro?.Finish();
    }

    private void EndIntro()
    {
        PreviewKeyDown -= SkipIntro;
        ((Grid)_body.Parent).Children.Remove(_intro);
        _intro = null;
        _body.Opacity = 1;
        SetupIntro.Reveal((UIElement)_page.Content, skip: 1); // Logo zaten yerinde.
        SetupIntro.Animate(_setupBar, OpacityProperty, 0, 1, 500);
        SetupIntro.Animate(_dots, OpacityProperty, 0, 1, 500);
    }

    /// <summary>Pencere yukarıya, adanın olduğu yere doğru kaybolur.</summary>
    private async void CloseSetup()
    {
        if (!Motion.Reduced)
        {
            var move = new TranslateTransform();
            var frame = (UIElement)Content;
            frame.IsHitTestVisible = false;
            frame.RenderTransform = move;
            SetupIntro.Animate(frame, OpacityProperty, 1, 0, 240);
            SetupIntro.Animate(move, TranslateTransform.YProperty, 0, -40, 240);
            await Task.Delay(250);
        }
        Close();
    }

    private void ShowSetup()
    {
        _intro?.Finish();
        var page = _setup.Page;
        _section = new Section("", "", ("", SetupBuild(page)));
        _dots.Children.Clear();
        foreach (var each in SetupFlow.Pages)
        {
            var dot = new Border { Width = each == page ? 20 : 7, Height = 7, CornerRadius = new CornerRadius(3.5), Margin = new Thickness(3, 0, 3, 0), Opacity = each == page ? 1 : 0.3 };
            dot.SetResourceReference(Border.BackgroundProperty, "Accent");
            _dots.Children.Add(dot);
            if (each == page && !Motion.Reduced)
                SetupIntro.Animate(dot, WidthProperty, 7, 20, 260);
        }
        void Go(Action move)
        {
            move();
            ShowSetup();
            SetupIntro.Reveal((UIElement)_page.Content);
        }
        var left = _setup.IsFirst ? TextButton(Texts.Get("setup.defaults"), CloseSetup) : TextButton(Texts.Get("setup.back"), () => Go(_setup.Back));
        var next = TextButton(_setup.IsLast ? Texts.Get("setup.start") : Texts.Get("setup.next"), _setup.IsLast ? CloseSetup : () => Go(_setup.Next));
        next.SetResourceReference(StyleProperty, "MainButton");
        next.Margin = new Thickness(6, 6, 4, 4);
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        if (!_setup.IsLast && !_setup.IsFirst)
            right.Children.Add(TextButton(Texts.Get("setup.skip"), () => Go(_setup.SkipToEnd)));
        right.Children.Add(next);
        DockPanel.SetDock(left, Dock.Left);
        DockPanel.SetDock(right, Dock.Right);
        _setupBar.Content = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 8, 0, 0), Children = { left, right } };
        Rebuild();
        _page.ScrollToTop();
        next.Focus();
    }

    private Func<UIElement> SetupBuild(SetupPage page) => page switch
    {
        SetupPage.Welcome => SetupWelcome,
        SetupPage.Look => SetupLook,
        SetupPage.Programs => SetupPrograms,
        SetupPage.Menus => SetupMenus,
        SetupPage.Alerts => SetupAlerts,
        SetupPage.Links => SetupLinks,
        SetupPage.Account => SetupAccount,
        SetupPage.Privacy => SetupPrivacy,
        _ => SetupDone,
    };

    private static StackPanel Header(string title, string text) => Stack(
        new TextBlock { Text = title, FontSize = 21, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 0, 4, 0) }, Note(text));

    /// <summary>Simge, kısa başlık ve açıklaması.</summary>
    private static DockPanel Fact(string glyph, string title, string text)
    {
        var icon = new TextBlock { Text = glyph, FontSize = 17, Width = 34, Margin = new Thickness(6, 3, 0, 0) };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
        var note = Note(text);
        note.Margin = new Thickness(0, 2, 4, 0);
        return new DockPanel { Margin = new Thickness(0, 9, 0, 0), Children = { icon, Stack(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold }, note) } };
    }

    private StackPanel SetupWelcome()
    {
        var logo = SetupIntro.Logo();
        logo.Margin = new Thickness(0, 26, 0, 20);
        return Stack(
            logo,
            new TextBlock { Text = Texts.Get("setup.welcome"), FontSize = 25, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center },
            new TextBlock { Text = Texts.Get("setup.welcomeText"), Opacity = 0.7, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 430, Margin = new Thickness(0, 8, 0, 8) },
            Heading(Texts.Get("general.language")),
            Chips(Texts.Get("general.language"), [("", Texts.Get("general.languageWindows")), .. LanguageOption.All], _language.Selected ?? "", code =>
            {
                _language.Set(code is "" ? null : code);
                // Metinler açılışta okunur; kurulum yeni dilde baştan açılır.
                if (_language.NeedsRestart)
                    _language.Restart();
            }),
            Fact("\uE7C9", Texts.Get("setup.tipOpen"), Texts.Get("setup.tipOpenText")),
            Fact("\uEC8F", Texts.Get("setup.tipScroll"), Texts.Get("setup.tipScrollText")),
            Passing.Key == PassKey.Off ? new StackPanel() : Fact("\uE8B0", Texts.Format("setup.tipKey", ("key", Passing.Key)), Texts.Get("setup.tipKeyText")));
    }

    private StackPanel SetupLook()
    {
        var page = Stack(Header(Texts.Get("setup.look"), Texts.Get("setup.lookText")), new ClosedPage(_state, _view, _tint.Brush), MotionSection());
        // Tek ekranda seçecek bir şey yok.
        if (_screens.Available.Count > 1)
        {
            page.Children.Add(Heading(Texts.Get("general.screen")));
            page.Children.Add(ScreenSection());
        }
        return page;
    }

    private StackPanel SetupPrograms()
    {
        var page = Stack(Header(Texts.Get("setup.programs"), Texts.Get("setup.programsText")),
            Tiles(3, _switches.Choices.Where(c => !c.IsPlugin && c.Id != NotificationModule.ModuleId).Select(ProgramTile)));
        if (!_switches.IsOn(ClipContent.ModuleId))
            return page;
        page.Children.Add(Heading(Texts.Get("page.clipboard")));
        page.Children.Add(ClipRules());
        return page;
    }

    private StackPanel SetupMenus() => Stack(Header(Texts.Get("setup.menus"), Texts.Get("setup.menusText")), new MenusPage(_state, _switches, _view, _tint.Brush));

    private StackPanel SetupAccount() => Stack(Header(Texts.Get("setup.account"), Texts.Get("setup.accountText")), StorePage.Account(_store));

    private StackPanel SetupAlerts()
    {
        bool on = _switches.IsOn(NotificationModule.ModuleId);
        var page = Stack(Header(Texts.Get("setup.alerts"), Texts.Get("setup.alertsText")),
            Tiles(1, [new SettingsTile(Texts.Get("setup.notices"), "\uEA8F", on, value =>
            {
                _switches.Set(NotificationModule.ModuleId, value);
                Rebuild();
            }) { Note = Texts.Get("setup.noticesNote") }]));
        if (on)
        {
            page.Children.Add(Notices());
            page.Children.Add(Tones());
        }
        if (_switches.IsOn(MediaModule.ModuleId))
        {
            page.Children.Add(Lyrics());
            page.Children.Add(Note(Texts.Get("setup.lyricsNote")));
        }
        return page;
    }

    private StackPanel SetupLinks() => Stack(Header(Texts.Get("setup.links"), Texts.Get("setup.linksText")), Links());

    private StackPanel SetupPrivacy() => Stack(
        Header(Texts.Get("setup.privacy"), Texts.Get("setup.privacyText")),
        Fact("\uE72E", Texts.Get("setup.noData"), Texts.Get("setup.noDataText")),
        Fact("\uE774", Texts.Get("setup.sent"), Texts.Get("setup.sentText")),
        Fact("\uE9D9", Texts.Get("setup.crash"), Texts.Get("setup.crashText")),
        Fact("\uEA86", Texts.Get("setup.plugins"), Texts.Get("setup.pluginsText")),
        Heading(Texts.Get("general.updates")),
        UpdateChips(),
        Note(Texts.Get("update.note")),
        TextButton(Texts.Get("setup.policy"), () => _openPage(StoreLinks.Privacy)));

    private StackPanel SetupDone()
    {
        string[] programs = [.. _switches.Choices.Where(c => !c.IsPlugin && _switches.IsOn(c.Id)).Select(c => c.Name)];
        return Stack(
            Header(Texts.Get("setup.done"), Texts.Get("setup.doneText")),
            Fact("\uE71D", Texts.Get("setup.running"), programs.Length == 0 ? Texts.Get("clip.noPrograms") : string.Join(", ", programs)),
            Tiles(1, [new SettingsTile(Texts.Get("general.autostart"), "\uE7E8", AutoStart.IsEnabled, SetAutoStart) { Note = Texts.Get("setup.autostartNote") }]),
            Heading(Texts.Get("general.shortcut")),
            new ShortcutField(_hotKey, Texts.Get("general.shortcut"), Texts.Get("shortcut.note")));
    }
}
