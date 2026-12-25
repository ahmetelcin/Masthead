using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island.Pages;

/// <summary>
/// Açık panelin sabit boylu bir sayfası. Aynı biçimdeki yeni içerik öğeleri yeniden kurmadan,
/// yalnızca değişen değerleri yazarak gösterilir.
/// </summary>
public abstract class Page
{
    private readonly string _shape;

    protected Page(ContentEntry entry, ContentView view, IslandInput input)
    {
        Key = entry.Key;
        View = view;
        Input = input;
        _shape = ShapeOf(entry.Content);
        Root = ContentView.Root(Body, default);
        Root.Width = view.Theme.PageWidth;
        Root.Height = view.Theme.PageHeight;
    }

    public ContentKey Key { get; }

    public Border Root { get; }

    protected ContentView View { get; }

    protected IslandInput Input { get; }

    protected DockPanel Body { get; } = new() { LastChildFill = true };

    /// <returns>Biçim değiştiyse <c>false</c>: yeni sayfa kurulmalı.</returns>
    public bool TryUpdate(ContentEntry entry)
    {
        if (entry.Key != Key || ShapeOf(entry.Content) != _shape)
            return false;
        Write(entry);
        return true;
    }

    protected abstract void Write(ContentEntry entry);

    /// <summary>İçerikte ne varsa onu gösterebilen düzeni seçer.</summary>
    public static Page Create(ContentEntry entry, ContentView view, IslandInput input)
    {
        var c = entry.Content;
        Page page = c.Layout switch
        {
            IslandLayout.Media => new MediaPage(entry, view, input),
            IslandLayout.Number => new NumberPage(entry, view, input),
            IslandLayout.Choices when c.Actions is not null => new ChoicesPage(entry, view, input),
            _ when c.Sliders is not null => new LevelsPage(entry, view, input),
            _ when c.Rows is not null => new CardsPage(entry, view, input),
            _ => new PlainPage(entry, view, input),
        };
        page.Write(entry);
        return page;
    }

    private static string ShapeOf(IslandContent c) => string.Join('\n',
        [$"{c.Layout} {c.Text is null} {c.Icon is null} {c.Progress is null} {c.Timeline?.Countdown} {c.Timeline?.CanSeek}",
            .. (c.Sliders ?? []).Select(s => $"s{s.Id}\t{s.Action?.Id}"),
            .. (c.Actions ?? []).Select(a => $"a{a.Id}\t{a.Icon is null}"),
            .. (c.Rows ?? []).Select(r => $"r{r.Id}\t{r.Value is null}")]);

    protected void Top(FrameworkElement element, double bottom = 0)
    {
        element.Margin = new Thickness(0, 0, 0, bottom);
        DockPanel.SetDock(element, Dock.Top);
        Body.Children.Add(element);
    }

    /// <summary>Sayfanın adı ve yanında soluk açıklaması.</summary>
    protected sealed class Head : DockPanel
    {
        private readonly TextBlock _title, _text;

        public Head(ContentView view, UIElement? right = null)
        {
            Height = 26;
            if (right is not null)
            {
                SetDock(right, Dock.Right);
                Children.Add(right);
            }
            _title = view.Text(16, Brushes.White, FontWeights.SemiBold);
            _text = view.Text(12.5, ContentView.Secondary, FontWeights.Normal);
            _text.Margin = new Thickness(8, 3, 0, 0);
            Children.Add(_title);
            Children.Add(_text);
        }

        public void Set(IslandContent content)
        {
            ContentView.SetText(_title, content.Title);
            ContentView.SetText(_text, content.Text ?? "");
        }
    }

    /// <summary>Eşit kutulardan oluşan ızgara.</summary>
    protected static System.Windows.Controls.Primitives.UniformGrid Tiles(int count, int columns) => new()
    {
        Columns = columns,
        Rows = (count + columns - 1) / columns,
        Margin = new Thickness(-3),
    };

    protected static Border Tile(UIElement child) => new()
    {
        Background = ContentView.Tile,
        CornerRadius = new CornerRadius(12),
        Margin = new Thickness(3),
        Child = child,
    };
}
