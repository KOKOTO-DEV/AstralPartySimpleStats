namespace AstralPartySimpleStats;

internal static class GameLanguagePolicy
{
    // AstralParty.Runtime LanguageType, verified against the game's settings UI.
    internal static string? FromGame(int value) => value switch
    {
        10 => "en", 22 => "ja", 23 => "ko", 40 => "zh-CN", 41 => "zh-TW", _ => null
    };

    internal static bool IsAutomatic(string? requested) => string.IsNullOrWhiteSpace(requested)
        || requested.Equals("Auto", System.StringComparison.OrdinalIgnoreCase);

    internal static string Select(string? requested, int? gameValue, string current)
    {
        if (!IsAutomatic(requested)) return L.Resolve(requested!, current);
        return gameValue.HasValue ? FromGame(gameValue.Value) ?? current : current;
    }
}
