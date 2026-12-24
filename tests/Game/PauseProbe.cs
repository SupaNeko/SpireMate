using System;
using System.Linq;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace SpireMate;

// Exercise actual Godot hit testing inside the headless viewport. Never send
// desktop input or invoke the production pause handler from the test.
internal static class PauseProbe
{
    internal static bool Enabled => CommandLineHelper.GetValue("scenario") == "pause";
    private static int phase;
    private static ulong since;
    private static int sent;
    private static bool guestPaused;

    [HarmonyPatch(typeof(Team), nameof(Team.Submit))]
    private static class Observe
    {
        static void Prefix(GameAction action)
        {
            if (!Enabled || action is not (PlayCardAction or UsePotionAction or DiscardPotionGameAction
                or EndPlayerTurnAction or UndoEndPlayerTurnAction)) return;
            if (Journal.PlayPaused || Team.heldTurn != null) throw new Exception("New AI action during host hold");
            sent++;
            Entry.Info($"LAB pause AI action={action.GetType().Name} phase={phase} player={action.OwnerId}");
        }
    }

    internal static void Watch()
    {
        if (Inspector.instance is not { } view || RunManager.Instance?.NetService is not { } net) return;
        if (net is NetClientGameService)
        {
            if (view.pauseChoice != null || view.pauseHost != null || Team.Running)
                throw new Exception("Guest received host controls");
            if (Journal.PlayPaused && !guestPaused && view.pauseBubble?.IsVisibleInTree() == true)
            {
                if (view.pauseHint!.Text != Locale.T("pause.stopped")) throw new Exception("Incorrect guest label");
                guestPaused = true;
                Entry.Info("LAB pause guest status only");
            }
            if (guestPaused && !Journal.PlayPaused)
            {
                Entry.Info("LAB pause guest resumed");
                guestPaused = false;
            }
        }
        else if (phase == 7 && !Journal.PlayPaused)
        {
            if (Team.heldTurn != null) throw new Exception("Host hold was not released");
            Entry.Info("LAB pause automatic release");
            phase = 8;
        }
    }

    private static void Click(Control target)
    {
        var viewport = target.GetViewport();
        var position = target.GetGlobalTransformWithCanvas() * (target.Size / 2);
        viewport.PushInput(new InputEventMouseMotion { Position = position, GlobalPosition = position }, true);
        var hover = viewport.GuiGetHoveredControl();
        if (hover != target) throw new Exception($"Click at {position} reached {hover?.GetPath()} instead of {target.GetPath()}");
        foreach (bool pressed in new[] { true, false })
            viewport.PushInput(new InputEventMouseButton
            {
                GlobalPosition = position, Position = position, ButtonIndex = MouseButton.Left,
                ButtonMask = pressed ? MouseButtonMask.Left : 0, Pressed = pressed
            }, true);
    }

    internal static bool Act(Player me, RunManager rm, CombatState board, ulong now)
    {
        if (phase is 7 or 8 || rm.NetService is NetClientGameService) return false;
        if (Inspector.instance is not { } v || v.pauseAnchor == null || !v.CanOpenPause()) return true;
        if (phase is 0 or 3 or 5)
        {
            if (phase != 0 && now < since + 750) return true;
            if (phase == 5 && sent == 0 && now < since + 2500) return true;
            var self = NCombatRoom.Instance!.GetCreatureNode(me.Creature)!.Hitbox;
            if (self != v.pauseAnchor) throw new Exception("Wrong actor for host control");
            Click(self);
            if (v.pauseMenu == null) throw new Exception("Own character did not open a bubble");
            phase++;
            return true;
        }
        if (phase is 1 or 4 or 6)
        {
            bool stop = phase != 4;
            if (v.pauseChoice is not { } button || !button.IsVisibleInTree() ||
                button.Text != Locale.T(stop ? "pause.stop" : "pause.start") ||
                !new Rect2(Vector2.Zero, v.root.Size).Encloses(v.pauseBubble!.GetGlobalRect()))
                throw new Exception("Missing or clipped pause action");
            Click(button);
            if (Journal.PlayPaused != stop || (Team.heldTurn != null) != stop || v.pauseMenu != null)
                throw new Exception("Toggle did not change host state");
            Entry.Info($"LAB pause clicked stop={stop} lang={Locale.Language} phase={phase}");
            since = now;
            if (phase == 6) phase = 9;
            else phase++;
            return true;
        }
        if (now < since + 900) return true;
        if (!Journal.PlayPaused) throw new Exception("AI resumed before host input");
        if (phase == 2)
        {
            var enemy = board.Enemies.First(e => e.IsHittable);
            var card = me.PlayerCombatState!.Hand.Cards.First(c => c.CanPlay() && (c.IsValidTarget(enemy) || c.IsValidTarget(null)));
            Entry.Info($"LAB pause human played {card.Id.Entry}");
            rm.ActionQueueSynchronizer.RequestEnqueue(new PlayCardAction(card, card.IsValidTarget(null) ? null : enemy));
            phase = 3;
            since = now;
            return true;
        }
        Entry.Info("LAB pause host ending");
        phase = 7;
        rm.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(me, me.PlayerCombatState!.TurnNumber));
        return true;
    }
}
