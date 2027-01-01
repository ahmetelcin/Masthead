using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.App.Island;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.App.Settings;

/// <summary>Adanın küçültülmüş hâli. Adanın kendi görünümlerini kullanır, o yüzden hep ona benzer; tıklanmaz.</summary>
internal sealed class IslandPreview : Border
{
    private readonly IslandAnimator _animator;
    private readonly PanelView _small;
    private readonly BigMenu _big;
    private readonly TextBlock _empty = new() { Foreground = Brushes.White, Opacity = 0.7, Margin = new Thickness(40, 24, 40, 24) };

    public IslandPreview(ContentView view, Brush background)
    {
        _animator = new IslandAnimator(() => _small!.ApplyFrame(), () => { });
        _small = new PanelView(view, IslandInput.None, _animator);
        _big = new BigMenu(view, IslandInput.None);
        Background = background;
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(Looks.Current.Radius);
        IsHitTestVisible = false;
        Unloaded += (_, _) =>
        {
            _big.Stop();
            _animator.Stop();
        };
        AutomationProperties.SetName(this, Texts.Get("name.preview"));
    }

    /// <param name="page">Küçük adada görünecek sayfa; yoksa çalan şarkı veya ilk sayfa.</param>
    /// <param name="pointed">Üstünde durulan sayfa; bu menüde gizli olsa da görünür.</param>
    /// <param name="empty">Üstünde durulanın sayfası yoksa yazılacak olan.</param>
    public void Update(IslandStateMachine state, PageMenu menu, ContentKey? page, ContentKey? pointed, string empty)
    {
        var shown = pointed is { } key ? IslandMenu.Find(state.Available, key) : null;
        if (pointed is not null && shown is null)
        {
            _big.Stop();
            _empty.Text = empty;
            Child = _empty;
            Opacity = 1;
            return;
        }
        // Küçük menüde gizli sayfa soluk durur; büyükte zaten okun arkasındaki satırda görünür.
        Opacity = menu == PageMenu.Small && shown is not null && !state.Choices.Shows(menu, pointed!.Value) ? 0.5 : 1;
        var now = state.Current with { Mode = IslandMode.Expanded, Notification = null, ShowsNotificationPage = false, Drag = null };
        if (menu == PageMenu.Big)
        {
            Child = _big.Root;
            _big.Update(now with { Menu = IslandMenu.Create(state.Available, state.Choices, shown?.Key, state.Homes) with { Extra = shown?.Content is { Lyrics: not null, Timeline: not null } ? shown : null } });
            return;
        }
        _big.Stop();
        if (shown is not null)
        {
            page = shown.Key;
            if (!now.Contents.Contains(shown))
                now = now with { Contents = [.. state.Available.Where(e => e == shown || now.Contents.Contains(e))] };
        }
        if (now.Contents.Count == 0)
            return;
        Child = _small.Root;
        ContentKey[] keys = [.. now.Contents.Select(e => e.Key)];
        int index = page is { } wanted ? Array.IndexOf(keys, wanted) : -1;
        if (index < 0 && now.Song is { } song)
            index = Array.IndexOf(keys, song.Key);
        _small.Update(now with { ContentPage = Math.Max(0, index) });
        _animator.Start();
    }

    /// <summary>Gerçek adada hapın şekli kırpar: kısa sayfaya geçerken sönen uzun sayfa dışarı taşmasın.</summary>
    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        Clip = new RectangleGeometry(new Rect(RenderSize), CornerRadius.TopLeft, CornerRadius.TopLeft);
    }

    /// <summary>İçindeki düğmeler çalışmaz; ekran okuyucu onları okumasın.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(IslandPreview owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override List<AutomationPeer> GetChildrenCore() => [];
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
    }
}
