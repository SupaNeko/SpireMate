using System;
using System.IO;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Saves;

namespace SpireMate;

internal static partial class Locale
{
    internal static string? OverridePath =>
        Path.Combine(Path.GetDirectoryName(VoteSettings.SettingsPath)!, "translations.json");

    private static string? GameLanguage => LocManager.Instance?.Language ?? SaveManager.Instance?.SettingsSave?.Language;
    internal static string Language => Resolve(VoteSettings.Local.Language, GameLanguage);
    internal static bool UseGameLanguage => VoteSettings.Local.Language == "auto" ||
        (GameLanguage is "zhs" or "zht" or "jpn" or "eng" && Language == Resolve("auto", GameLanguage));

    // The game owns its vocabulary. Do not change the game's locale, request
    // files from peers, or re-evaluate an event to translate a history line.
    internal static string GameTerm(string table, string key, string fallback)
    {
        try
        {
            if (LocManager.Instance == null || !LocManager.Instance._tables.TryGetValue(table, out var source) ||
                !source.HasEntry(key)) return fallback;
            string raw = source.GetRawText(key);
            if (string.IsNullOrWhiteSpace(raw) || raw.Contains('{')) return fallback;
            var plain = Caption.Plain(raw);
            return plain.Length == 0 ? fallback : plain;
        }
        catch (Exception) { return fallback; }
    }
}
