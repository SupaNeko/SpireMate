using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SpireMate;

// The same UTF-8 resource is compiled into both game builds. A local override
// is a sparse subset of it, never executable code or a network preference.
internal static partial class Locale
{
    internal static readonly string[] Choices = ["auto", "zh", "en", "ja"];
    private static readonly HashSet<(string key, string language)> customized = new();
    private static readonly Lazy<Dictionary<string, Dictionary<string, string>>> translations = new(Load);

    internal static string Resolve(string? preference, string? gameLanguage)
    {
        if (preference is "zh" or "ja" or "en") return preference;
        if (gameLanguage?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) == true) return "zh";
        if (gameLanguage?.StartsWith("ja", StringComparison.OrdinalIgnoreCase) == true ||
            string.Equals(gameLanguage, "jpn", StringComparison.OrdinalIgnoreCase)) return "ja";
        return "en";
    }

    private static Dictionary<string, Dictionary<string, string>> Load()
    {
        using var stream = typeof(Locale).Assembly.GetManifestResourceStream("SpireMate.translations.json")
            ?? throw new InvalidDataException("Missing SpireMate translations");
        var table = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
        try
        {
            if (OverridePath is { } path && File.Exists(path) && new FileInfo(path).Length <= 1024 * 1024)
                ApplyOverrides(table, File.ReadAllText(path), customized);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or
            ArgumentException or InvalidOperationException)
        {
            Entry.Info("Ignoring local translations: " + e.GetType().Name);
        }
        return table;
    }

    internal static void ApplyOverrides(Dictionary<string, Dictionary<string, string>> table, string json,
        HashSet<(string key, string language)>? changed = null)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 5 });
        if (document.RootElement.ValueKind != JsonValueKind.Object) return;
        foreach (var item in document.RootElement.EnumerateObject())
        {
            if (item.Value.ValueKind != JsonValueKind.Object || !table.TryGetValue(item.Name, out var row)) continue;
            foreach (var cell in item.Value.EnumerateObject())
            {
                if (cell.Name is not ("zh" or "en" or "ja") || cell.Value.ValueKind != JsonValueKind.String ||
                    !row.TryGetValue(cell.Name, out var original)) continue;
                string? text = cell.Value.GetString();
                if (string.IsNullOrWhiteSpace(text) || text.Length > 600) continue;
                // Only allow the original numbered placeholders, in any order.
                // In particular, ignore alignment specifiers and unmatched braces.
                const string slot = @"\{[0-9]\}";
                if (Regex.Replace(text, slot, "").IndexOfAny(['{', '}']) >= 0) continue;
                static IEnumerable<string> Slots(string s) => Regex.Matches(s, slot).Select(m => m.Value).Order();
                if (!Slots(original).SequenceEqual(Slots(text))) continue;
                row[cell.Name] = text;
                changed?.Add((item.Name, cell.Name));
            }
        }
    }

    internal static bool Has(string key) => translations.Value.ContainsKey(key);

    internal static string T(string key, params object[] args)
    {
        if (!translations.Value.TryGetValue(key, out var row)) return key;
        string language = Language;
        var template = row.GetValueOrDefault(language) ?? row["en"];
        // Reuse actual button/legend labels when possible. A language override
        // must still work without switching the game's global localization.
        if (row.TryGetValue("game", out var term) && !customized.Contains((key, language)) && UseGameLanguage)
        {
            int slash = term.IndexOf('/');
            if (slash > 0) template = GameTerm(term[..slash], term[(slash + 1)..], template);
        }
        if (args.Length == 0) return template;
        try { return string.Format(CultureInfo.InvariantCulture, template, args); }
        catch (FormatException) { return key; }
    }
}
