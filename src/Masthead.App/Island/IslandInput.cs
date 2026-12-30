using Masthead.Core.Content;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Görünümün kullanıcı hareketlerini ilettiği yer. Kararları durum makinesi verir.</summary>
public sealed record IslandInput(
    Action<ContentKey, string> Action,
    Func<ControlRef, bool> BeginDrag,
    Action<double> MoveDrag,
    Action<double> EndDrag,
    Action CancelDrag,
    Action<int> ScrollPage,
    Func<int, int> MovePage,
    Action<ContentKey, string, string> Submit,
    Action<bool> SetTyping,
    Action<ContentKey?> OpenMenu,
    Action OpenSettings)
{
    /// <summary>Büyük menüde yandaki ana ekrana geçer.</summary>
    public Action<int> ScrollHome { get; init; } = _ => { };

    /// <summary>Yalnızca bakılan görünümler için; hiçbir hareket bir şey yapmaz.</summary>
    public static IslandInput None { get; } = new((_, _) => { }, _ => false, _ => { }, _ => { }, () => { }, _ => { }, _ => 0,
        (_, _, _) => { }, _ => { }, _ => { }, () => { });
}
