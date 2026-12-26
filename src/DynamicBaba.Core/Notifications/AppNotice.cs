using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.Notifications;

/// <summary>Bir uygulamanın Windows bildirimi. Yalnızca bellekte durur, dosyaya veya günlüğe yazılmaz.</summary>
/// <param name="Id">Windows'un verdiği numara.</param>
/// <param name="Buttons">Uygulamanın kendi düğmelerinden dışarıdan basılabilenlerin adları.</param>
/// <param name="Reply">Yazılarak yanıtlanabiliyorsa kutunun içindeki yazı.</param>
/// <param name="Rings">Windows bunu standart sesiyle duyururdu.</param>
public sealed record AppNotice(uint Id, NoticeApp App, string Title, string Text, DateTimeOffset At,
    IslandIcon? Icon = null, bool CanOpen = true, IReadOnlyList<string>? Buttons = null, string? Reply = null, bool Rings = true);

/// <param name="Id">Windows'taki uygulama kimliği (AUMID).</param>
public sealed record NoticeApp(string Id, string Name);
