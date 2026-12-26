using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.Core.Diagnostics;

/// <summary>Çöktükten sonraki açılışta çıkan soru. Yanıtlanmazsa rapor ayarlarda bekler.</summary>
public static class CrashNotice
{
    public const string ModuleId = "crash", ShowAction = "show", DeleteAction = "delete";

    public static NotificationEntry Build() => new(new(ModuleId, "report"),
        new IslandContent("report", Texts.Get("crash.title"), Texts.Get("crash.text"), new("\uE9D9"),
            Actions: [new(ShowAction, Texts.Get("crash.show")), new(DeleteAction, Texts.Get("crash.no"))]), TimeSpan.FromSeconds(15));
}
