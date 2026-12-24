namespace SpireMate;

internal static partial class Locale
{
    internal static string? OverridePath => null;
    internal static string Language { get; set; } = "zh";
    internal static bool UseGameLanguage { get; set; }
    internal static readonly Dictionary<string, string> GameTerms = new();
    internal static string GameTerm(string table, string key, string fallback)
    {
        if (table == "cards" && key == "STRIKE.title" && Language == "ja") return "ストライク";
        return GameTerms.GetValueOrDefault(table + "/" + key, fallback);
    }
}
