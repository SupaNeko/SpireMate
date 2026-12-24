using System;
using System.Linq;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;

namespace SpireMate;

internal static partial class LobbyUI
{
    private static StartRunLobby? editing;
    private static Action? commit;

    private static string ModelTitle(RunModel model) => model == RunModel.Universal
        ? Locale.T("model.universal") : Locale.T("model.classic");

    private static OptionButton ModelPicker(Control row, NCharacterSelectScreen screen, StartRunLobby lobby)
    {
        var picker = new OptionButton
        {
            Name = "MateModel", CustomMinimumSize = new(193, 42),
            TooltipText = Locale.T("model.help")
        }.Into(row);
        Ui.Style(picker, true, 18);
        picker.GetPopup().AddThemeFontOverride("font", Ui.Font);
        picker.GetPopup().AddThemeFontSizeOverride("font_size", 18);
        picker.AddItem(ModelTitle(RunModel.Classic));
        picker.AddItem(ModelTitle(RunModel.Universal));
        picker.Select((int)Journal.Model);
        picker.ItemSelected += index =>
        {
            if (screen.Lobby == lobby && index is 0 or 1) Journal.SetModel(lobby, (RunModel)index);
            picker.Select((int)Journal.Model);
        };
        return picker;
    }

    [HarmonyPatch(typeof(StartRunLobby), nameof(StartRunLobby.SetReady))]
    private static class BeforeReady
    {
        static void Prefix(StartRunLobby __instance, bool ready)
        {
            if (ready && editing == __instance) commit?.Invoke();
        }
    }

