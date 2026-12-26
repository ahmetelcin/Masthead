using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.Core.Plugins;

/// <summary>Dosyaları değişen eklenti çalıştırılmayınca çıkan soru. Yanıtlanmazsa eklenti kapalı kalır.</summary>
public static class PluginNotice
{
    public const string ModuleId = "plugins", TrustAction = "trust", CloseAction = "close";

    private static readonly TimeSpan Time = TimeSpan.FromSeconds(15);

    public static NotificationEntry Changed(string id, string name) => new(new(ModuleId, id),
        new IslandContent(id, Texts.Format("plugin.changedTitle", ("name", name)), Texts.Get("plugin.changedText"), new("\uE7BA"),
            Actions: [new(TrustAction, Texts.Get("plugin.trust")), new(CloseAction, Texts.Get("plugin.keepOff"))]), Time);
}
