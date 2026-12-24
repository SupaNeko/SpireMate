using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SpireMate;

int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
    passed++;
}

using var resource = typeof(Locale).Assembly.GetManifestResourceStream("SpireMate.translations.json")!;
using var doc = JsonDocument.Parse(resource);
var keys = new HashSet<string>();
foreach (var line in doc.RootElement.EnumerateObject())
{
    Check(keys.Add(line.Name), "Duplicate key " + line.Name);
    var languages = line.Value.EnumerateObject().Select(x => x.Name).Where(k => k != "game").Order().ToArray();
    if (line.Value.TryGetProperty("game", out var reference))
        Check(Regex.IsMatch(reference.GetString()!, @"^\w+/[\w.]+$"), "Game reference " + line.Name);
    Check(languages.SequenceEqual(new[] { "en", "ja", "zh" }), "Incomplete row " + line.Name);
    string[]? expected = null;
    foreach (string language in languages)
    {
        Locale.Language = language;
        string template = line.Value.GetProperty(language).GetString()!;
        var slots = Regex.Matches(template, @"\{[0-9]\}").Select(x => x.Value).Order().ToArray();
        expected ??= slots;
        Check(slots.SequenceEqual(expected) && !string.IsNullOrWhiteSpace(template), line.Name + " in " + language);
        var values = Enumerable.Range(0, expected.Length).Select(i => (object)$"<{i}>").ToArray();
        Check(Locale.T(line.Name, values) == string.Format(template, values), "Format " + line.Name);
    }
}
Check(Locale.Resolve(null, "JPN") == "ja" && Locale.Resolve("auto", "ja-JP") == "ja", "Japanese game");
Check(Locale.Resolve("auto", "zhs") == "zh" && Locale.Resolve("auto", "zht") == "zh", "Chinese game");
Check(Locale.Resolve("auto", "eng") == "en" && Locale.Resolve("invalid", "kor") == "en", "Fallback");
Check(Locale.Resolve("ja", "eng") == "ja" && Locale.Resolve("en", "jpn") == "en", "Manual preference");
Locale.Language = "ja";
Locale.UseGameLanguage = true;
foreach (var line in doc.RootElement.EnumerateObject())
{
    if (!line.Value.TryGetProperty("game", out var reference)) continue;
    Check(Locale.T(line.Name) == line.Value.GetProperty("ja").GetString(), "Missing native term " + line.Name);
    Locale.GameTerms[reference.GetString()!] = "native " + line.Name;
    Check(Locale.T(line.Name) == "native " + line.Name, "Native match " + line.Name);
}
Locale.UseGameLanguage = false;
Check(Locale.T("log.end") == "ターン終了", "Manual choice falls back to mod translation");
Locale.GameTerms.Clear();

var row = new Dictionary<string, Dictionary<string, string>> { ["log.add"] = new() {
    ["zh"] = "加入牌组 {0}", ["en"] = "Added {0}", ["ja"] = "追加 {0}", ["game"] = "ui/key" } };
Locale.ApplyOverrides(row, """{"log.add":{"ja":"{0}を入手","zh":"bad {9}","en":"bad {0,999999999}","xx":"ignored"},"extra":{"ja":"ignored"}}""");
Check(row.Count == 1 && row["log.add"].Count == 4 && row["log.add"]["ja"] == "{0}を入手" &&
    row["log.add"]["zh"] == "加入牌组 {0}" && row["log.add"]["en"] == "Added {0}", "Safe override");
Locale.ApplyOverrides(row, """{"log.add":{"ja":"{0}{0}","en":null,"zh":"{","game":"not/allowed"}}""");
Check(row["log.add"]["ja"] == "{0}を入手" && row["log.add"]["game"] == "ui/key", "Reject invalid override fields");

var card = Phrase.Game("cards", "STRIKE.title", "打击", "+");
var play = new Phrase("log.play", [card, new Phrase("log.target", [new Phrase("player.seat", [2, "AI{0}"])])]);
var wire = play.Pack();
Check(wire != null && Encoding.UTF8.GetByteCount(wire) <= Phrase.MaxBytes, "Packet size");
Locale.Language = "zh";
Check(Phrase.Unpack(wire)?.ToString() == "打出  打击+ → 玩家 2 · AI{0}", "Chinese target");
Locale.Language = "ja";
Check(Phrase.Unpack(wire)?.ToString() == "カードを使用  ストライク+ → プレイヤー2 · AI{0}", "Japanese target");
Locale.Language = "en";
Check(Phrase.Unpack(wire)?.ToString() == "Play  打击+ → Player 2 · AI{0}", "Literal fallback and name");
Check(wire == play.Pack(), "Language-independent payload");
var existing = new Journal.Note(5, 1, Journal.Battle, 2, 1, "旧记录");
var saved = JsonSerializer.Serialize(existing);
Check(!saved.Contains("Payload") && JsonSerializer.Deserialize<Journal.Note>(saved)!.Restore() == existing, "Old save shape");
Check((existing with { Payload = "broken" }).Restore() == existing, "Invalid optional payload uses old text");
Check(Journal.Note.Receive(0, 1, Journal.Nick, 0, 0, wire!).Display == wire, "Names cannot select a message template");
var alert = new Phrase("timeout.follow", ["Test AI", "IRONCLAD", new Phrase("timeout.event"), 3]);
var bubble = Journal.Note.Receive(0, 1, Journal.TimeoutPopup, 1, 0, alert.Pack()!);
Check(bubble.Display.Contains("Test AI") && bubble.Display.Contains("host") && bubble.Display.Contains("3 retries"),
    "live timeout message includes the actor, retry count and action");
