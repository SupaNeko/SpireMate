using System;
using System.Linq;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using SpireHost.Driver;

namespace SpireMate;

internal sealed partial class Team
{
    private readonly CombatContext context = new();
    private readonly Decision decision = new();
    private int turn = -1;
    private const int PlayLimit = 55;
    private int plays;
    private CombatState? combat;
    private SmartClock smartClock = new();
    private static HostTurn? heldTurn;

    private static void ApplyHold(Team[] teams, HostTurn? hold)
    {
        heldTurn = hold;
        // A card played during the pause can change targets, costs, block,
        // powers and the best actor even when the hand looks identical.
        teams[0].joint?.ClearOffer();
        foreach (var seat in teams)
            seat.policy?.InvalidateCombatDecision();
    }

    private void Combat(ulong now)
    {
        // Team.Step still drains mandatory choices from effects in flight.
        if (heldTurn != null) return;
        if (Bot.PlayerCombatState is not { } pcs || !Bot.Creature.IsAlive)
        {
            endedTurn = null;
            if (timing == CombatTiming.Smart) Journal.ReportWait(this, SmartWait.None);
            return;
        }
        if (WaitingAfterEnd(pcs, now)) return;
        // Gate only voluntary actions. Required choices are answered in Step,
        // even if a human is mid-play and needs the bot to finish an effect.
        // Check on every decision so a human can undo while we are thinking.
        var cm = CombatManager.Instance;
        if (((timing != CombatTiming.Immediate || joint != null) && cm.IsPaused) ||
            (timing == CombatTiming.AfterHumans && HumanTurns.Read(Run, Manager, cm).Waiting))
        {
            policy?.InvalidateCombatDecision();
            nextThink = now + 80;
            return;
        }
        if (DiscardUnwanted(now, inCombat: true)) return;
        if (joint != null)
        {
            joint.Offer(this);
            nextThink = now + 70;
            return;
        }
        if (!PrepareSeat(cm, pcs)) return;
        if (timing == CombatTiming.Smart)
        {
            SmartWait wait = SmartWait.None;
            try
            {
                if (plays < PlayLimit) wait = SmartTiming.Read(cm, Manager, Bot, context, decision.Actions);
                if (wait == SmartWait.Human &&
                    !smartClock.Waiting(context.State, SmartClock.HumanPlays(cm, context.State), now))
                    wait = SmartWait.None;
            }
            catch (Exception e)
            {
                wait = SmartWait.None;
                // Optional timing must not strand this seat on a broken mod hook.
                Entry.Info($"Turn {turn} skipping smart timing ({e.GetType().Name})");
            }
            Journal.ReportWait(this, wait);
            if (wait != SmartWait.None)
            {
                policy?.InvalidateCombatDecision();
                nextThink = now + 160;
                return;
            }
        }
        int row = -1;
        if (plays < PlayLimit && policy != null && !policy.TryChoose(decision, turn, now, out row))
        {
            nextThink = now + 70;
            return;
        }
        if (plays < PlayLimit && policy?.LastTimedOut == true) ReportTimeout(DecisionKind.Combat);
        ExecuteSeat(pcs, row, now);
    }

    private bool PrepareSeat(CombatManager cm, PlayerCombatState pcs)
    {
        int slot = Run.GetPlayerSlotIndex(Bot);
        decision.Reset(DecisionKind.Combat, null, slot, context: context);
        if (CombatDecision.Enumerate(cm, Manager, Bot, context, decision) != NotReady.Ready) return false;
        if (turn != pcs.TurnNumber || context.State != combat)
        {
            turn = pcs.TurnNumber;
            combat = context.State;
            plays = 0;
        }
        FilterRejected(context, pcs, decision);
        decision.SealForTest(allowAbandon: false);
        return true;
    }

