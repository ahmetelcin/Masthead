using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Todos;

/// <summary>Yapılacakların sayfası ve yazı kutusunun durduğu ikinci menü.</summary>
public static class TodoContent
{
    public const string ModuleId = "todo", ListId = "list", EntryId = "entry";
    public const string ClearAction = "clear", RemoveAction = "remove", AddReply = "add";
    private const string TogglePrefix = "toggle:", PeekPrefix = "peek:";
    private static readonly IslandIcon Icon = new("\uE9D5"), Open = new("\uE739"), Done = new("\uE73A");

    public static ContentKey Page { get; } = new(ModuleId, ListId);

    public static IslandContent List(TodoList list)
    {
        var page = new IslandContent(ListId, Texts.Get("page.todo"), Texts.Get("todo.empty"), Icon, PanelOnly: true, Layout: IslandLayout.Inbox);
        if (list.Items.Count == 0)
            return page;
        int left = list.Items.Count(i => !i.Done);
        return page with
        {
            Text = left == 0 ? Texts.Get("todo.allDone") : Texts.Count("todo.left", left),
            Rows = [.. list.Items.Select(i => new IslandRow($"{i.Id}", i.Text, "", Icon: i.Done ? Done : Open, Action: $"{TogglePrefix}{i.Id}", Peek: $"{PeekPrefix}{i.Id}") { Done = i.Done })],
            Actions = left < list.Items.Count ? [new(ClearAction, Texts.Get("todo.clear"))] : null,
        };
    }

    /// <param name="peeked">Üstüne gelinen madde: satıra sığmayan yazısı burada bütün görünür, silinebilir.</param>
    /// <param name="notSaved">Son değişiklik diske yazılamadı.</param>
    public static IslandContent Entry(TodoList list, TodoItem? peeked, bool notSaved) => new(EntryId, "",
        notSaved ? Texts.Get("todo.notSaved") : peeked?.Text ?? (list.IsFull ? Texts.Get("todo.full") : null),
        PanelOnly: true, Layout: IslandLayout.Detail, CompanionOf: Page, OfRow: peeked is null ? null : $"{peeked.Id}",
        Actions: peeked is null ? null : [new(RemoveAction, Texts.Get("todo.remove"), new("\uE74D"), IconOnly: true)],
        Reply: list.IsFull ? null : new IslandReply(AddReply, Texts.Get("todo.hint")));

    public static int? Toggled(string action) => IdOf(action, TogglePrefix);

    public static int? Peeked(string action) => IdOf(action, PeekPrefix);

    private static int? IdOf(string action, string prefix) => action.StartsWith(prefix, StringComparison.Ordinal)
        && int.TryParse(action.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : null;
}
