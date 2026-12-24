using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using static SpireMate.Caption;

namespace SpireMate;

// The usual pages stay read-only on every peer. Only the host can see an
// outstanding one-shot card offer. The viewer never sends game messages.
internal sealed partial class Inspector
{
    private static Inspector? instance;
    private readonly NRun owner;
    private readonly RunState run;
    private readonly Player[] bots;
    private readonly Control root;
    private readonly Button launcher;
    private readonly PanelContainer window;
    private readonly Button[] tabs = new Button[4];
    private readonly List<Button> seats = new();
    private readonly Label health, gold, cards, relics, status, timing;
    private readonly Label hint, access;
    private readonly Action updateLanguage;
    private readonly ScrollContainer scroll;
    private readonly VBoxContainer body;
    private int index;
    private int page;
    private int offset;
    private uint? playback;
    private string previous = "";
    private bool f8;
    private bool compact;
    private bool InChest => run.CurrentRoom is MegaCrit.Sts2.Core.Rooms.TreasureRoom;
    private bool repositioned;
    private bool dragging;
    private Vector2 grab;
    private Vector2 previousSize;
    private ulong refreshAt;

    internal static void Tick(ulong now)
    {
        var node = NRun.Instance;
        var state = RunManager.Instance?.DebugOnlyGetState();
        if (node == null || state == null || !node.IsInsideTree())
        {
            instance = null;
            return;
        }
        if (instance == null || instance.owner != node || instance.run != state)
        {
            var players = state.Players.Where(p => Lobby.IsBot(p.NetId)).ToArray();
            if (players.Length == 0) return;
            instance = new Inspector(node, state, players);
        }
        instance.Update(now);
    }

