using System.Globalization;
using System.Text;
using AstralPartySimpleStats;

internal static class LocalizationTests
{
    public static void Run()
    {
        var previous = L.Language;
        var checks = 0;
        void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
        try
        {
            foreach (var pair in new[] { ("ko-KR", "ko"), ("en-US", "en"), ("zh-CN", "zh-CN"), ("zh-SG", "zh-CN"), ("zh-Hans", "zh-CN"), ("zh-TW", "zh-TW"), ("zh-HK", "zh-TW"), ("zh-Hant", "zh-TW"), ("ja-JP", "ja"), ("fr-FR", "en") })
                Check(L.Resolve("Auto", pair.Item1) == pair.Item2, "automatic language " + pair.Item1);
            Check(L.Resolve("ja", "ko-KR") == "ja", "manual override");
            Check(L.Resolve("invalid", "ko-KR") == "en", "unsupported language fallback");
            var current = "ko";
            foreach (var pair in new[] { (22, "ja"), (10, "en"), (40, "zh-CN"), (41, "zh-TW"), (23, "ko"), (22, "ja") })
            {
                current = GameLanguagePolicy.Select("Auto", pair.Item1, current);
                Check(current == pair.Item2, "live game language switch " + pair.Item1);
            }
            Check(GameLanguagePolicy.Select("Auto", 0, "ja") == "ja", "unloaded game retains last language");
            Check(GameLanguagePolicy.Select("Auto", null, "en") == "en", "missing game retains fallback");
            Check(GameLanguagePolicy.Select("Auto", 999, "zh-TW") == "zh-TW", "unknown game enum retains last language");
            Check(GameLanguagePolicy.Select("ko", 22, "en") == "ko", "manual Korean overrides Japanese game");
            Check(GameLanguagePolicy.Select("ja", 23, "en") == "ja", "manual Japanese overrides Korean game");
            Check(GameLanguagePolicy.Select("auto", 22, "ko") == "ja", "automatic case insensitive");
            Check(GameLanguagePolicy.Select("", 22, "ko") == "ja", "blank automatic selection");
            var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes("PvP\t승\tTitle\tName\nPvP\t2위\tTitle\tName\nPvE\t패\t미상\t미상"));
            var recent = RecentHistory.Parse("1", payload)!;
            foreach (var language in L.Codes)
            {
                L.Language = language;
                foreach (var entry in L.Text)
                    Check(entry.Value.Length == L.Codes.Length && !string.IsNullOrWhiteSpace(L.T(entry.Key)) && L.T(entry.Key) != entry.Key, "translation " + language + "/" + entry.Key);
                var caption = new PlayerDetails(1, true, true, 100, 203, 230, 656).Caption;
                Check(caption.Contains("88.26% (203/230)") && caption.Contains("218.6 (656)"), "numbers preserved " + language);
                Check(caption.StartsWith(L.T("winrate") + ": ") && caption.Contains(L.T("manner") + ": 100"), "translated caption " + language);
                Check(recent.Summary.EndsWith("(1/3)"), "win total preserved " + language);
                Check(recent.Column(0, true).Contains("02. PvP " + L.T("rank2") + " Name"), "rank and name " + language);
                Check(recent.Column(0).Contains(L.T("unknown")), "unknown character " + language);
                Check(recent.ForMode("PvP").Rows.Count == 2, "mode filter unaffected " + language);
                Check(RecentHistory.Parse("0", payload)!.Summary == L.T("recent") + ": " + L.T("private"), "private history " + language);
            }
            L.Language = "en";
            Check(recent.Summary == "Recent: WLL (1/3)", "English compact sequence");
            Check(L.Character("캐릭터 42") == "Character 42", "character ID fallback");
            L.Language = "ko";
            Check(recent.Summary == "최근: 승패패 (1/3)", "Korean compatibility");
            Console.WriteLine(checks + " localization checks passed.");
        }
        finally { L.Language = previous; }
    }
}
