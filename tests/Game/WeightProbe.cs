using System;
using System.Linq;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;
using SpireHost.Driver;

namespace SpireMate;

// The real game rolls the cards; the fixture gives the host a known preference
// for this batch only, without touching the action list or the selected result.
internal static class WeightProbe
{
    private static bool Enabled => CommandLineHelper.GetValue("scenario") == "weights";
    private static bool Outrage => CommandLineHelper.GetValue("scenario") == "veto";

    [HarmonyPatch(typeof(Team), "Offer")]
    private static class Offers
    {
        static void Prefix(CardReward reward)
        {
            if (Outrage) VoteSettings.Local.SetOffset("OUTRAGE", -100);
            if (!Enabled || reward._cards.Count == 0) return;
            var settings = VoteSettings.Local;
            int floor = RunManager.Instance.DebugOnlyGetState()!.ActFloor;
            string last = reward._cards[^1].Card.Id.Entry;
            foreach (var item in reward._cards)
            {
                string key = item.Card.Id.Entry;
                int weight = floor switch
                {
                    1 => key == last ? 100 : -100,
                    2 => -100,
                    _ => key == last ? 55 : -30
                };
                settings.SetOffset(key, weight);
            }
        }

        static void Postfix(CardReward reward, int? index, bool __result)
        {
            if (Outrage && __result && reward._cards.Any(c => c.Card.Id.Entry == "OUTRAGE"))
            {
                var id = index is int i && i >= 0 && i < reward._cards.Count ? reward._cards[i].Card.Id.Entry : "skip";
                if (id == "OUTRAGE" || VoteSettings.Local.Offset("OUTRAGE") != -100)
                    throw new Exception("AI took a vetoed Outrage from an optional reward");
                Entry.Info($"LAB Outrage veto player={reward.Player.NetId} picked={id}");
            }
            if (!Enabled || !__result || reward._cards.Count == 0) return;
            int floor = RunManager.Instance.DebugOnlyGetState()!.ActFloor;
            if (floor == 1 && (index == null || index >= reward._cards.Count ||
                reward._cards[index.Value].Card.Id.Entry != reward._cards[^1].Card.Id.Entry))
                throw new Exception("Force did not select the intended card");
            if (floor == 2 && index < reward._cards.Count)
                throw new Exception("Selected a vetoed card");
            Entry.Info($"LAB reward verified floor={floor} player={reward.Player.NetId} offered={reward._cards.Count} index={index}");
        }
    }

    [HarmonyPatch(typeof(Team), nameof(Team.AdjustRewardScores))]
    private static class Bias
    {
        static void Prefix(Decision d, float[] scores, out float[]? __state)
        {
            __state = Enabled ? scores.ToArray() : null;
        }

        static void Postfix(Decision d, float[] scores, float[]? __state)
        {
            if (__state == null) return;
            bool reward = d.Kind == DecisionKind.CardReward;
            int affected = 0;
            for (int i = 0; i < d.Actions.Count; i++)
            {
                var a = d.Actions[i];
                int weight = reward && a.Source.Object is CardModel m ? VoteSettings.Local.Offset(m.Id.Entry) : 0;
                if (weight == -100) throw new Exception("Excluded card reached scoring");
                float delta = CardBias.Delta(weight);
                if (delta != 0) affected++;
                if (!scores[i].Equals(__state[i] + delta)) throw new Exception("Incorrect or unrelated logit adjustment");
            }
            if (affected > 0) Entry.Info($"LAB reward bias applied cards={affected}");
        }
    }
}
