using System;
using System.Linq;
using System.Threading;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using SpireHost.Driver;

namespace SpireMate;

// Exercise the shipped game commands. Never fake the bot's choice message or
// advance the room manually. Every peer must resume the hook and the potion.
internal static class ChoiceProbe
{
    private static string? Scenario => CommandLineHelper.GetValue("scenario");
    internal static bool Combat => Scenario is "choiceAuto" or "choiceAssist" or "choiceRecover" or "unknownTemp";
    internal static bool Brain => Scenario is "brain" or "brainAuto" or "brainAssist";
    internal static bool Assist => Scenario is "choiceAssist" or "brainAssist" or "choiceRecover";
    private static ulong Donor => CommandLineHelper.GetValue("humans") == "1" ? 1UL : 1001UL;
    private static bool given;

    [HarmonyPatch(typeof(Player), "PopulateStartingInventory")]
    private static class Inventory
    {
        static void Postfix(Player __instance)
        {
            if (!Combat) return;
            if (Lobby.IsBot(__instance.NetId))
            {
                var toolbox = ModelDb.Relic<Toolbox>().ToMutable();
                toolbox.FloorAddedToDeck = 1;
                __instance.AddRelicInternal(toolbox, silent: true);
            }
            else if (__instance.NetId == Donor)
                __instance.AddPotionInternal(ModelDb.Potion<PowerPotion>().ToMutable());
        }
    }

    internal static bool Give(Player me, RunManager rm, CombatState state)
    {
        if (!Combat || given || me.NetId != Donor) return false;
        var potion = me.Potions.OfType<PowerPotion>().First();
        var target = state.Players.Single(p => p.NetId == Lobby.BotId);
        given = true;
        rm.ActionQueueSynchronizer.RequestEnqueue(new UsePotionAction(potion, target.Creature, true));
        return true;
    }

    // Select both vanilla branches deterministically so a model's preference
    // for one of them cannot hide the other. The AI handles the nested choices.
    [HarmonyPatch(typeof(Team), "ChooseEventOption")]
    private static class Branch
    {
        static bool Prefix(EventModel ev, ref int index, ref bool __result)
        {
            if (Scenario is not ("brain" or "brainAssist") || ev is not BrainLeech) return true;
            index = RunManager.Instance.DebugOnlyGetState()!.ActFloor - 1;
            __result = true;
            return false;
        }
    }

    // Make the real worker miss the first deadline. The stale worker tries to
    // return a conflicting answer, including after the host has intervened.
    private static int canceled;
    [HarmonyPatch(typeof(Policy), "Predict")]
    private static class Hang
    {
        static bool Prefix(Policy __instance, CancellationToken token, ref float[] __result)
        {
            if (!stall || __instance.kind != DecisionKind.CardSelect && !(stallRewards && __instance.kind == DecisionKind.CardReward))
                return true;
            if (recover && __instance.retry.Retries >= 1)
            {
                if (!token.WaitHandle.WaitOne(3600)) return true;
            }
            else token.WaitHandle.WaitOne();
            Interlocked.Increment(ref canceled);
            __result = [1000, 0, 0, 0, 0, 0, 0, 0];
            return false;
        }
    }

    private static volatile bool stall, stallRewards, recover;
    private static Team.CardHelp? last;
    private static Team.CardHelp? replaced;
    private static bool guestChecked, testedClose, clicked;

