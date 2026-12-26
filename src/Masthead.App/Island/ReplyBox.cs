using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.App.Island;

/// <summary>
/// Tek satırlık yazı kutusu. Ada klavyeyi hiç almadığı için kutuya tıklanınca pencereden istenir;
/// Enter gönderir, Esc vazgeçer.
/// </summary>
public sealed class ReplyBox : Border
{
    private const int MaxLength = 1000;

    private readonly TextBox _text;
    private readonly TextBlock _hint;
    private readonly ActionButton _send;
    private readonly IslandInput _input;
    private readonly ContentKey _key;
    private readonly string _id;

    /// <param name="showSend">Gönderme düğmesi kutunun dışındaysa <c>false</c>.</param>
    public ReplyBox(ContentView view, IslandInput input, ContentKey key, IslandReply reply, bool showSend = true)
    {
        (_input, _key, _id) = (input, key, reply.Id);
        Height = 28;
        CornerRadius = new CornerRadius(9);
        Background = ContentView.Tile;
        BorderThickness = new Thickness(1);
        BorderBrush = Brushes.Transparent;
        _hint = view.Text(12, ContentView.Secondary, FontWeights.Normal, reply.Placeholder);
        _hint.Margin = new Thickness(9, 0, 0, 0);
        _hint.IsHitTestVisible = false;
        _text = new TextBox
        {
            FontSize = 12,
            MaxLength = MaxLength,
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            SelectionBrush = view.Accent,
            Background = Brushes.Transparent,
            BorderThickness = default,
            Padding = new Thickness(5, 0, 4, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            FocusVisualStyle = null,
            // Varsayılan kenarlık, üstüne gelinince mavi çizgi çizer.
            Template = PlainTemplate(),
        };
        AutomationProperties.SetName(_text, reply.Placeholder);
        _send = new ActionButton(view, "IslandSmallButton", showLabel: false, _ => Send(), 12) { Margin = new Thickness(0, 0, 5, 0), Visibility = Visibility.Collapsed };
        _send.Set(new IslandAction("send", Texts.Get("action.send"), new IslandIcon("\uE724")));
        DockPanel.SetDock(_send, Dock.Right);
        Child = new DockPanel { Children = { _send, new Grid { Background = Brushes.Transparent, Children = { _hint, _text } } } };

        _text.PreviewMouseLeftButtonDown += (_, _) => Focus();
        _text.GotKeyboardFocus += (_, _) => BorderBrush = view.Accent;
        _text.LostKeyboardFocus += (_, _) =>
        {
            BorderBrush = Brushes.Transparent;
            input.SetTyping(false);
        };
        _text.TextChanged += (_, _) =>
        {
            _hint.Visibility = _text.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _send.Visibility = !showSend || string.IsNullOrWhiteSpace(_text.Text) ? Visibility.Collapsed : Visibility.Visible;
        };
        _text.PreviewKeyDown += OnKey;
    }

    /// <summary>Klavyeyi alır; ada yazma bitene kadar açık kalır.</summary>
    public new void Focus()
    {
        if (_text.IsKeyboardFocused)
            return;
        _input.SetTyping(true);
        Keyboard.Focus(_text);
        if (!_text.IsKeyboardFocused)
            _input.SetTyping(false);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            Send();
        else if (e.Key == Key.Escape)
            _input.SetTyping(false);
        else
            return;
        e.Handled = true;
    }

    /// <param name="id">Verilirse yanıtın kendi kimliği yerine gönderilir.</param>
    public void Send(string? id = null)
    {
        string text = _text.Text.Trim();
        if (text.Length == 0)
        {
            Focus();
            return;
        }
        _text.Clear();
        _input.Submit(_key, id ?? _id, text);
        _input.SetTyping(false);
    }

    private static ControlTemplate PlainTemplate()
    {
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        host.SetValue(MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
        host.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        host.SetValue(FocusableProperty, false);
        var back = new FrameworkElementFactory(typeof(Border));
        back.SetValue(BackgroundProperty, Brushes.Transparent);
        back.AppendChild(host);
        return new ControlTemplate(typeof(TextBox)) { VisualTree = back };
    }
}
