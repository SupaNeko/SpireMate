using System;
using System.IO;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace SpireMate;

// Exercise the actual controls, the active game's card pools and the sandboxed settings file.
internal static class SettingsProbe
{
    private static string? Scenario => CommandLineHelper.GetValue("scenario");
    private static int stage;
    private static string? edited;

    internal static T Find<T>(Node root, string name) where T : Node =>
        (T)(root.FindChild(name, true, false) ?? throw new Exception("No settings control " + name));

    internal static void Visible(Control ui)
    {
        if (!ui.IsVisibleInTree() || ui.Size.X < 1 || ui.Size.Y < 1 ||
            !new Rect2(Vector2.Zero, ui.GetViewportRect().Size).Encloses(ui.GetGlobalRect()))
            throw new Exception($"Offscreen {ui.Name} {ui.GetGlobalRect()} in {ui.GetViewportRect()}");
    }

    internal static void Click(Node root, string name)
    {
        var button = Find<Button>(root, name);
        if (!button.IsVisibleInTree() || button.Disabled) throw new Exception("Disabled settings button " + name);
        button.EmitSignal(BaseButton.SignalName.Pressed);
    }

    internal static void Select(Node root, string name, int index)
    {
        var picker = Find<OptionButton>(root, name);
        if (!picker.IsVisibleInTree() || picker.Disabled || index >= picker.ItemCount)
            throw new Exception("Unavailable settings picker " + name);
        picker.Select(index);
        picker.EmitSignal(OptionButton.SignalName.ItemSelected, index);
    }

    internal static bool Reveal(Node root)
    {
        if (root.FindChild("MateSettingsOverlay", true, false) is Control { Visible: true }) return false;
        var button = Find<Button>(root, "MateSettings");
        if (button.IsVisibleInTree() && !button.Disabled) Click(root, "MateSettings");
        return true;
    }

    internal static VoteSettings Saved()
    {
        string path = VoteSettings.SettingsPath;
        if (!path.StartsWith(System.Environment.GetEnvironmentVariable("APPDATA")! + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)) throw new Exception("Test must not write to a live profile");
        return new VoteSettings(path);
    }