    private Inspector(NRun parent, RunState state, Player[] players)
    {
        owner = parent;
        run = state;
        bots = players;
        var layer = new CanvasLayer { Name = "SpireMateViewer", Layer = 63 }.Into(parent);
        root = new Control { Name = "ViewerRoot", MouseFilter = Control.MouseFilterEnum.Ignore }.Into(layer);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        launcher = Ui.Button("", Toggle, 17).Into(root);
        launcher.Name = "InspectAI";
        window = Ui.Panel(root, "101A24FC", "9D855B", 17, 14);
        window.Name = "MateWindow";
        window.Visible = false;
        window.MouseFilter = Control.MouseFilterEnum.Stop;
        var sheet = Ui.Column(window, 11);
        var header = Ui.Row(sheet, 10);
        header.MouseFilter = Control.MouseFilterEnum.Stop;
        header.MouseDefaultCursorShape = Control.CursorShape.Move;
        header.GuiInput += Drag;
        var title = Ui.Text(header, "", 25, Ui.Gold);
        status = Ui.Text(header, "", 16, Ui.Muted, true);
        status.Name = "MateModelStatus";
        access = Ui.Text(header, "", 16, Ui.Teal);
        var close = Ui.Button("×", Toggle, 21).Into(header);
        close.Name = "CloseViewer";
        var choose = Ui.Row(sheet, 6);
        for (int i = 0; i < bots.Length; i++)
        {
            int seat = i;
            var b = Ui.Button("", () => Switch(seat, page), 18).Into(choose);
            b.Name = "ViewSeat" + i;
            b.ClipText = true;
            b.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            seats.Add(b);
        }
        var values = Ui.Row(Ui.Panel(sheet, "152633", "263D4D", 14, 10), 6);
        health = Ui.Text(values, "", 18, Ui.Ember, true);
        health.SizeFlagsStretchRatio = 1.55f;
        gold = Ui.Text(values, "", 18, Ui.Gold, true);
        gold.SizeFlagsStretchRatio = 1.15f;
        cards = Ui.Text(values, "", 18, Ui.White, true);
        relics = Ui.Text(values, "", 18, Ui.White, true);
        timing = Ui.Text(sheet, "", 17, Ui.Teal, true);
        timing.Name = "MateTurnStatus";
        timing.HorizontalAlignment = HorizontalAlignment.Center;
        var tabRow = Ui.Row(sheet, 6);
        var titles = new[] { "view.status", "view.deck", "view.journey", "view.battle" };
        for (int i = 0; i < tabs.Length; i++)
        {
            int tab = i;
            var b = Ui.Button("", () => Switch(index, tab), 17).Into(tabRow);
            b.Name = "ViewerTab" + i;
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            tabs[i] = b;
        }
        helpSlot = Ui.Column(sheet, 0);
        helpSlot.Visible = false;
        scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Stop
        }.Into(sheet);
        body = Ui.Column(scroll, 7);
        body.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        body.Name = "InspectorContent";
        var footer = Ui.Row(sheet);
        footer.Alignment = BoxContainer.AlignmentMode.Center;
        hint = Ui.Text(footer, "", 15, Ui.Muted, true);
        updateLanguage = Ui.LanguagePicker(footer, "MateViewerLanguage", () =>
        {
            launcher.Text = Locale.T("view.open");
            launcher.TooltipText = Locale.T("view.openTip");
            header.TooltipText = Locale.T("view.drag");
            title.Text = Locale.T("view.title");
            access.Text = Locale.T("view.readOnly");
            close.TooltipText = Locale.T("view.close");
            hint.Text = Locale.T("view.hint");
            for (int i = 0; i < tabs.Length; i++) tabs[i].Text = Locale.T(titles[i]);
            // Keep the selected seat, page and playback position.
            Refresh();
        });
        Switch(0, 0);
        Resize();
    }

    private void Drag(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } click)
        {
            dragging = click.Pressed;
            grab = root.GetLocalMousePosition() - window.Position;
        }
        if (e is InputEventMouseMotion && dragging)
        {
            repositioned = true;
            window.Position = Within(root.GetLocalMousePosition() - grab);
        }
    }

    private Vector2 Within(Vector2 pos) =>
        pos.Clamp(Vector2.One * 6, (root.Size - window.Size - Vector2.One * 6).Max(Vector2.One * 6));

    private void Resize()
    {
        var space = root.Size;
        if (space.X <= 0 || space.Y <= 0) return;
        previousSize = space;
        launcher.Size = new Vector2(128, 44);
        launcher.Position = new Vector2(space.X - launcher.Size.X - 20, 108);
        // Four-person treasure offers extend further right than normal cards.
        compact = InChest;
        hint.Visible = !compact;
        var width = compact ? Math.Clamp(space.X * 0.24f, 415, 485) : 654;
        window.Size = new Vector2(Math.Min(space.X - 20, width), Math.Min(space.Y - 32, 740));
        var start = new Vector2(space.X - window.Size.X - 24, Math.Min(92, (space.Y - window.Size.Y) / 2));
        window.Position = Within(repositioned ? window.Position : start);
    }

    internal static void ReadKey()
    {
        if (instance is not { } viewer || !GodotObject.IsInstanceValid(viewer.root) || !viewer.root.IsInsideTree()) return;
        viewer.ReadPauseInput();
        bool pressed = Input.IsKeyPressed(Key.F8);
        if (pressed && !viewer.f8 && viewer.root.Visible) viewer.Toggle();
        viewer.f8 = pressed;
    }

    private void Toggle()
    {
        dragging = false;
        window.Visible = !window.Visible;
        launcher.Visible = !window.Visible;
        if (window.Visible)
        {
            Resize();
            previous = "";
            refreshAt = 0;
            if (offered != null) PreviewHelp(offered);
        }
        else preview = null;
    }

    private void Switch(int selected, int current)
    {
        preview = null;
        page = current;
        index = selected;
        playback = null;
        offset = 0;
        for (int i = 0; i < tabs.Length; i++) Ui.Style(tabs[i], page == i, 17);
        for (int i = 0; i < seats.Count; i++) Ui.Style(seats[i], index == i, 18);
        Refresh();
    }

    private void Refresh()
    {
        previous = "";
        refreshAt = 0;
        scroll.ScrollVertical = 0;
    }

    // Local vanilla flags take precedence. Only the host knows why Smart is
    // waiting, so it sends changes to that label without sharing any cards.
    private string TurnStatus(Player p)
    {
        var mode = Journal.TimingFor(p.NetId);
        string order = mode switch
        {
            CombatTiming.AfterHumans => Locale.T("timing.after"),
            CombatTiming.Smart => Locale.T("timing.smart"),
            _ => Locale.T("timing.now")
        };
        var cm = CombatManager.Instance;
        if (!cm.IsInProgress || p.PlayerCombatState == null) return order;
        string prefix = order + "   ·   ";
        if (!p.Creature.IsAlive) return prefix + Locale.T("turn.down");
        if (cm.IsOverOrEnding || cm.EndingPlayerTurnPhaseOne || cm.EndingPlayerTurnPhaseTwo)
            return prefix + Locale.T("turn.resolving");
        if (cm.DebugOnlyGetState()?.CurrentSide == CombatSide.Enemy) return prefix + Locale.T("turn.enemy");
        if (!cm.IsPartOfPlayerTurn(p)) return prefix + Locale.T("turn.extra");
        if (cm.IsPlayerReadyToEndTurn(p)) return prefix + Locale.T("turn.ended");
        if (cm.IsExecutingCardOrPotionEffect(p)) return prefix + Locale.T("turn.acting");
        if (Journal.PlayPaused) return prefix + Locale.T("pause.stopped");
        if (mode == CombatTiming.AfterHumans && HumanTurns.Read(run, RunManager.Instance, cm) is { Waiting: true } turns)
            return prefix + Locale.T("turn.waitEnd", turns.Ended, turns.Total);
        if (cm.IsPaused || !RunManager.Instance.ActionQueueSet.IsEmpty || RunManager.Instance.ActionExecutor.IsRunning)
            return prefix + Locale.T("turn.waitEffects");
        if (mode == CombatTiming.Smart)
        {
            if (Journal.WaitingFor(p.NetId) == SmartWait.Human)
                return prefix + Locale.T("turn.waitPlay");
            if (Journal.WaitingFor(p.NetId) == SmartWait.Ally) return prefix + Locale.T("turn.waitAI");
        }
        return prefix + Locale.T("turn.thinking");
    }

    private void Update(ulong now)
    {
        root.Visible = MegaCrit.Sts2.Core.Nodes.CommonUi.NModalContainer.Instance?.OpenModal == null;
        if (!root.Visible) return;
        updateLanguage();
        if (root.Size != previousSize || compact != InChest) { Resize(); Refresh(); }
        UpdateHelp();
        UpdatePause();
        UpdateAlert(now);
        if (!window.Visible || now < refreshAt) return;
        refreshAt = now + 240;
        var p = bots[index];
        var model = Journal.Model == RunModel.Universal ? "Universal" : Locale.T("model.classicStatus");
        var engine = Journal.Engine(p.NetId) switch
        {
            "SpireNet" => model,
            "Fallback" => model + Locale.T("model.rules"),
            "Retrying" => model + Locale.T("model.retrying"),
            "Restart" => model + Locale.T("model.restart"),
            _ => model + Locale.T("model.loading")
        };
        status.Text = Locale.T("view.floorModel", run.TotalFloor) + engine;
        status.TooltipText = status.Text;
        timing.Text = TurnStatus(p);
        for (int i = 0; i < seats.Count; i++)
        {
            string name = Journal.Name(bots[i].NetId);
            string description = name + " · " + Title(bots[i].Character);
            seats[i].Text = (Team.HelpFor(bots[i]) == null ? "" : "◆ ") +
                (compact && bots.Length > 1 ? name : description);
            seats[i].TooltipText = description;
        }
        health.Text = (compact ? Locale.T("view.hpShort") : Locale.T("view.hp")) + p.Creature.CurrentHp + (compact ? "/" : " / ") + p.Creature.MaxHp;
        string padding = compact ? " " : "  ";
        gold.Text = Locale.T("view.gold") + padding + p.Gold;
        cards.Text = Locale.T("view.cards") + padding + p.Deck.Cards.Count;
        relics.Text = Locale.T("view.relics") + padding + p.Relics.Count;
        var pcs = p.PlayerCombatState;
        string resources = "";
#if STS2_BETA
        if (page == 0 && pcs != null && p.Character.Id.Entry == "FOOL" && CombatManager.Instance.IsInProgress)
        {
            int notes = MegaCrit.Sts2.Core.Commands.MelodyCmd.MelodyCount(p);
            resources = Locale.T("view.fool", pcs.AvailableArrowCount, pcs._arrows.Count, notes);
        }
#endif
        if (preview != null)
        {
            if (previous != "help")
            {
                Ui.Empty(body);
                ShowCards(preview);
                previous = "help";
            }
            return;
        }
        string snapshot = page switch
        {
            0 => resources + "|" + string.Join(",", p.Relics.Select(r => r.Id.Entry)) + "|" +
                 string.Join(",", p.PotionSlots.Select(q => q?.Id.Entry)) + "|" +
                 (pcs == null ? "-" : $"{pcs.Energy}:{pcs.TurnNumber}:{p.Creature.Block}:" +
                    string.Join(",", pcs.Hand.Cards.Select(c => c.Id.Entry + c.CurrentUpgradeLevel))),
            1 => string.Join(",", p.Deck.Cards.Select(c => c.Id.Entry + "/" + c.CurrentUpgradeLevel)),
            _ => Journal.Revision.ToString()
        };
        if (previous == snapshot && body.GetChildCount() != 0) return;
        previous = snapshot;
        Ui.Empty(body);
        if (page == 0) Overview(p, resources);
        else if (page == 1) Deck(p);
        else History(p, page == 3);
    }
}
