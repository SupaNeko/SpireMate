using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Rewards;
using SpireHost.Driver;

namespace SpireMate;

internal sealed partial class Team
{
    private int Seat => Run.GetPlayerSlotIndex(Bot);
    private bool InferencePending(DecisionKind kind) => policy?.Pending(kind) == true;
    private bool InferenceTimedOut => policy?.LastTimedOut == true;

    private void ReportTimeout(DecisionKind kind)
    {
        bool battle = MegaCrit.Sts2.Core.Combat.CombatManager.Instance.IsInProgress;
        var where = kind switch
        {
            DecisionKind.Event => M("timeout.event"),
            DecisionKind.Map => M("timeout.map"),
            DecisionKind.Treasure => M("timeout.treasure"),
            DecisionKind.Shop => M("timeout.shop"),
            DecisionKind.Rest => M("timeout.rest"),
            DecisionKind.CardReward => M("timeout.reward"),
            DecisionKind.CardSelect => M("timeout.cards"),
            _ => M("timeout.combat")
        };
        var name = Journal.Name(Bot.NetId);
        var text = M(kind == DecisionKind.Event ? "timeout.follow" : "timeout.rules",
            name, Title(Bot.Character), where, InferenceRetry.Limit);
        Entry.Info($"Inference timeout player={Bot.NetId} role={Bot.Character.Id.Entry} kind={kind} retries={InferenceRetry.Limit}");
        Journal.Timeout(this, battle, text, battle ? Bot.PlayerCombatState?.TurnNumber ?? Math.Max(1, turn) : 0);
    }

    // Return false while the worker is evaluating an observation. The caller reconstructs
    // the choices each tick, so inference never owns a game object or blocks the main thread.
    private bool Query(Decision d, out LegalAction? selected)
    {
        selected = null;
        FilterRewardCards(d);
        if (d.Kind is (DecisionKind.CardReward or DecisionKind.CardSelect) && TryHostPick(d, out selected))
            return selected.HasValue; // A required host choice must never fall through to scoring or rules.
        if (policy == null || d.Actions.Count == 0) return true;
        d.SealForTest(allowAbandon: false);
        var now = Godot.Time.GetTicksMsec();
        if (!policy.TryChoose(d, -1, now, out int row))
        {
            nextThink = now + 75;
            return false;
        }
        if (policy.LastTimedOut) ReportTimeout(d.Kind);
        if (row >= 0 && d.Actions[row].Seat == Seat)
        {
            selected = d.Actions[row];
            Entry.Info($"SpireNet {d.Kind} {selected}");
        }
        return true;
    }

    // Capture once, rather than calling a relic's option generation hook a second time.
    private readonly Dictionary<CardReward, IReadOnlyList<CardRewardAlternative>> extra = new();

    [HarmonyPatch(typeof(CardRewardAlternative), nameof(CardRewardAlternative.Generate))]
    private static class RewardOptions
    {
        static void Postfix(CardReward cardReward, IReadOnlyList<CardRewardAlternative> __result)
        {
            if (Current(cardReward.Player.NetId) is { } t) t.extra[cardReward] = __result;
        }
    }

    private bool Offer(CardReward reward, out int? index)
    {
        index = null;
        var cards = reward._cards;
        if (cards.Count == 0) return true;
        var shown = extra.GetValueOrDefault(reward) ?? Array.Empty<CardRewardAlternative>();
        var ctx = new CardRewardContext { Reward = reward, Options = cards, Alternatives = shown };
        var d = new Decision(DecisionKind.CardReward, null, Seat, context: ctx);
        for (int i = 0; i < cards.Count; i++) d.Add(Verb.PickOfferCard, Seat, GameRef.OfCard(cards[i].Card, i));
        for (int i = 0; i < shown.Count; i++)
        {
            if (shown[i].OptionId == "REROLL" && !reward.CanReroll) continue;
            d.Add(Verb.ChooseOption, Seat, GameRef.OfCardRewardAlt(shown[i], i));
        }
        if (!Query(d, out var choice)) return false;
        if (choice is { } action)
            index = action.Source.Index + (action.Verb == Verb.ChooseOption ? cards.Count : 0);
        else
        {
            var best = d.Actions.Where(a => a.Verb == Verb.PickOfferCard).Select(a => a.Source.Index)
                .OrderByDescending(i => RewardRank(cards[i].Card)
                    - Bot.Deck.Cards.Count(c => c.Id == cards[i].Card.Id) * 8).FirstOrDefault(-1);
            if (best < 0 || reward.CanSkip && RewardRank(cards[best].Card) < 0 &&
                VoteSettings.Local.Offset(cards[best].Card.Id.Entry) != 100)
            {
                var skip = shown.ToList().FindIndex(a => a.OptionId is "Skip" or "SKIP");
                if (skip >= 0) index = cards.Count + skip;
                else if (d.Actions.FirstOrDefault(a => a.Verb == Verb.ChooseOption) is { Verb: Verb.ChooseOption } alt)
                    index = cards.Count + alt.Source.Index;
            }
            else index = best;
        }
        return true;
    }
}