    internal static bool Main(Node root)
    {
        if (Scenario is "remember" or "reopen") return Persistence(root);
        if (Scenario is not ("weights" or "settings")) return false;
        if (stage == 7)
        {
            if (Find<Control>(root, "MateSettingsPanel").IsVisibleInTree()) throw new Exception("Escape did not close settings");
            Entry.Info("LAB settings menu pass");
            stage++;
            return false;
        }
        if (stage > 7) return false;
        if (!root.IsInsideTree() || Find<Button>(root, "MateSettings").Size.X <= 0) return true;
        if (Reveal(root)) return true;
        var panel = Find<Control>(root, "MateSettingsPanel");
        Visible(panel);
        switch (stage)
        {
            case 0:
                Visible(Find<Control>(root, "MateSettings"));
                Visible(Find<Control>(panel, "MateMenuLanguage"));
                Visible(Find<Control>(panel, "MateContestRelics"));
                Visible(Find<Control>(panel, "MateUnknownCards"));
                if (Find<OptionButton>(panel, "MateUnknownCards").Selected != 0) throw new Exception("Default is manual");
                Select(panel, "MateUnknownCards", 1);
                if (!Saved().HostPicksUnknown) throw new Exception("Manual unknown card preference lost");
                Select(panel, "MateUnknownCards", 0);
                if (Saved().HostPicksUnknown) throw new Exception("Cannot disable manual unknown card picks");
                if (Find<OptionButton>(panel, "MateContestRelics").Selected != 0) throw new Exception("relief enabled by default");
                Select(panel, "MateRouteMode", 1);
                Select(panel, "MateSharedEventMode", 1);
                Select(panel, "MateContestRelics", 1);
                var config = Saved();
                if (config.ContestRelics || config.SharedEventMode != VoteMode.FollowHost ||
                    config.RouteMode != VoteMode.Independent) throw new Exception("Failed to save general preferences");
                Entry.Info("LAB settings general " + panel.GetGlobalRect());
                Click(panel, "MateSettingsCards");
                break;
            case 1:
                var group = Find<OptionButton>(panel, "MateCardGroup");
                Visible(group);
                Visible(Find<Control>(panel, "MateCardNext"));
                var bottom = Find<Control>(panel, "MateCardNext");
                var first = (Control)Find<Control>(panel, "MateCardRows").GetChild(0);
                Entry.Info($"LAB card layout panel={panel.GetGlobalRect()} footer={bottom.GetGlobalRect()} " +
                    $"first={first.GetGlobalRect()} controls=" + string.Join(" ", first.GetChildren().OfType<Control>()
                        .Select(c => $"{c.Name} {c.Size.X}/{c.GetCombinedMinimumSize().X}")));
                if (bottom.GetGlobalRect().End.Y > panel.GetGlobalRect().End.Y ||
                    first.GetGlobalRect().End.X > panel.GetGlobalRect().End.X) throw new Exception("Settings clipped");
                if (group.ItemCount != 4 + ModelDb.AllCharacters.Count()) throw new Exception("Incomplete character groups");
                int n = 0;
                foreach (var role in ModelDb.AllCharacters)
                {
                    Select(panel, "MateCardGroup", 4 + n++);
                    if (group.Text != Caption.Title(role) || Find<Control>(panel, "MateCardRows").GetChildCount() < 2)
                        throw new Exception("Empty card pool " + role.Id.Entry);
                }
                Select(panel, "MateCardGroup", 3);
                if (Find<Control>(panel, "MateCardRows").GetChildCount() < 2) throw new Exception("No shared cards");
                Select(panel, "MateCardGroup", 2);
                var item = (Control)Find<Control>(panel, "MateCardRows").GetChild(0);
                edited = item.Name.ToString()["MateCard_".Length..];
                var sample = ModelDb.AllCards.First(c => c.Id.Entry == edited);
                if (sample.MultiplayerConstraint.ToString() != "MultiplayerOnly") throw new Exception("Wrong multiplayer filter");
                Click(item, "MateForce");
                if (Saved().Offset(edited) != 100) throw new Exception("Force failed");
                Click(item, "MateVeto");
                if (Saved().Offset(edited) != -100) throw new Exception("Veto failed");
                Find<HSlider>(item, "MateWeight").Value = 45;
                if (Saved().Offset(edited) != 45) throw new Exception("Slider failed");
                Select(panel, "MateCardGroup", 1);
                if (Find<Control>(panel, "MateCardRows").GetChildCount() != 1) throw new Exception("Edited filter failed");
                Entry.Info($"LAB settings cards groups={group.ItemCount} multi={edited} bounds={panel.GetGlobalRect()}");
                break;
            case 2:
                var line = Find<Control>(panel, "MateCard_" + edited);
                foreach (var ctl in line.GetChildren().OfType<Control>()) Visible(ctl);
                var value = Find<LineEdit>(line, "MateOffset");
                value.GrabFocus();
                value.Text = "-64";
                value.EmitSignal(LineEdit.SignalName.TextSubmitted, value.Text);
                if (Saved().Offset(edited!) != -64) throw new Exception("Direct value failed");
                Click(line, "MateReset");
                if (Saved().AdjustedCards != 0) throw new Exception("Reset failed");
                Select(panel, "MateCardGroup", 0);
                Click(panel, "MateCardNext");
                Click(panel, "MateCardPrev");
                var search = Find<LineEdit>(panel, "MateCardSearch");
                search.Text = edited!.ToLowerInvariant();
                search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text);
                Click(Find<Control>(panel, "MateCard_" + edited), "MateForce");
                Click(panel, "MateSettingsClose");
                if (panel.IsVisibleInTree()) throw new Exception("Settings did not close");
                break;
            case 3:
                Click(panel, "MateSettingsCards");
                break;
            case 4:
                if (Find<LineEdit>(panel, "MateOffset").Text != "+100" || Saved().Offset(edited!) != 100)
                    throw new Exception("Reopening dropped offset");
                Click(panel, "MateResetAll");
                if (Saved().AdjustedCards != 1) throw new Exception("No reset confirmation");
                Click(panel, "MateResetAll");
                if (Saved().AdjustedCards != 0) throw new Exception("Reset all failed");
                var empty = Find<LineEdit>(panel, "MateCardSearch");
                empty.Text = "not_a_real_card";
                empty.EmitSignal(LineEdit.SignalName.TextChanged, empty.Text);
                if (panel.FindChild("MateWeight", true, false) != null) throw new Exception("Empty results retain slider");
                Click(panel, "MateSettingsGeneral");
                break;
            case 5:
                Select(panel, "MateRouteMode", 0);
                Select(panel, "MateSharedEventMode", 0);
                Select(panel, "MateContestRelics", 0);
                Click(panel, "MateSettingsClose");
                break;
            case 6:
                if (!Saved().ContestRelics || Saved().SharedEventOverride != null || Saved().RouteMode != VoteMode.FollowHost)
                    throw new Exception("Preferences did not reset");
                var viewport = root.GetViewport();
                viewport.PushInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
                viewport.PushInput(new InputEventKey { Keycode = Key.Escape, Pressed = false });
                break;
        }
        stage++;
        return true;
    }

    // Two clean profiles share just the settings file, never the run save.
    private static bool Persistence(Node root)
    {
        if (stage == 2) return false;
        if (Reveal(root)) return true;
        bool first = Scenario == "remember";
        var panel = Find<Control>(root, "MateSettingsPanel");
        if (stage == 0)
        {
            if (first)
            {
                Select(panel, "MateContestRelics", 1);
                Select(panel, "MateSharedEventMode", 2);
            }
            if (Find<OptionButton>(panel, "MateContestRelics").Selected != 1 ||
                Find<OptionButton>(panel, "MateSharedEventMode").Selected != 2)
                throw new Exception("Wrong preferences on launching a new game");
            Click(panel, "MateSettingsCards");
            stage++;
            return true;
        }
        if (first)
        {
            foreach (var id in new[] { "IRONCLAD", "FOOL" })
            {
                int index = Array.FindIndex(ModelDb.AllCharacters.ToArray(), c => c.Id.Entry == id);
                if (index < 0) throw new Exception("Use beta to seed the cross-build test");
                Select(panel, "MateCardGroup", index + 4);
                var row = (Control)Find<Control>(panel, "MateCardRows").GetChild(0);
                Click(row, id == "IRONCLAD" ? "MateForce" : "MateVeto");
            }
        }
        Select(panel, "MateCardGroup", 1);
        var list = Find<Control>(panel, "MateCardRows");
        int count = ModelDb.AllCharacters.Any(c => c.Id.Entry == "FOOL") ? 2 : 1;
        if (list.GetChildCount() != count || Saved().AdjustedCards != 2 ||
            !list.FindChildren("MateOffset", "LineEdit", true, false).OfType<LineEdit>().Any(b => b.Text == "+100"))
            throw new Exception("Card preferences were lost across branches");
        Click(panel, "MateSettingsGeneral");
        Select(panel, "MateRouteMode", 0);
        if (Saved().AdjustedCards != 2) throw new Exception("Editing a different setting dropped a card");
        Click(panel, "MateSettingsClose");
        Entry.Info($"LAB preferences across runs shown={count} saved=2");
        stage++;
        return true;
    }

    internal static bool LobbyReady(Node root)
    {
        if (PotionProbe.Enabled) return PotionProbe.Configure(root);
        if (!EventProbe.Enabled && !ViewerProbe.Recording && !TimeoutProbe.Enabled && !TimeoutProbe.Rooms &&
            Scenario is not ("courtesy" or "yield"))
            return true;
        if (Reveal(root)) return false;
        var panel = Find<Control>(root, "MateSettingsPanel");
        Visible(panel);
        if (EventProbe.Enabled || TimeoutProbe.Rooms) Select(panel, "MateRouteMode", 1);
        if (ViewerProbe.Recording || TimeoutProbe.Enabled) Select(panel, "MateSharedEventMode", 2);
        if (Scenario is "courtesy" or "yield")
        {
            Select(panel, "MateContestRelics", 1);
            if (Saved().ContestRelics) throw new Exception("Contest preference not saved");
        }
        Click(panel, "MateSettingsClose");
        return true;
    }
}
