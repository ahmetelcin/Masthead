using System.Text.Json;
using Masthead.Core.Content;

namespace Masthead.Core.Todos;

public sealed record TodoItem(int Id, string Text, bool Done = false);

/// <summary>Yapılacaklar: en yeni üstte, bitenler altta.</summary>
public sealed class TodoList
{
    public const int Max = ContentRules.MaxInboxRows, MaxText = 200;

    private List<TodoItem> _items = [];

    public IReadOnlyList<TodoItem> Items => _items;

    public bool IsFull => _items.Count >= Max;

    public TodoItem? Find(int? id) => _items.Find(i => i.Id == id);

    /// <returns>Yazı boşsa veya liste doluysa <c>false</c>.</returns>
    public bool Add(string text)
    {
        text = Clean(text);
        if (text.Length == 0 || IsFull)
            return false;
        _items.Insert(0, new TodoItem(_items.Select(i => i.Id).DefaultIfEmpty().Max() + 1, text));
        return true;
    }

    /// <summary>Yapıldı diye işaretler veya geri alır; iki durumda da kendi bölümünün başına geçer.</summary>
    public void Toggle(int id)
    {
        if (Find(id) is not { } item)
            return;
        _items.Remove(item);
        _items.Insert(item.Done ? 0 : _items.Count(i => !i.Done), item with { Done = !item.Done });
    }

    public void Remove(int id) => _items.RemoveAll(i => i.Id == id);

    public void ClearDone() => _items.RemoveAll(i => i.Done);

    public string Serialize() => JsonSerializer.Serialize(_items);

    /// <summary>Bozuk dosyada okunabilen maddeler kalır; hiç okunamıyorsa liste boş başlar.</summary>
    public static TodoList Parse(string? json)
    {
        var list = new TodoList();
        try
        {
            var saved = json is null ? null : JsonSerializer.Deserialize<List<TodoItem?>>(json);
            list._items = [.. (saved ?? []).OfType<TodoItem>()
                .Where(i => i.Id is > 0 and < int.MaxValue && !string.IsNullOrWhiteSpace(i.Text))
                .DistinctBy(i => i.Id).Select(i => i with { Text = Clean(i.Text) }).OrderBy(i => i.Done).Take(Max)];
        }
        catch (JsonException)
        {
            // Liste boş kalır.
        }
        return list;
    }

    private static string Clean(string text)
    {
        text = text.ReplaceLineEndings(" ").Trim();
        if (text.Length <= MaxText)
            return text;
        return text[..(char.IsHighSurrogate(text[MaxText - 1]) ? MaxText - 1 : MaxText)];
    }
}
