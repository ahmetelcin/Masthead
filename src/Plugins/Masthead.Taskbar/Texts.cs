using Masthead.Core.Languages;

namespace Masthead.Taskbar;

/// <summary>Eklentinin kendi metinleri; dili ada seçer.</summary>
internal static class Texts
{
    private static readonly TextSet Set = new(typeof(Texts).Assembly, "Masthead.Taskbar");

    public static string Count(string key, int count) => Set.Count(key, count);
}
