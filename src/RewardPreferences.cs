using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using SpireHost.Driver;

namespace SpireMate;

internal sealed partial class Team
{
    private static readonly Lazy<HashSet<string>> knownCards = new(() =>
        new HashSet<string>(Policy.ReadVocab()["card"].Index.Keys, StringComparer.Ordinal));

    internal static bool UnknownCard(CardModel card) =>
        card.GetType().Assembly != typeof(CardModel).Assembly || !knownCards.Value.Contains(card.Id.Entry);

    private static bool Vetoed(CardModel card) => VoteSettings.Local.Offset(card.Id.Entry) == -100;

    private static bool IsRewardSelection(Decision d) => d.Kind == DecisionKind.CardReward ||
        d.Kind == DecisionKind.CardSelect && d.Context is CardSelectContext { InCombat: false,
            Kind: CardSelectKind.SimpleGridRewards or CardSelectKind.ChooseACard };

    // A deck choice normally edits an existing card. The mirror explicitly
    // copies its target. The source card of a random transform is not a gain.
    private static bool PermanentSelection(CardSelectContext ctx) => !ctx.InCombat && ctx.Kind switch
        {
            CardSelectKind.SimpleGridRewards or CardSelectKind.ChooseACard => true,
            CardSelectKind.DeckGeneric => ctx.SourceModel is DollysMirror,
            CardSelectKind.SimpleGrid => ctx.Options.All(c => c.Pile == null),
            _ => false
        };

    private static bool IsPermanentPick(Decision d) => d.Kind == DecisionKind.CardReward ||
        d.Context is CardSelectContext ctx && PermanentSelection(ctx);

    private static Phrase ExplainVeto(Phrase choice, bool forced) =>
        forced ? M("log.mandatory", choice) : choice;

    private static int? RewardOffset(LegalAction a) =>
        a.Verb is Verb.PickOfferCard or Verb.SelectCard && a.Source.Object is CardModel card
            ? VoteSettings.Local.Offset(card.Id.Entry) : null;

    private static void FilterRewardCards(Decision d)
    {
        if (VoteSettings.Local.AdjustedCards == 0 || !IsPermanentPick(d)) return;
        bool forced = IsRewardSelection(d) && d.Actions.Any(a => RewardOffset(a) == 100);
        // Exhaust the allowed cards first, then admit only the minimum still
        // owed to a mandatory prompt. A skip/confirm/alternative wins over -100.
        if (d.Actions.All(a => RewardOffset(a) == -100) &&
            (d.Context is CardSelectContext ctx && ctx.Picked.Count < ctx.MinSelect ||
             d.Context is CardRewardContext { Reward.CanSkip: false })) return;
        d.Actions.RemoveAll(a => !CardBias.Keep(RewardOffset(a), forced));
    }

    internal static void AdjustRewardScores(Decision d, float[] scores)
    {
        if (!IsRewardSelection(d) || VoteSettings.Local.AdjustedCards == 0) return;
        for (int i = 0; i < d.Actions.Count; i++)
            if (RewardOffset(d.Actions[i]) is { } weight)
                scores[i] += CardBias.Delta(weight);
    }

    private static float RewardRank(CardModel card) =>
        CardRank(card) + 10f * CardBias.Delta(VoteSettings.Local.Offset(card.Id.Entry));
}
