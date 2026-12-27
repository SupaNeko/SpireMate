using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Models;
using SpireHost.Driver;

namespace SpireMate;

internal sealed partial class Team
{
    // A failed final validation doesn't enqueue anything. Without this guard
    // the same policy row can win forever without advancing the play counter.
    // Null target excludes this card instance for all targets on this board.
    private readonly record struct Refused(CardModel Card, Creature? Target)
    {
        internal bool Matches(CardModel card, object? target) =>
            ReferenceEquals(Card, card) && (Target == null || ReferenceEquals(Target, target));
    }
    private readonly List<Refused> rejected = new();
    private readonly record struct Position(CombatState State, int Turn, int Energy, int Stars, int Hand, int History);
    private Position rejectedAt;
    private readonly record struct Attempt(Position Before, CardModel Card, Creature? Target, PlayCardAction Action);
    private Attempt? submitted;

    private static Position ObservePlay(CombatState state, PlayerCombatState pcs) =>
        new(state, pcs.TurnNumber, pcs.Energy, pcs.Stars, pcs.Hand.Cards.Count, CombatManager.Instance.History.Entries.Count());

    private void Reject(CombatState state, PlayerCombatState pcs, CardModel card, Creature? target, string reason)
    {
        var position = ObservePlay(state, pcs);
        if (position != rejectedAt) rejected.Clear();
        rejectedAt = position;
        rejected.Add(new(card, target));
        Entry.Info($"Turn {pcs.TurnNumber} skipping rejected play AI={Bot.NetId} card={card.Id.Entry} target={target?.CombatId} reason={reason}");
        BattleNote(M("log.playRejected", Title(card)));
    }

    // A peer's observation is built independently, before its own filtering.
    // Read the provider's refusals without consuming its pending action or
    // mutating its hand. All participants must rank the same support plays.
    internal static bool RejectedSupport(CombatState state, CardModel card, Creature? target)
    {
        foreach (var provider in active)
        {
            if (provider.rejected.Count == 0 || provider.Bot != card.Owner) continue;
            if (provider.Bot.PlayerCombatState is not { } pcs || provider.rejectedAt != ObservePlay(state, pcs))
                return false;
            foreach (var refused in provider.rejected)
                if (refused.Matches(card, target)) return true;
            return false;
        }
        return false;
    }

    // Called on an idle, playable board before sealing the personal or
    // Universal offer. Never touch an in-flight selection or a human action.
    private void FilterRejected(CombatContext board, PlayerCombatState pcs, Decision choices)
    {
        if (submitted is { } prior)
        {
            submitted = null;
            if (prior.Action.CompletionTask.IsFaulted) _ = prior.Action.CompletionTask.Exception;
            // A valid zero-cost card can return to hand. Check the actual
            // play history, not the energy balance or a card ID.
            if (prior.Before.State == board.State && prior.Before.Turn == pcs.TurnNumber &&
                prior.Action.CompletionTask.IsCompleted && pcs.Hand.Cards.Contains(prior.Card) &&
                !CombatManager.Instance.History.Entries.Skip(prior.Before.History).OfType<CardPlayFinishedEntry>()
                    .Any(e => ReferenceEquals(e.CardPlay.Card, prior.Card)))
                Reject(board.State, pcs, prior.Card, prior.Target, "not executed");
        }
        if (rejected.Count == 0) return;
        if (ObservePlay(board.State, pcs) != rejectedAt)
        {
            rejected.Clear();
            rejectedAt = default;
            return;
        }
        int slot = Run.GetPlayerSlotIndex(Bot);
        foreach (var refused in rejected)
        {
            var card = refused.Card;
            choices.Actions.RemoveAll(a => a.Seat == slot && a.Verb == Verb.PlayCard &&
                refused.Matches(a.Source.Card, a.Target.Object));
            if (choices.Actions.Any(a => a.Seat == slot && a.Verb == Verb.PlayCard && ReferenceEquals(a.Source.Card, card))) continue;
            var flags = board.Seats[slot].HandPlayable;
            for (int i = 0; i < pcs.Hand.Cards.Count; i++)
                if (ReferenceEquals(pcs.Hand.Cards[i], card)) flags[i] = false;
        }
    }
}