    // Both inference paths finish here with a fresh personal offer. In
    // particular the undo baseline must never include cards of other seats.
    private void ExecuteSeat(PlayerCombatState pcs, int row, ulong now)
    {
        if (heldTurn != null) return;
        LegalAction action;
        if (plays >= PlayLimit) action = decision.Actions.First(a => a.Verb == Verb.EndTurn);
        else if (row >= 0)
        {
            action = decision.Actions[row];
            Entry.Info($"SpireNet {action}");
        }
        else
        {
            int need = DefenseGap();
            action = decision.Actions.OrderByDescending(a => Score(a, need)).First();
        }
        if (action.Seat != Run.GetPlayerSlotIndex(Bot) || !Lobby.IsBot(Bot.NetId))
            throw new InvalidOperationException("Invalid decision seat");
        var target = action.Target.Object as Creature;
        nextThink = now + 480;
        switch (action.Verb)
        {
            case Verb.PlayCard:
                var card = action.Source.Card;
                if (card.Owner != Bot || !pcs.Hand.Cards.Contains(card)) return;
                if (!card.CanPlay())
                {
                    Reject(context.State, pcs, card, null, "card unavailable");
                    return;
                }
                if (!card.IsValidTarget(target))
                {
                    Reject(context.State, pcs, card, target, "invalid target");
                    return;
                }
                var play = new PlayCardAction(card, target);
                var before = ObservePlay(context.State, pcs);
                Submit(play);
                submitted = new(before, card, target, play);
                plays++;
                Entry.Info($"Turn {turn} play {card.Id.Entry} -> {target?.CombatId}");
                BattleNote(M("log.play", Title(card), Caption.Target(target)));
                break;
            case Verb.UsePotion:
                if (SelectablePotion(action.Source.Index) is not { } potion) return;
                Entry.Info($"Turn {turn} potion {potion.Id.Entry}");
                BattleNote(M("log.use", Title(potion), Caption.Target(target)));
                Submit(new UsePotionAction(potion, target ?? (potion.IsValidTarget(Bot.Creature) ? Bot.Creature : null), true));
                plays++;
                break;
            case Verb.DiscardPotion:
                if (SelectablePotion(action.Source.Index) is not { } bottle) return;
                BattleNote(M("log.discardPotion", Title(bottle)));
                Submit(new DiscardPotionGameAction(Bot, (uint)action.Source.Index, true));
                plays++;
                break;
            case Verb.EndTurn:
                EndVoluntarily(pcs, now);
                break;
            default:
                throw new InvalidOperationException($"Unsupported combat action {action.Verb}");
        }
    }

    private int DefenseGap()
    {
        var local = LocalContext.NetId;
        try
        {
            // The vanilla intent API computes modifiers for the current observer.
            LocalContext.NetId = Bot.NetId;
            int incoming = context.State.Enemies.Where(e => e.IsAlive && e.Monster != null)
                .Sum(e => e.Monster!.NextMove.Intents.OfType<AttackIntent>().Sum(a => a.GetTotalDamage(context.State.Allies, e)));
            return Math.Max(0, incoming - Bot.Creature.Block);
        }
        finally { LocalContext.NetId = local; }
    }

    internal static int Value(CardModel card, string key) =>
        card.DynamicVars.TryGetValue(key, out var variable) ? variable.IntValue : 0;

    private int Score(LegalAction a, int need)
    {
        if (a.Verb == Verb.EndTurn) return 0;
        if (a.Verb == Verb.UsePotion) return need >= Bot.Creature.CurrentHp ? 110 : -20;
        if (a.Verb != Verb.PlayCard) return -1000;
        var c = a.Source.Card;
        var target = a.Target.Object as Creature;
        int damage = Value(c, "Damage");
        int block = Value(c, "Block");
        int points = c.Type switch { CardType.Power => 56, CardType.Attack => 34, CardType.Skill => 25, _ => -5 };
        if (target?.Player is { } ally && ally != Bot)
            points += 30 + (int)(40f * (1 - (float)target.CurrentHp / target.MaxHp));
        if (c.Type == CardType.Attack)
        {
            points += Math.Min(30, damage);
            if (c.TargetType == TargetType.AllEnemies) points += context.State.Enemies.Count(e => e.IsAlive) * 10;
            if (target != null)
            {
                int hp = target.CurrentHp + target.Block;
                points += hp <= damage ? 120 : Math.Max(0, 25 - hp / 2);
            }
        }
        if (block > 0 && target?.Player == null)
            points += need > 0 ? Math.Min(block, need) * 8 + 12 : c.Type == CardType.Skill && c.Id.Entry.StartsWith("DEFEND") ? -50 : 0;
        if (c.Id.Entry is "BASH" or "NEUTRALIZE" or "BEAM_CELL") points += 21;
        if (c.Id.Entry == "BLOODLETTING" && Bot.PlayerCombatState!.Energy > 2) return -1;
        return points;
    }
}
