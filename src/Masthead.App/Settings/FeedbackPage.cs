using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.App.Store;
using Masthead.App.Updates;
using Masthead.Core.Languages;
using Masthead.Core.Store;
using static Masthead.App.Settings.SettingsParts;

namespace Masthead.App.Settings;

/// <summary>Geliştiriciye giden yazı; giriş istemez. Mağazanın sahibi aynı yerde gelenleri görür.</summary>
internal sealed class FeedbackPage : StackPanel
{
    /// <summary>Yazılmakta olan; başka bölüme bakıp dönünce kaybolmaz.</summary>
    private static string _text = "", _contact = "";

    private readonly StoreAccount _account;
    private List<Feedback>? _received;
    private bool _more, _busy;
    private string _status = "", _problem = "";
    private string? _deleting;

    public FeedbackPage(StoreAccount account)
    {
        _account = account;
        Loaded += (_, _) =>
        {
            _account.Changed += OnAccount;
            Refresh();
            if (_account.Profile is null)
                _ = _account.LoadProfileAsync();
            else
                OnAccount();
        };
        Unloaded += (_, _) => _account.Changed -= OnAccount;
    }

    private bool IsOwner => _account.Profile?.Owner == true;

    /// <summary>Yalnızca sahibi olduğu anlaşılınca yenilenir; yoksa yazarken imleç kutudan çıkardı.</summary>
    private void OnAccount()
    {
        if (IsOwner && _received is null && !_busy)
            _ = LoadAsync();
        else if (!IsOwner && _received is not null)
        {
            _received = null;
            Refresh();
        }
    }

    private void Refresh()
    {
        Children.Clear();
        Children.Add(Note(Texts.Get("feedback.about")));
        Children.Add(Heading(Texts.Get("feedback.text")));
        Children.Add(Box(Input("feedback.text", _text, Feedback.MaxText, lines: true, text => _text = text)));
        Children.Add(Heading(Texts.Get("feedback.contact")));
        Children.Add(Box(Input("feedback.contact", _contact, Feedback.MaxContact, lines: false, text => _contact = text)));
        Children.Add(Note(Texts.Format("feedback.note", ("version", Updater.AppVersion), ("windows", Windows))));
        var send = TextButton(Texts.Get("store.send"), () => _ = SendAsync());
        send.IsEnabled = !_busy;
        Children.Add(send);
        if (_status.Length > 0)
            Children.Add(Note(_status));
        if (IsOwner)
            ShowReceived();
    }

    private static string Windows => Environment.OSVersion.Version.ToString();

    private static TextBox Input(string name, string text, int max, bool lines, Action<string> changed)
    {
        var box = new TextBox
        {
            Text = text,
            MaxLength = max,
            AcceptsReturn = lines,
            TextWrapping = lines ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MinHeight = lines ? 110 : 0,
            MaxHeight = 200,
            VerticalScrollBarVisibility = lines ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden,
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            Background = Brushes.Transparent,
            BorderThickness = default,
        };
        AutomationProperties.SetName(box, Texts.Get(name));
        box.TextChanged += (_, _) => changed(box.Text);
        return box;
    }

    private async Task SendAsync()
    {
        string text = StoreReviews.Clean(_text, Feedback.MaxText);
        if (text.Length < Feedback.MinText)
        {
            _status = Texts.Get("feedback.short");
            Refresh();
            return;
        }
        (_busy, _status) = (true, Texts.Get("feedback.sending"));
        Refresh();
        try
        {
            await _account.CallAsync("store_send_feedback", new { new_body = text, new_contact = StoreReviews.Clean(_contact, Feedback.MaxContact), app = Updater.AppVersion.ToString(), os = Windows });
            (_text, _status) = ("", Texts.Get("feedback.sent"));
        }
        catch (StoreException e)
        {
            // Yazılan durur, yeniden denenebilir.
            _status = e.Reason == "too_many" ? e.Message : Texts.Get("feedback.failed");
        }
        _busy = false;
        Refresh();
        if (IsOwner)
            await LoadAsync();
    }

    // Gelenler

    private void ShowReceived()
    {
        Children.Add(Heading(Texts.Get("feedback.received")));
        if (_problem.Length > 0)
            Children.Add(Note(_problem));
        if (_received is null)
            return;
        if (_received.Count == 0)
            Children.Add(Note(Texts.Get("feedback.none")));
        foreach (var item in _received)
            Children.Add(Row(item));
        if (_more)
            Children.Add(TextButton(Texts.Get("store.more"), () => _ = LoadAsync(more: true)));
    }

    private Border Row(Feedback item)
    {
        string facts = string.Join("  ·  ", new[] { item.At.LocalDateTime.ToString("g", Core.Languages.Language.Culture), "Masthead " + item.Version, "Windows " + item.Windows });
        var body = Stack(
            new TextBlock { Text = facts, FontSize = 11.5, Opacity = 0.65, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = item.Text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 2) });
        if (item.Contact is not null)
            body.Children.Add(new TextBlock { Text = item.Contact, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(TextButton(_deleting == item.Id ? Texts.Get("store.deleteReviewSure") : Texts.Get("store.delete"), () =>
        {
            if (_deleting == item.Id)
                _ = DeleteAsync(item.Id);
            else
            {
                _deleting = item.Id;
                Refresh();
            }
        }));
        return Box(body);
    }

    private async Task DeleteAsync(string id)
    {
        _deleting = null;
        try
        {
            await _account.CallAsync("store_delete_feedback", new { feedback_id = id });
            _received?.RemoveAll(f => f.Id == id);
            _problem = "";
        }
        catch (StoreException e)
        {
            _problem = e.Message;
        }
        Refresh();
    }

    private async Task LoadAsync(bool more = false)
    {
        int skip = more ? _received?.Count ?? 0 : 0;
        try
        {
            var rows = Feedback.Read(await _account.CallAsync("store_feedback", new { skip }));
            _more = rows.Count > Feedback.PageSize;
            var page = rows.Take(Feedback.PageSize);
            _received = skip == 0 ? [.. page] : [.. _received!.Concat(page).DistinctBy(f => f.Id)];
            _problem = "";
        }
        catch (Exception e) when (e is StoreException or JsonException)
        {
            _problem = Texts.Get("feedback.loadFailed");
        }
        Refresh();
    }
}
