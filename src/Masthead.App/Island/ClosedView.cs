using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Sol, orta ve sağ bölümlü kapalı hap.</summary>
public sealed class ClosedView
{
    private const double Padding = 13, Gap = 12, MaxTitle = 160;

    private readonly ContentView _view;
    private readonly Slot?[] _slots;
    private readonly BadgeStrip _badges;
    private ClosedFace _face;

    public ClosedView(ContentView view, ClosedFace face, BadgeStrip badges)
    {
        _view = view;
        _face = face;
        _badges = badges;
        _slots = [Create(face.Left), Create(face.Center), Create(face.Right)];
        var row = new StackPanel { Orientation = Orientation.Horizontal, Height = view.Theme.ClosedHeight, HorizontalAlignment = HorizontalAlignment.Center };
        var shown = _slots.OfType<Slot>().ToArray();
        for (int i = 0; i < shown.Length; i++)
        {
            // Yuvarlak kapak hapın yuvarlak ucuna tam oturur.
            double round = (view.Theme.ClosedHeight - view.Theme.ClosedCover) / 2;
            shown[i].Element.Margin = new Thickness(
                i > 0 ? Gap / 2 : shown[i].Kind == ClosedSlot.Cover ? round : Padding, 0,
                i < shown.Length - 1 ? Gap / 2 : shown[i].Kind == ClosedSlot.Cover ? round : Padding, 0);
            row.Children.Add(shown[i].Element);
        }
        if (shown.Length == 0)
            row.Width = 84;
        // Orta bölüm gerçekten ortada dursun.
        if (_slots is [{ } left, not null, { } right])
        {
            ((FrameworkElement)left.Element.Child).HorizontalAlignment = HorizontalAlignment.Left;
            ((FrameworkElement)right.Element.Child).HorizontalAlignment = HorizontalAlignment.Right;
        }
        Root = badges.Beside(ContentView.Root(row, default));
        Write(face);
    }

    public FrameworkElement Root { get; }

    public BadgeStrip Badges => _badges;

    /// <param name="resized">Yazılar değişti, hapın boyu da değişebilir.</param>
    /// <returns>Bölümler farklıysa <c>false</c>: yeniden kurulmalı.</returns>
    public bool TryUpdate(ClosedFace face, IReadOnlyList<IslandBadge> badges, out bool resized)
    {
        resized = false;
        if (!_badges.TrySet(badges))
            return false;
        if (face == _face)
            return true;
        if (face.Left?.Slot != _face.Left?.Slot || face.Center?.Slot != _face.Center?.Slot || face.Right?.Slot != _face.Right?.Slot)
            return false;
        _face = face;
        Write(face);
        resized = true;
        return true;
    }

    private void Write(ClosedFace face)
    {
        _slots[0]?.Set(face.Left!);
        _slots[1]?.Set(face.Center!);
        _slots[2]?.Set(face.Right!);
        if (_slots is not [{ } left, not null, { } right])
            return;
        // Kenar boşlukları farklı olabilir (kapak uca daha yakın); eşitlik boşluklarla birlikte kurulur.
        double width = Math.Max(Outer(left), Outer(right));
        left.Element.Width = width - Sides(left);
        right.Element.Width = width - Sides(right);
    }

    private static double Sides(Slot slot) => slot.Element.Margin.Left + slot.Element.Margin.Right;

    private static double Outer(Slot slot)
    {
        slot.Element.Width = double.NaN;
        slot.Element.InvalidateMeasure();
        slot.Element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return slot.Element.DesiredSize.Width;
    }

    private Slot? Create(SlotFace? face) => face is null ? null : new Slot(_view, face.Slot);

    private sealed class Slot
    {
        private readonly ContentView _view;
        private readonly IconBox? _icon;
        private readonly TextBlock? _text;
        private readonly MusicBars? _bars;

        public Slot(ContentView view, ClosedSlot kind)
        {
            _view = view;
            Kind = kind;
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Element = new Border { Child = content };
            switch (kind)
            {
                case ClosedSlot.Bars:
                    content.Children.Add(_bars = new MusicBars());
                    break;
                case ClosedSlot.Cover:
                    content.Children.Add(_icon = new IconBox(view, view.Theme.ClosedCover, view.Theme.ClosedCover / 2, 13));
                    break;
                default:
                    content.Children.Add(_icon = new IconBox(view, 13) { Margin = new Thickness(0, 0, 5, 0) });
                    content.Children.Add(_text = view.Text(12.5, Brushes.White, FontWeights.SemiBold));
                    _text.MaxWidth = MaxTitle;
                    break;
            }
        }

        public ClosedSlot Kind { get; }

        public Border Element { get; }

        public void Set(SlotFace face)
        {
            _icon?.Set(face.Icon, Kind == ClosedSlot.Cover ? Brushes.White : ContentView.Secondary);
            if (_text is not null)
                ContentView.SetText(_text, face.Text ?? "");
            _bars?.Set(face.Playing, _view.Accent);
        }
    }
}
