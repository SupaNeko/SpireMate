using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;

namespace SpireMate;

// Exercise real nested commands, including a modded event with a permanent
// card preview, a bundle, multiple picks and the game's own copy effect.
internal static class GainProbe
{
    [HarmonyPatch(typeof(EventModel), "GenerateInitialOptionsWrapper")]
    private static class Script
    {
        static void Postfix(EventModel __instance, ref IReadOnlyList<EventOption> __result)
        {
            if (!UnknownProbe.Chain || __instance is not TabletOfTruth ||
                RunManager.Instance.DebugOnlyGetState()?.ActFloor != 1) return;
            var ev = __instance;
            var player = ev.Owner!;
            bool bot = Lobby.IsBot(player.NetId);
            bool manual = CommandLineHelper.GetValue("scenario") == "unknownChain";
            CardModel Card<T>() where T : CardModel => player.RunState.CreateCard<T>(player);
            CardModel Safe() => manual ? Card<LabSpark>() : Card<DefendIronclad>();
            async Task Resolve(int button)
            {
                if (bot)
                {
                    if (button != 1) throw new Exception("AI followed host into a forbidden permanent reward");
                    Entry.Info($"LAB gain safe button={button} player={player.NetId}");
                    var pack = (await CardSelectCmd.FromChooseABundleScreen(player,
                        [[Card<Bash>(), Card<StrikeIronclad>()], [Safe(), Card<DefendIronclad>()]])).ToList();
                    if (pack.Count != 2 || pack.Any(c => c is Bash or StrikeIronclad))
                        throw new Exception("Modified a bundle or accepted a vetoed one");
                    Entry.Info($"LAB gain bundle ok player={player.NetId}");
#if STS2_BETA
                    var skip = await CardSelectCmd.FromChooseABundleScreen(player,
                        [[Card<Bash>()], [Card<StrikeIronclad>()]], canSkip: true);
                    if (skip.Any()) throw new Exception("Took a vetoed optional bundle");
                    Entry.Info($"LAB gain optional bundle skipped player={player.NetId}");
#endif
                    var picks = (await CardSelectCmd.FromSimpleGridForRewards(new BlockingPlayerChoiceContext(),
                        [new(Card<Bash>()), new(Safe()), new(Card<DefendIronclad>())], player,
                        new CardSelectorPrefs(CardSelectorPrefs.UpgradeSelectionPrompt, 1, 2))).ToList();
                    if (picks.Count == 0 || picks.Any(c => c is Bash) ||
                        manual && (picks.Count != 1 || picks[0] is not LabSpark))
                        throw new Exception("Incorrect grid / manual confirmation");
                    Entry.Info($"LAB gain grid count={picks.Count} player={player.NetId}");
                    var forced = (await CardSelectCmd.FromSimpleGridForRewards(new BlockingPlayerChoiceContext(),
                        [new(Card<Bash>()), new(Card<StrikeIronclad>()), new(Card<Bash>())], player,
                        new CardSelectorPrefs(CardSelectorPrefs.UpgradeSelectionPrompt, 1, 2))).ToList();
                    if (forced.Count != 1) throw new Exception("Forced choice took more than the minimum");
                    var remove = await CardSelectCmd.FromDeckForRemoval(player,
                        new CardSelectorPrefs(CardSelectorPrefs.RemoveSelectionPrompt, 1), c => c is StrikeIronclad);
                    if (remove.Single() is not StrikeIronclad) throw new Exception("A veto blocked deletion");
                    int before = player.Deck.Cards.Count;
                    var mirror = ModelDb.Relic<DollysMirror>().ToMutable();
                    mirror.Owner = player;
                    await mirror.AfterObtained();
                    if (player.Deck.Cards.Count != before + 1 || player.Deck.Cards.Last() is not DefendIronclad)
                        throw new Exception("Mirror copied an excluded card");
                    Entry.Info($"LAB gain forced removal mirror ok player={player.NetId}");
                    int gold = player.Gold;
                    var options = new CardCreationOptions([player.Character.CardPool], CardCreationSource.Other,
                        CardRarityOddsType.RegularEncounter);
                    var locked = new CardReward([Card<Bash>(), Card<StrikeIronclad>()],
                        CardCreationSource.Other, player, options) { CanSkip = false };
                    var set = new RewardsSet(player).WithCustomRewards(
                        [new SpecialCardReward(Card<Bash>(), player), locked, new GoldReward(7, 7, player),
                         new SpecialCardReward(Safe(), player)]);
                    await set.Offer();
                    if (player.Gold != gold + 7 || player.Deck.Cards.Count != before + 2 ||
                        player.Deck.Cards.Last() is Bash || manual && player.Deck.Cards.Last() is not LabSpark)
                        throw new Exception("Vetoed fixed reward taken or unrelated rewards lost");
                    Entry.Info($"LAB gain fixed and gold ok player={player.NetId}");
                }
                ev.SetEventFinished(ev.InitialDescription);
            }
            EventOption Button(EventOption original, int index, CardModel card) =>
                new(ev, () => Resolve(index), original.Title, original.Description, original.TextKey, [new CardHoverTip(card)]);
            __result = [Button(__result[0], 0, Card<Bash>()), Button(__result[1], 1, Safe())];
        }
    }
}