Locale.Language = "zh";
Check(bubble.Display.Contains("跟随房主") && bubble.Display.Contains("计算超时"), "localized timeout alert");
Locale.Language = "en";
var received = Journal.Note.Receive(1, 1, Journal.Battle, 2, 1, wire!);
Check(received.Display.StartsWith("Play") && received.WireText == wire, "Received English log");
Locale.Language = "ja";
Check(received.Display.StartsWith("カードを使用") && received.Text.StartsWith("Play"), "Playback after language switch");
var reward = new Phrase("log.reward", [card, Phrase.List(Enumerable.Repeat(card, 5))]);
Check(Phrase.Unpack(reward.Pack())?.ToString() == reward.ToString(), "Five reward choices");
var large = new Phrase("log.add", [new string('界', 400)]);
Check(large.Pack() == null && Phrase.Clip(large.ToString()).Length == 200, "Oversize notice");
var clipped = Phrase.Clip(new string('x', 198) + "🌏abc");
Check(!clipped.Any(char.IsSurrogate) && clipped.EndsWith('…'), "Unicode-safe truncation");
foreach (var raw in new[] { null, "老存档", "Strike", wire![..^1], "\u001eSM1:null",
    "\u001eSM1:{\"a\":[null],\"v\":\"log.add\"}", "\u001eSM1:{\"a\":[],\"v\":\"@\"}",
    "\u001eSM1:{\"v\":\"bad.key\",\"a\":[]}", "\u001eSM1:" + new string('x', 1024) })
    Check(Phrase.Unpack(raw) == null, "Retain legacy or malformed text");

var directory = Directory.CreateTempSubdirectory("SpireMateLanguage");
var path = Path.Combine(directory.FullName, "settings.json");
try
{
    File.WriteAllText(path, """{"routeMode":"independent","sharedEventMode":"followHost","other":42}""");
    var settings = new VoteSettings(path);
    Check(settings.Language == "auto", "Old settings");
    settings.SelectLanguage("ja");
    var copy = new VoteSettings(path);
    Check(copy.Language == "ja" && copy.RouteMode == VoteMode.Independent &&
          copy.SharedEventOverride == VoteMode.FollowHost, "Persist independently");
    copy.SelectRoute(VoteMode.FollowHost);
    copy.SelectLanguage("bad");
    Check(new VoteSettings(path).Language == "ja" && File.ReadAllText(path).Contains("42"), "Preserve fields");
    copy.SelectLanguage("auto");
    Check(new VoteSettings(path).Language == "auto", "Reset to game");
    var blocked = new VoteSettings(Path.Combine(path, "nested.json"));
    blocked.SelectLanguage("en");
    Check(blocked.Problem != null && blocked.Language == "en", "Read-only folder");
}
finally { File.Delete(path); directory.Delete(); }
// Optional, offline replay of snapshots from isolated co-op sessions.
int legacy = 0, replayed = 0;
foreach (var file in args)
{
    using var snapshot = JsonDocument.Parse(File.ReadAllText(file));
    foreach (var item in snapshot.RootElement.GetProperty("Records").EnumerateArray())
    {
        var record = item.Deserialize<Journal.Note>()!;
        Check(record.Restore() == record, "Incoming payload was damaged");
        Check(JsonSerializer.Deserialize<Journal.Note>(JsonSerializer.Serialize(record)) == record, "Save round trip");
        foreach (string language in new[] { "zh", "en", "ja" })
        {
            Locale.Language = language;
            var peer = Journal.Note.Receive(record.Number, record.Id, record.Kind, record.Floor, record.Turn, record.WireText);
            Check(peer.WireText == record.WireText && peer.Display == record.Display &&
                !string.IsNullOrEmpty(peer.Display), "Replayed a different action");
            if (record.Payload == null) Check(peer.Display == record.Text, "Rewrote a legacy record");
            else Check(!Locale.Has(peer.Display), "Unrendered message key");
        }
        if (record.Payload == null) legacy++; else replayed++;
    }
}
if (args.Length > 0) Console.WriteLine($"Replayed {replayed} localized and {legacy} legacy records in three languages.");
Console.WriteLine($"Passed {passed} checks across {keys.Count} keys and three languages.");

namespace SpireMate
{
    internal static class Entry { internal static void Info(string message) { } }
}
