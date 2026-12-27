using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Models;
using SpireHost.Driver;
using SpireHost.Driver.Combat;

namespace SpireMate;

internal sealed partial class Team
{
    private static bool RejectPotion(PotionModel potion) => Preferences.PotionFor(potion.Id.Entry) == PotionRule.Reject;

    // Keep and Reject both withhold voluntary use/discard from the policy.
    // Human rows are still present in Universal observations.
    internal static bool CanChoosePotion(Player player, PotionModel potion) =>
        !Lobby.IsBot(player.NetId) || Preferences.PotionFor(potion.Id.Entry) == PotionRule.Auto;

    // Policy actions refer to a slot, not a bottle. Recheck its current
    // occupant before submitting either voluntary use or voluntary discard.
    private PotionModel? SelectablePotion(int slot) =>
        (uint)slot < (uint)Bot.PotionSlots.Count && Bot.CanUseOrRemovePotions &&
        Bot.PotionSlots[slot] is { IsQueued: false } potion && potion.Owner == Bot && CanChoosePotion(Bot, potion)
            ? potion : null;

    private sealed record Drop(PotionModel Potion, Task Completion, bool InCombat);
    private Drop? dropping;
    private readonly HashSet<PotionModel> failedDrops = new(ReferenceEqualityComparer.Instance);
    private int dropTurn = -1;

    // Transfers, starting inventory, relics and mandatory rewards can put
    // bottles straight in the belt. Never edit it locally or discard from
    // inside the procurement hook. Use an idle slot on the ordered queue.
    private bool DiscardUnwanted(ulong now, bool inCombat)
    {
        if (dropping is { } sent)
        {
            if (!sent.Completion.IsCompleted && !Manager.ActionQueueSet.IsEmpty) return true;
            dropping = null;
            if (sent.Completion.IsFaulted) _ = sent.Completion.Exception;
            bool removed = !Bot.PotionSlots.Any(p => ReferenceEquals(p, sent.Potion));
            if (!removed) failedDrops.Add(sent.Potion);
            var note = M(removed ? "log.autoDiscard" : "log.discardFailed", Title(sent.Potion));
            if (sent.InCombat) BattleNote(note); else Note(note);
        }
        if (Preferences.AdjustedPotions == 0 || !Bot.CanUseOrRemovePotions) return false;

        // Do not spin on a canceled action. A later turn can try again,
        // and a new bottle in the same slot always has its own identity.
        int phase = inCombat ? Bot.PlayerCombatState!.TurnNumber : 0;
        if (phase != dropTurn)
        {
            dropTurn = phase;
            failedDrops.Clear();
        }
        for (int i = 0; i < Bot.PotionSlots.Count; i++)
        {
            if (Bot.PotionSlots[i] is not { IsQueued: false } potion || potion.Owner != Bot ||
                !RejectPotion(potion) || failedDrops.Contains(potion)) continue;
            if (inCombat)
            {
                var cm = CombatManager.Instance;
                if (cm.IsPaused) return true;
                if (CombatReadiness.Engine(cm, Manager, out _) != NotReady.Ready ||
                    CombatReadiness.Seat(cm, Manager, Bot, false) != NotReady.Ready) return false;
            }
            else if (Manager.ActionQueueSynchronizer.CombatState != ActionSynchronizerCombatState.NotInCombat ||
                     Manager.ActionExecutor.IsPaused || Manager.ActionExecutor.IsRunning ||
                     Manager.ActionExecutor.CurrentlyRunningAction != null || !Manager.ActionQueueSet.IsEmpty)
                return false;

            policy?.InvalidateCombatDecision();
            joint?.ClearOffer();
            var action = new DiscardPotionGameAction(Bot, (uint)i, inCombat);
            try { Submit(action); }
            catch (Exception e)
            {
                failedDrops.Add(potion);
                Entry.Info($"Could not discard {potion.Id.Entry} ({e.GetType().Name})");
                var note = M("log.discardFailed", Title(potion));
                if (inCombat) BattleNote(note); else Note(note);
                return false;
            }
            dropping = new(potion, action.CompletionTask, inCombat);
            nextThink = now + 100;
            return true;
        }
        return false;
    }
}
