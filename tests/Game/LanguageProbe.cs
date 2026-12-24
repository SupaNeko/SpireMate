using System;
using System.IO;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes;

namespace SpireMate;

// Runs only in the isolated harness. Interact with the same dropdown that
// a player uses and check the page, the underlying notice and the saved key.
internal static class LanguageProbe
{
    internal static bool Enabled => CommandLineHelper.GetValue("scenario") == "language";
    private static string Expected => CommandLineHelper.GetValue("mate-language") switch
    {
        "jpn" => "ja", "zht" or "zhs" => "zh", _ => "en"
    };
    private static int stage;
    private static Journal.Note? earlier;
    private static int seat;
    private static readonly string[] languages = ["ja", "en", "zh", "auto"];

    private static void Choose(OptionButton picker, string code)
    {
        var path = VoteSettings.SettingsPath;
        if (!path.StartsWith(System.Environment.GetEnvironmentVariable("APPDATA")! + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)) throw new Exception("Test must not write to a live profile");
        if (picker.Disabled || !picker.IsVisibleInTree() || picker.ItemCount != 4 ||
            !new Rect2(Vector2.Zero, picker.GetViewportRect().Size).Encloses(picker.GetGlobalRect()))
            throw new Exception("Language picker not visible on screen");
        var settings = VoteSettings.Local;
        var route = settings.RouteMode;
        var events = settings.SharedEventOverride;
        var model = Journal.Model;
        int index = Array.IndexOf(Locale.Choices, code);
        picker.Select(index);
        picker.EmitSignal(OptionButton.SignalName.ItemSelected, index);
        var saved = new VoteSettings(path);
        if (saved.Language != code || saved.Problem != null || saved.RouteMode != route ||
            saved.SharedEventOverride != events || model != Journal.Model ||
            Locale.Language != (code == "auto" ? Expected : code))
            throw new Exception("Preference did not persist independently " + code);
    }

    internal static void Menu(Node menu, Button button)
    {
        if (!Enabled) return;
        var picker = (OptionButton)menu.FindChild("MateMenuLanguage", true, false);
        foreach (var code in languages)
        {
            Choose(picker, code);
            if (button.Text != Locale.T("menu.local")) throw new Exception("Stale menu after language change");
        }
        Entry.Info("LAB language menu pass " + button.Text);
    }

    private static void CheckCard(Journal.Note record)
    {
        var data = Phrase.Unpack(record.Payload)!;
        if (data.Arguments?[0] is not { Value: "@", Arguments: { Length: 4 } fields })
            throw new Exception("A played card has no localization key");
        string card = new LocString(fields[0].Value, fields[1].Value).GetFormattedText() + fields[3].Value;
        string verb = Locale.Language switch { "ja" => "カードを使用", "zh" => "打出", _ => "Play" };
        if (!record.Display.StartsWith(verb) || !record.Display.Contains(card))
            throw new Exception($"Wrong translated play, expected {verb} {card}, got {record.Display}");
        Entry.Info($"LAB translated game={LocManager.Instance.Language} ui={Locale.Language} id={record.Number} {record.Display}");
    }

    private static void NativeLabels()
    {
        using var stream = typeof(Locale).Assembly.GetManifestResourceStream("SpireMate.translations.json")!;
        using var labels = System.Text.Json.JsonDocument.Parse(stream);
        int count = 0;
        foreach (var item in labels.RootElement.EnumerateObject())
        {
            if (!item.Value.TryGetProperty("game", out var loc)) continue;
            var path = loc.GetString()!.Split('/');
            var game = new LocString(path[0], path[1]);
            if (!game.Exists() || Locale.T(item.Name) != Caption.Plain(game.GetFormattedText()))
                throw new Exception("Game language mismatch: " + item.Name);
            count++;
        }
        Entry.Info($"LAB native labels checked {count}");
    }

    internal static void Check(NRun root, Action<string> click)
    {
        if (stage == 7) return;
        var picker = (OptionButton)root.FindChild("MateViewerLanguage", true, false);
        var viewer = Inspector.instance!;
        if (stage == 0)
        {
            if (Locale.Language != Expected || picker.Selected != 0 || LocManager.Instance.Language != CommandLineHelper.GetValue("mate-language"))
                throw new Exception("Did not follow game language");
            NativeLabels();
            seat = viewer.bots.Length - 1;
            click("ViewSeat" + seat);
            click("ViewerTab3");
            stage++;
            return;
        }
        var all = Journal.Lines.Where(n => n.Id == viewer.bots[seat].NetId && n.Kind == Journal.Battle).ToList();
        if (stage == 1)
        {
            var sample = all.FirstOrDefault(n => Phrase.Unpack(n.Payload)?.Value == "log.play");
            if (sample == null || root.FindChild("EarlierPlay", true, false) is not Button { Disabled: false }) return;
            CheckCard(sample);
            click("EarlierPlay");
            earlier = all.Single(n => n.Number == viewer.playback);
            stage++;
            return;
        }
        if (viewer.playback != earlier!.Number || viewer.index != seat || viewer.page != 3 ||
            viewer.tabs[3].Text != Locale.T("view.battle") ||
            !viewer.body.FindChildren("*", "Label", true, false).OfType<Label>().Any(label => label.Text == earlier.Display))
            throw new Exception("Playback or translated history was lost after switching language");
        if (stage is >= 2 and <= 5)
        {
            var code = languages[stage - 2];
            Choose(picker, code);
            CheckCard(all.First(n => Phrase.Unpack(n.Payload)?.Value == "log.play"));
            stage++;
            return;
        }
        if (stage == 6)
        {
            ViewerProbe.Snap("translated");
            Entry.Info($"LAB language playback pass {Expected} seat={seat} action={earlier.Number}");
            click("CloseViewer");
            stage++;
        }
    }
}
