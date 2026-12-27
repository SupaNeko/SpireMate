using System;
using System.IO;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;

namespace SpireMate;

// Start a second game process with just the previous preferences. Check the
// editor before it receives configuration input, and check the disk at launch.
internal static class PartyProbe
{
    private static string? Scenario => CommandLineHelper.GetValue("scenario");
    internal static bool Restore => Scenario is "partyRestore" or "partyFallback";
    private static bool checkedFirst;
    private static string? original;
    private static string? Contents() => File.Exists(VoteSettings.SettingsPath) ? File.ReadAllText(VoteSettings.SettingsPath) : null;

    internal static void Initial(NCharacterSelectScreen screen)
    {
        if (checkedFirst || Scenario is not ("partySave" or "partyEdit" or "partyOnline")) return;
        checkedFirst = true;
        original = Contents();
        var bots = screen.Lobby.Players.Where(p => Lobby.IsBot(p.id)).ToArray();
        if (Scenario == "partyOnline")
        {
            if (bots.Length != 0 || VoteSettings.Local.LastLocalParty == null)
                throw new Exception("Local party leaked into an online lobby or fixture missing");
        }
        else if (Scenario == "partyEdit")
        {
            if (bots.Length != 3 || Journal.Model != RunModel.Universal)
                throw new Exception("Missing the original three AI party");
            SettingsProbe.Click(screen, "RemoveAI3");
            var picker = SettingsProbe.Find<OptionButton>(screen, "MateModel");
            picker.Select(0);
            picker.EmitSignal(OptionButton.SignalName.ItemSelected, 0);
            for (int i = 1; i <= 2; ++i)
                TimingProbe.Select(SettingsProbe.Find<OptionButton>(screen, "MateTiming" + i), CombatTiming.Immediate);
        }
        else if (bots.Length != 1 || bots[0].character.Id.Entry != "IRONCLAD" ||
            Journal.Name(bots[0].id) != "SpireMate 1" || Journal.Model != RunModel.Classic ||
            Journal.TimingFor(bots[0].id) != CombatTiming.Immediate || VoteSettings.Local.LastLocalParty != null)
            throw new Exception("New user should start with one default bot");
        Entry.Info("LAB party initial " + Scenario);
    }

    internal static void CheckRestore(NCharacterSelectScreen screen, int target, string first, Func<int,string> name)
    {
        var seats = screen.Lobby.Players.Where(p => Lobby.IsBot(p.id)).OrderBy(p => p.slotId).ToArray();
        if (seats.Length != target || Journal.Model != TimingProbe.Model ||
            SettingsProbe.Find<OptionButton>(screen, "MateModel").Selected != (int)TimingProbe.Model)
            throw new Exception("Local model or party size did not restore");
        for (int i = 0; i < target; ++i)
        {
            var mate = seats[i];
            string expected = i == 0 ? first : i == 1 ? "IRONCLAD" : "DEFECT";
            var timing = TimingProbe.Mode(mate.id);
            var picker = SettingsProbe.Find<OptionButton>(screen, "MateClass" + (i + 1));
            if (mate.id != Lobby.BotId + (ulong)i || mate.character.Id.Entry != expected ||
                picker.GetItemText(picker.Selected) != Caption.Title(mate.character) ||
                Journal.Name(mate.id) != name(i) || SettingsProbe.Find<LineEdit>(screen, "MateName" + (i + 1)).Text != name(i) ||
                Journal.TimingFor(mate.id) != timing ||
                SettingsProbe.Find<OptionButton>(screen, "MateTiming" + (i + 1)).Selected != (int)timing)
                throw new Exception($"Local party slot {i + 1} did not restore");
            Entry.Info($"LAB seat {mate.id} name={Journal.Name(mate.id)} role={mate.character.Id.Entry} choices={picker.ItemCount}");
        }
        if (Scenario == "partyFallback" && VoteSettings.Local.LastLocalParty!.Seats[0].Character != "FOOL")
            throw new Exception("Viewing a beta party on stable rewrote its class");
        Entry.Info("LAB party prefilled before edits " + Scenario);
    }

    internal static void BeforeReady()
    {
        if (!checkedFirst) return;
        if (Contents() != original) throw new Exception("Changing the party wrote preferences before starting the run");
        Entry.Info("LAB party unchanged before start");
    }
}
