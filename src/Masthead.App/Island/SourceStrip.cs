using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.App.Island;

/// <summary>
/// Ses kaynaklarının ikonları. Gösterilen halkalıdır, çalanın köşesinde nokta durur. Sığmayanlar
/// "+N" düğmesiyle sırayla gelir.
/// </summary>
public sealed class SourceStrip : Border
{
    private const double Slot = 22, Icon = 14;
    private static readonly Brush Live = CreateLive();

    private readonly ContentView _view;
    private readonly Action<string> _select;
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal };
    private IReadOnlyList<IslandSource> _sources = [];
    private int _group;

    public SourceStrip(ContentView view, Action<string> select)
    {
        _view = view;
        _select = select;
        Child = _row;
        Background = ContentView.Tile;
        CornerRadius = new CornerRadius(13);
        Padding = new Thickness(2);
        VerticalAlignment = VerticalAlignment.Center;
        Visibility = Visibility.Collapsed;
        // Ada yeniden açılınca gezilen grup değil, gösterilen kaynak görünsün.
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
                return;
            _group = GroupOfSelected();
            Build();
        };
    }

    private int GroupOfSelected() => SourceGroups.Of(_sources.ToList().FindIndex(s => s.Selected), _sources.Count);

    public void Set(IReadOnlyList<IslandSource>? sources)
    {
        sources ??= [];
        if (sources.SequenceEqual(_sources))
            return;
        // Kullanıcı "+N" ile gezerken bir kaynağın durması grubu değiştirmesin.
        bool moved = sources.Count != _sources.Count || Selected(sources) != Selected(_sources);
        _sources = sources;
        if (moved)
            _group = GroupOfSelected();
        Build();
    }

    private static string? Selected(IReadOnlyList<IslandSource> sources) => sources.FirstOrDefault(s => s.Selected)?.Id;

    private void Build()
    {
        Visibility = _sources.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _row.Children.Clear();
        var shown = _sources.Take(SourceGroups.Shown(_group, _sources.Count)).ToArray();
        foreach (var source in shown)
        {
            var icon = new IconBox(_view, Icon) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            icon.Set(source.Icon ?? new IslandIcon("\uE8D6"), Brushes.White);
            icon.Opacity = source.Selected ? 1 : 0.6;
            var face = new Grid { Width = Slot, Height = Slot, Children = { icon } };
            if (source.Selected)
                face.Children.Add(new Ellipse { Stroke = _view.Accent, StrokeThickness = 1.5 });
            if (source.Playing)
            {
                face.Children.Add(new Ellipse
                {
                    Width = 6, Height = 6, Fill = Live, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                });
            }
            Add(face, source.Label, () => _select(source.Id));
        }
        if (shown.Length == _sources.Count)
            return;
        var more = _view.Text(10.5, ContentView.Secondary, FontWeights.SemiBold, $"+{_sources.Count - shown.Length}");
        more.HorizontalAlignment = HorizontalAlignment.Center;
        Add(more, Texts.Get("media.sources"), () =>
        {
            _group = (_group + 1) % SourceGroups.Count(_sources.Count);
            Build();
        });
    }

    private void Add(FrameworkElement face, string name, Action click)
    {
        var button = new Button { Style = (Style)Application.Current.FindResource("IslandRoundButton"), Content = face, Width = Slot, Height = Slot };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        _row.Children.Add(button);
    }

    private static SolidColorBrush CreateLive()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0x34, 0xD1, 0x58));
        brush.Freeze();
        return brush;
    }
}
