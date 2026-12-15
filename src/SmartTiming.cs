using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using SpireHost.Driver;

namespace SpireMate;

// Timing only. The result cannot identify a card, action row or target. Read
// the settled board before every voluntary decision, including after an undo.
internal static class SmartTiming
{
    // Relative priorities, not damage estimates or policy scores. Only effects
    // that can improve attacks this turn justify waiting for an unseen draw.
    internal const int Triple = 100, Double = 90, Repeat = 85, Doom = 80,
        Area = 75, Single = 60, Boost = 55, Energy = 50, Cards = 40, Guard = 20;

    internal static int Priority(CardModel card, bool impaled = false) => card.Id.Entry switch
    {
        "KNOCKDOWN" => card.CurrentUpgradeLevel > 0 ? Triple : Double,
        "FLANKING" => Double,
        "TAG_TEAM" => Repeat,
        "UNDERWORLD" => Doom,
        "HIGH_FIVE" or "METEOR_SHOWER" or "SHOCKWAVE" or "THUNDERCLAP" => Area,
        "BASH" or "BEAM_CELL" or "UPPERCUT" or "ASSASSINATE" or "BREAK" or "COMET" or
        "DOMINATE" or "EXPOSE" or "FALLING_STAR" or "FEAR" or "GAMMA_BLAST" or "KNOW_THY_PLACE" or
        "PUTREFY" or "SQUASH" or "TAUNT" or "TREMBLE" or "HOBBLING_SHOT" or "THE_EMPRESS" or "WAH_TOUCH" => Single,
        "NAIL" or "UPROOT" when impaled => Single,
        "BLAZE" or "COORDINATE" or "ENRAPTURE" or "CONCOCT" or "ONE_FOR_ALL" => Boost,
        "BELIEVE_IN_YOU" or "CONSTELLATION" or "ENERGY_SURGE" or "ENSEMBLE" or "IGNITION" => Energy,
        "TUTOR" or "HUDDLE_UP" or "BLADE_SYMPHONY" or "LARGESSE" or "SELF_DEPRECATE" or "THE_BALL" => Cards,
        "RALLY" or "LIFT" or "INTERCEPT" or "DEMONIC_SHIELD" or "FADE" or "HIBERNATE" or
        "BEACON_OF_HOPE" or "TANK" or "COVERING_FIRE" or "YOGA" => Guard,
        _ => 0
    };

    internal static SmartWait Read(CombatManager cm, RunManager rm, Player actor, CombatContext board,
        IReadOnlyList<LegalAction> actions)
    {
        // Use a single strict order for every AI on this snapshot. Only a
        // ready support provider can be ahead of us. Providers never wait for
        // a human, and the highest-ranked provider cannot wait for another AI.
        ulong first = 0;
        int best = 0;
        foreach (var seat in board.Seats)
        {
            ulong id = seat.Player.NetId;
            if (!Lobby.IsBot(id) || seat.State != NotReady.Ready ||
                (rm.RunLobby != null && !rm.RunLobby.PlayerIds.Contains(id))) continue;
            if (Journal.TimingFor(id) == CombatTiming.AfterHumans &&
                board.State.Players.Any(p => Pending(p, cm, rm))) continue;
            int weight = ReadySupport(board, seat);
            if (weight > best || (weight == best && id < first)) (best, first) = (weight, id);
        }
        if (best > 0) return first == actor.NetId ? SmartWait.None : SmartWait.Ally;

        // No other AI can block us here. Human information is limited to
        // participation, the permanent deck, finished plays and board effects.
        DamageWindow? window = null;
        foreach (var human in board.State.Players)
        {
            if (!Pending(human, cm, rm)) continue;
            foreach (var card in human.Deck.Cards)
            {
                if (Priority(card, impaled: true) < Boost) continue;
                window ??= DamageWindow.Read(board.State, actor, actions);
                if (!window.HasAttack) return SmartWait.None;
                if (!window.WorthWaitingFor(card) || AlreadyPlayed(cm, board.State, human, card)) continue;
                return SmartWait.Human;
            }
        }
        return SmartWait.None;
    }

    private static bool Pending(Player p, CombatManager cm, RunManager rm) =>
        HumanTurns.Participates(p, rm, cm) && !cm.IsPlayerReadyToEndTurn(p);

    private static bool AlreadyPlayed(CombatManager cm, CombatState state, Player human, CardModel deckCard)
    {
        // Follow this exact public deck copy. A generated card with the same
        // name, a replay or a duplicate in the deck must not consume it.
        foreach (var entry in cm.History.Entries)
            if (entry is CardPlayFinishedEntry play && play.HappenedThisTurn(state) &&
                play.CardPlay.Player == human && ReferenceEquals(play.CardPlay.Card.DeckVersion, deckCard))
                return true;
        return false;
    }

    private static int ReadySupport(CombatContext board, CombatSeatInfo seat)
    {
        // Called exclusively for AI seats. Use the engine's current cost,
        // hook and phase flags, then require a legal target for the card.
        var hand = seat.Player.PlayerCombatState!.Hand.Cards;
        int best = 0;
        for (int i = 0; i < hand.Count; i++)
        {
            if (!seat.HandPlayable[i]) continue;
            var card = hand[i];
            int weight = Priority(card, impaled: true);
            if (weight <= best) continue;
            if (card.TargetType is not (TargetType.AnyEnemy or TargetType.AnyAlly))
            {
                if (card.IsValidTarget(null)) best = weight;
                continue;
            }
            bool enemy = card.TargetType == TargetType.AnyEnemy;
            int end = enemy ? board.Creatures.Count : board.AllyCount;
            for (int j = enemy ? board.AllyCount : 0; j < end; j++)
            {
                var target = board.Creatures[j];
                if (board.Hittable[j] != 1 || !target.IsAlive || !card.IsValidTarget(target)) continue;
                if (!enemy && (!target.IsPlayer || target == seat.Player.Creature)) continue;
                if (card.Id.Entry is "NAIL" or "UPROOT" && !Impaled(target)) continue;
                best = weight;
                break;
            }
        }
        return best;
    }

    internal static bool Impaled(Creature enemy) =>
        enemy.Powers.Any(p => p.Id.Entry == "IMPALED_POWER" && p.Amount > 0);
}
