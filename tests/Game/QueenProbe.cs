using System;
using System.Linq;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Afflictions;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Runs;
using SpireHost.Driver;
using SpireHost.Driver.Combat;

namespace SpireMate;

// Real Queen encounter. Observe the game's per-player restriction and leave
// all plays, energy costs, enemy moves and end-turn decisions to the game/mod.
internal static class QueenProbe
{
    private static string? Scenario => CommandLineHelper.GetValue("scenario");
    internal static bool Support => Scenario is "queenSupport" or "queenSupportReject";
    internal static bool Enabled => Support || Scenario is "queen" or "queenLocked" or "queenReject";
    // Only three zero-cost cards. After the Queen's opening move all three
    // are Bound, and the AI must finish even with energy and two cards left.
    [HarmonyPatch(typeof(Player), "PopulateStartingDeck")]
    static class SmallDeck
    {
        static bool Prefix(Player __instance)
        {
            if (!Enabled || Scenario == "queen" || !Lobby.IsBot(__instance.NetId)) return true;
            for (int i = 0; i < 3; ++i)
            {
                // Beam Cell has the same zero cost but also qualifies as a
                // support play for a teammate waiting on Vulnerable.
                CardModel card = Support ? ModelDb.Card<BeamCell>().ToMutable() : ModelDb.Card<Neutralize>().ToMutable();
                card.FloorAddedToDeck = 1;
                __instance.Deck.AddInternal(card, -1);
            }
            return false;
        }
    }

    // Fault injection, separate from the unmodified Queen scenarios. Simulate
    // a play veto discovered only at submission, after a valid model offer.
    private static bool submitting;
    [HarmonyPatch(typeof(CardModel), nameof(CardModel.CanPlay), new Type[] { })]
    static class LateVeto
    {
        static void Postfix(CardModel __instance, ref bool __result)
        {
            if (!submitting || !__result || __instance.Affliction is not Bound || !Lobby.IsBot(__instance.Owner.NetId)) return;
            __result = false;
            Entry.Info($"LAB queen late veto card={__instance.Id.Entry} seat={__instance.Owner.NetId}");
        }
    }
    internal static bool Done => CombatManager.Instance.DebugOnlyGetState() is { RoundNumber: >= 4 };
    private static ulong reached;

    internal static bool Settled(ulong now)
    {
        if (CombatReadiness.Engine(CombatManager.Instance, RunManager.Instance, out var board) != NotReady.Ready ||
            board == null) return false;
        if (reached == 0) reached = now;
        if (now < reached + 850) return false;
        Entry.Info($"LAB queen advanced round={board.RoundNumber} floor=1");
        return true;
    }

    [HarmonyPatch(typeof(Team), "ExecuteSeat")]
    static class Pick
    {
        static void Prefix(Team __instance, PlayerCombatState pcs, int row)
        {
            if (!Enabled) return;
            var actions = __instance.decision.Actions;
            var cards = pcs.Hand.Cards;
            var picked = row >= 0 ? actions[row].Verb.ToString() : "fallback";
            var bound = cards.Where(c => c.Affliction is Bound).ToArray();
            var locked = bound.Where(c => !c.CanPlay(out _, out var preventer) && preventer is ChainsOfBindingPower).ToArray();
            var bad = actions.Count(a => a.Verb == Verb.PlayCard && !a.Source.Card.CanPlay());
            Entry.Info($"LAB queen seat={__instance.Bot.NetId} turn={pcs.TurnNumber} energy={pcs.Energy} bound={bound.Length} blocked={locked.Length} bad={bad} pick={picked}");
            submitting = Scenario is ("queenReject" or "queenSupportReject") && pcs.TurnNumber == 2;
        }
        static void Postfix() => submitting = false;
    }

    [HarmonyPatch(typeof(Team), nameof(Team.Submit))]
    static class Sent
    {
        static void Prefix(Team __instance, GameAction action)
        {
            if (!Enabled || action is not (PlayCardAction or EndPlayerTurnAction)) return;
            Entry.Info($"LAB queen sent seat={__instance.Bot.NetId} turn={__instance.Bot.PlayerCombatState?.TurnNumber} action={action.GetType().Name}");
        }
    }
}
