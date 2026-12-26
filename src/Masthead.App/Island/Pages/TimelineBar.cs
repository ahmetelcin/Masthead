using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.App.Island.Pages;

/// <summary>Geçen süre, çubuk ve toplam süre. Kendi kendine ilerler.</summary>
public sealed class TimelineBar : DockPanel
{
    private const double FontSize = 11;

    private readonly ContentView _view;
    private readonly TextBlock _label;
    private readonly TextBlock? _total;
    private readonly DragBar _bar;
    private readonly LiveTimeline _live;
    private IslandTimeline _current;
    private TimeSpan? _measured;

    public TimelineBar(ContentView view, IslandInput input, ContentEntry entry)
    {
        _view = view;
        _current = entry.Content.Timeline!;
        _bar = new DragBar(Texts.Get("name.time"), _current.CanSeek ? input : null, new ControlRef(entry.Key)) { Ink = view.Accent, Thickness = 4, Margin = new Thickness(8, 0, 8, 0) };
        _label = view.Text(FontSize, ContentView.Secondary, FontWeights.Normal);
        Children.Add(_label);
        if (!_current.Countdown)
        {
            _total = view.Text(FontSize, ContentView.Secondary, FontWeights.Normal);
            SetDock(_total, Dock.Right);
            Children.Add(_total);
        }
        Children.Add(_bar);
        _live = new LiveTimeline(this, _current, entry.ReceivedAt, Show);
        _bar.Dragged += value => ContentView.SetText(_label, _current.Label(_current.Duration * value));
    }

    public void Set(ContentEntry entry) => _live.Set(entry.Content.Timeline!, entry.ReceivedAt);

    private void Show(IslandTimeline next, TimeSpan position)
    {
        _current = next;
        if (_measured != next.Duration)
        {
            // En uzun yazıya göre yer ayrılır; rakam sayısı değişince çubuk kaymaz.
            _measured = next.Duration;
            string longest = IslandTimeline.Format(next.Duration);
            _label.MinWidth = Math.Ceiling(_view.Measure(longest, FontSize));
            if (_total is not null)
                ContentView.SetText(_total, longest);
        }
        if (_bar.IsDragging)
            return;
        _bar.Value = next.FractionAt(position);
        ContentView.SetText(_label, next.Label(position));
    }
}