    internal static void Check()
    {
        stall = true;
        stallRewards = Brain;
        recover = Scenario == "choiceRecover";
        if (NRun.Instance is not { } root || Inspector.instance is not { } viewer || Lab.Finished) return;
        if (CommandLineHelper.GetValue("mate-lab")!.StartsWith("client", StringComparison.Ordinal))
        {
            if (!viewer.window.Visible) SettingsProbe.Click(root, "InspectAI");
            if (root.FindChild("MateCardHelp", true, false) != null || viewer.preview != null ||
                viewer.bots.Any(b => Team.HelpFor(b) != null) || viewer.access.Text != Locale.T("view.readOnly"))
                throw new Exception("Guest had a control for an AI choice");
            if (!guestChecked) Entry.Info("LAB help guest read-only");
            guestChecked = true;
            return;
        }
        if (last != null && Team.HelpFor(last.Player) != last)
        {
            if (last.Request(0)) throw new Exception("Reused an expired choice");
            Entry.Info($"LAB help expired id={last.Id} player={last.Player.NetId} clicked={clicked} canceled={canceled}");
            last = null;
            clicked = false;
        }
        if (replaced != null && Team.HelpFor(replaced.Player) != replaced)
        {
            if (replaced.Request(0)) throw new Exception("Reused a replaced offer");
            Entry.Info("LAB help invalidated changed offer");
            replaced = null;
        }
        if (viewer.offered is not { } offer || clicked) return;
        var pending = Team.Current(offer.Player.NetId)!.answers.Peek();
        if (Time.GetTicksMsec() < pending.Started + 5000 || offer.Request(-1) || offer.Request(offer.Actions.Count))
            throw new Exception("Premature or invalid intervention");
        if (!viewer.window.Visible)
        {
            if (viewer.launcher.Text != Locale.T("assist.open")) throw new Exception("Missing F8 hint");
            SettingsProbe.Click(root, "InspectAI");
            return;
        }
        if (viewer.preview == null)
        {
            SettingsProbe.Click(root, "MateCardHelp");
            return;
        }
        if (viewer.previous != "help" || viewer.helpButton == null || viewer.helpButton.Size.Y < 1) return;
        if (viewer.preview != offer || viewer.bots[viewer.index] != offer.Player ||
            !new Rect2(Vector2.Zero, root.GetViewportRect().Size).Encloses(viewer.window.GetGlobalRect()))
            throw new Exception("Wrong seat or clipped help panel");
        if (!testedClose)
        {
            testedClose = true;
            SettingsProbe.Click(root, "CloseViewer");
            if (offer.Requested.HasValue) throw new Exception("Closing F8 chose a card");
            return;
        }
        if (last == offer || replaced == offer) return;
        if (Brain && offer.Player.NetId == Lobby.BotId && pending.Prompt.Owner is MegaCrit.Sts2.Core.Rewards.CardReward reward)
        {
            if (VoteSettings.Local.AdjustedCards == 0)
            {
                // Change eligibility after a click and before the next decision.
                // The old ordinal must not select a different card or bypass a veto.
                SettingsProbe.Click(root, "MateHelpPick0");
                if (offer.Requested != 0) throw new Exception("Expected original click");
                replaced = offer;
                VoteSettings.Local.SetOffset(reward._cards[0].Card.Id.Entry, -100);
                VoteSettings.Local.SetOffset(reward._cards[^1].Card.Id.Entry, 100);
                return;
            }
            if (offer.Actions.Count != 1 || offer.Actions[0].Source.Index != reward._cards.Count - 1)
                throw new Exception("Manual choice bypassed reward preferences");
        }
        last = offer;
        bool optional = pending.Prompt.Selection?.CanSkip == true;
        bool skip = viewer.body.FindChild("MateHelpSkip", true, false) is Button;
        if (pending.Prompt.Selection != null && optional != skip)
            throw new Exception("Wrong skip availability");
        var picks = viewer.body.FindChildren("MateHelpPick*", "Button", true, false).OfType<Button>().ToArray();
        if (picks.Length == 0 || picks.Length + (skip ? 1 : 0) != offer.Actions.Count)
            throw new Exception("Wrong number of visible cards");
        Entry.Info($"LAB help UI player={offer.Player.NetId} id={offer.Id} source={offer.Source?.Id.Entry} cards={picks.Length} optional={skip} lang={Locale.Language}");
        if (recover) return;
        // Choose a real card for Toolbox. Test the optional skip on Power Potion.
        string control = optional ? "MateHelpSkip" : picks[^1].Name.ToString();
        SettingsProbe.Click(root, control);
        if (offer.Requested is not { } row || offer.Request(0) ||
            optional && offer.Actions[row].Verb != Verb.Skip ||
            !optional && offer.Actions[row].Source.Object is not CardModel)
            throw new Exception("Double submission or wrong host answer");
        clicked = true;
        Entry.Info($"LAB help clicked player={offer.Player.NetId} id={offer.Id} action={offer.Actions[row].Verb} index={offer.Actions[row].Source.Index}");
    }
}