    private static void Build(NCharacterSelectScreen screen, StartRunLobby lobby, CharacterModel[] roles, Control bar)
    {
        bool local = lobby.NetService is NetHostGameService { NetHost: CouchHost };
        if (local && !Lobby.HasBot(lobby)) Lobby.Add(lobby, roles[0]);
        var box = Ui.Panel(bar, "101B26F7", "8B7855", 12, 9);
        var content = Ui.Column(box);
        var head = Ui.Row(content, 12);
        var count = Ui.Text(head, "", 19, Ui.White, true);
        count.CustomMinimumSize = new(215, 0);
        var preferences = Ui.Row(head, 12);
        var modelLabel = Ui.Text(preferences, Locale.T("model.title"), 18);
        var modelPicker = ModelPicker(preferences, screen, lobby);
        Action<bool> lockSettings = null!;
        var list = Ui.Column(content);
        bool open = local;
        bool locked = false;
        string roster = "";
        Button? add = null, fold = null;
        editing = lobby;
        commit = () =>
        {
            foreach (var row in list.GetChildren())
                if (row.FindChild("MateName*", true, false) is LineEdit input && input.HasFocus())
                    input.ReleaseFocus();
        };
        bar.TreeExiting += () => { if (editing == lobby) { editing = null; commit = null; } };

        void Refresh(bool rebuild = false)
        {
            if (screen.Lobby != lobby || lobby.Players.Count == 0 || !lobby.NetService.IsConnected) return;
            var bots = lobby.Players.Where(p => Lobby.IsBot(p.id)).OrderBy(p => p.slotId).ToArray();
            var key = string.Join(",", bots.Select(b => $"{b.id}/{b.character.Id.Entry}"));
            bool ready = !Lobby.CanEdit(lobby);
            int limit = Math.Min(lobby._maxPlayers, 4);
            bool full = lobby.Players.Count >= limit || bots.Length >= Lobby.Capacity;
            count.Text = Locale.T("lobby.count", bots.Length, lobby.Players.Count, limit);
            preferences.Visible = bots.Length > 0;
            modelPicker.Disabled = ready;
            if (modelPicker.Selected != (int)Journal.Model) modelPicker.Select((int)Journal.Model);
            lockSettings(ready);
            add!.Disabled = ready || full;
            add.Text = full ? Locale.T("lobby.full") : Locale.T("lobby.add");
            fold!.Visible = bots.Length > 0;
            if (ready && !locked) open = false;
            list.Visible = open && bots.Length > 0;
            fold.Text = list.Visible ? Locale.T("lobby.collapse") : ready ? Locale.T("lobby.view") : Locale.T("lobby.manage");
            if (!rebuild && key == roster && locked == ready) return;
            locked = ready;
            roster = key;
            Ui.Empty(list);
            foreach (var b in bots)
            {
                ulong id = b.id;
                int number = (int)(id - Lobby.BotId + 1);
                var row = Ui.Row(list, 9);
                row.Name = "MateRow" + number;
                Ui.Text(row, $"AI {number}", 17, Ui.Teal).CustomMinimumSize = new(51, 0);
                var name = new LineEdit
                {
                    Name = "MateName" + number, Text = Journal.Name(id), MaxLength = 16,
                    PlaceholderText = Locale.T("lobby.name"), Editable = !locked,
                    CustomMinimumSize = new(213, 42), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    TooltipText = Locale.T("lobby.nameHelp")
                }.Into(row);
                Ui.Type(name, 18);
                name.AddThemeStyleboxOverride("normal", Ui.Surface("0C1721", Ui.Edge));
                name.AddThemeStyleboxOverride("focus", Ui.Surface("12212D", Ui.Teal));
                void Apply()
                {
                    if (screen.Lobby != lobby || !lobby.Players.Any(p => p.id == id)) return;
                    Journal.Rename(lobby, id, name.Text);
                    name.Text = Journal.Name(id);
                }
                name.FocusEntered += () => name.SelectAll();
                name.FocusExited += Apply;
                name.TextSubmitted += _ => { Apply(); name.ReleaseFocus(); };
                var chooser = new OptionButton
                {
                    Name = "MateClass" + number, CustomMinimumSize = new(190, 42),
                    Disabled = locked || roles.Length < 2, TooltipText = Locale.T("lobby.character")
                }.Into(row);
                Ui.Style(chooser);
                chooser.GetPopup().AddThemeFontOverride("font", Ui.Font);
                chooser.GetPopup().AddThemeFontSizeOverride("font_size", 19);
                foreach (var model in roles) chooser.AddItem(Caption.Title(model));
                chooser.Select(Array.FindIndex(roles, c => c == b.character));
                chooser.ItemSelected += index =>
                {
                    if ((ulong)index >= (ulong)roles.Length || screen.Lobby != lobby) return;
                    Lobby.Change(lobby, roles[index], id);
                };
                var timing = new OptionButton
                {
                    Name = "MateTiming" + number, CustomMinimumSize = new(168, 42), Disabled = locked,
                    TooltipText = Locale.T("timing.help")
                }.Into(row);
                Ui.Style(timing, size: 18);
                timing.GetPopup().AddThemeFontOverride("font", Ui.Font);
                timing.GetPopup().AddThemeFontSizeOverride("font_size", 18);
                timing.AddItem(Locale.T("timing.now"));
                timing.AddItem(Locale.T("timing.after"));
                timing.AddItem(Locale.T("timing.smart"));
                timing.Select((int)Journal.TimingFor(id));
                timing.ItemSelected += index =>
                {
                    if (screen.Lobby != lobby) return;
                    if (index is 0 or 1 or 2) Journal.SetTiming(lobby, id, (CombatTiming)index);
                    timing.Select((int)Journal.TimingFor(id));
                };
                var remove = Ui.Button(Locale.T("lobby.remove"), () =>
                {
                    if (screen.Lobby != lobby) return;
                    Lobby.Remove(lobby, id);
                    Refresh(true);
                }, 18).Into(row);
                remove.Name = "RemoveAI" + number;
                remove.Disabled = locked || (local && bots.Length == 1);
                remove.AddThemeColorOverride("font_color", new Color(Ui.Ember));
                if (local && bots.Length == 1) remove.TooltipText = Locale.T("lobby.keepOne");
            }
        }

        add = Ui.Button("", () =>
        {
            if (screen.Lobby != lobby || !Lobby.CanEdit(lobby)) return;
            commit?.Invoke();
            var next = roles.FirstOrDefault(c => !lobby.Players.Any(p => p.character == c)) ?? roles[0];
            Lobby.Add(lobby, next);
            open = true;
            Refresh(true);
        }, 19, true).Into(head);
        add.Name = "ToggleAI";
        add.TooltipText = Locale.T("lobby.slotHelp");
        fold = Ui.Button("", () => { commit?.Invoke(); open = !open; Refresh(); }, 18).Into(head);
        fold.Name = "ManageAI";
        lockSettings = SettingsWindow.Launch(screen, preferences, () => screen.Lobby == lobby && Lobby.CanEdit(lobby), () =>
        {
            modelLabel.Text = Locale.T("model.title");
            modelPicker.TooltipText = Locale.T("model.help");
            modelPicker.SetItemText(0, ModelTitle(RunModel.Classic));
            modelPicker.SetItemText(1, ModelTitle(RunModel.Universal));
            add.TooltipText = Locale.T("lobby.slotHelp");
            Refresh(true);
        });
        Refresh(true);
        var timer = new Timer { WaitTime = 0.3, Autostart = true }.Into(bar);
        timer.Timeout += () => { if (bar.IsVisibleInTree()) Refresh(); };
    }
}
