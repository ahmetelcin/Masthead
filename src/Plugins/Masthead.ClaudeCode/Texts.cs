using Masthead.Core.Languages;

namespace Masthead.ClaudeCode;

/// <summary>Eklentinin kendi metinleri; dili ada seçer.</summary>
internal static class Texts
{
    private static readonly TextSet Set = new(typeof(Texts).Assembly, "Masthead.ClaudeCode");

    public static string Get(string key) => Set.Get(key);

    public static string Format(string key, params ReadOnlySpan<(string Name, object? Value)> values) => Set.Format(key, values);

    public static string Count(string key, int count) => Set.Count(key, count);
}
