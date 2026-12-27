using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using SpireHost.Driver;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.TreasureRelicPicking;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.TreasureRoomRelic;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Sync;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Rewards;

namespace SpireMate;

internal sealed partial class Team
{
    private AbstractRoom? room;
    private readonly HashSet<Reward> attempted = new();
    private readonly Dictionary<Reward, Task> selecting = new();

    [HarmonyPatch(typeof(Reward), nameof(Reward.SelectUnsynchronized))]
    private static class Selection
    {
        static void Postfix(Reward __instance, Task<bool> __result)
        {
            if (Current(__instance.Player.NetId) is { } team)
                team.selecting[__instance] = __result;
        }
    }

    private ulong eventAt;
    private CombatRoom? rewardRoom;
    private Task? rewardCompletion;

    // Map voting can open while the last monster is still animating. Even a zero-item
    // combat reward has its own Offer task. Observe the current seat's exact task,
    // including restored fights, instead of guessing when rewards should have appeared.
    [HarmonyPatch(typeof(RewardsSet), nameof(RewardsSet.Offer))]
    private static class CombatRewards
    {
        static void Postfix(RewardsSet __instance, Task __result)
        {
            if (__instance.Room is not CombatRoom fight || Current(__instance.Player.NetId) is not { } team) return;
            team.rewardRoom = fight;
            team.rewardCompletion = __result;
        }
    }
    private TreasureRoom? opened;
    private ulong waitRewardUntil;

    private void Decide(ulong now)
    {
        if (Run.CurrentRoom != room)
        {
            room = Run.CurrentRoom;
            if (room != null) Journal.Checkpoint();
            eventProgress = null;
            routeReadySince = null;
            attempted.Clear();
            selecting.Clear();
            extra.Clear();
            eventAt = now + 550;
            Entry.Info($"Floor {Run.TotalFloor}: {room?.GetType().Name}");
        }
        if (CombatManager.Instance.IsInProgress) { Combat(now); return; }
        endedTurn = null;
        if (timing == CombatTiming.Smart) Journal.ReportWait(this, SmartWait.None);
        if (room != null && answers.Count == 0 && Preferences.AdjustedPotions > 0 &&
            !WaitingForInitialMap() && DiscardUnwanted(now, inCombat: false)) return;
        if (Rewards()) return;
        if (now < eventAt || room == null || answers.Count > 0) return;
        if (room is CombatRoom fight)
        {
            if (!fight.IsPreFinished) return;
            if (fight.Encounter.ShouldGiveRewards && (rewardRoom != fight || rewardCompletion?.IsCompleted != true))
                return;
        }

        var acts = Manager.ActChangeSynchronizer;
        if (acts._readyPlayers.Count == Run.Players.Count &&
            acts._readyPlayers[Run.GetPlayerSlotIndex(Human)] && !acts._readyPlayers[Run.GetPlayerSlotIndex(Bot)])
        {
            Note(M("log.nextAct"));
            Submit(new VoteToMoveToNextActAction(Bot, Run.CurrentActIndex));
            return;
        }
        if (room is EventRoom && Event(now)) return;
        if (room is TreasureRoom && Treasure()) return;
        if (room is RestSiteRoom && Rest()) return;
        if (room is MerchantRoom && Shop()) return;

        VoteForRoute(now);
    }

    // Personal events have no ballot. Snapshot the local button before it can
    // clear the page synchronously, and remember it only after a successful call.
    [HarmonyPatch(typeof(EventSynchronizer), nameof(EventSynchronizer.ChooseLocalOption))]
    private static class HostEventChoice
    {
        static void Prefix(EventSynchronizer __instance, int index, out HostPick? __state)
        {
            __state = null;
            if (active.Length == 0 || __instance != Manager.EventSynchronizer || __instance.IsShared) return;
            try { __state = CaptureHostPick(__instance.GetLocalEvent(), index); }
            catch (Exception e) { Entry.Error(e); }
        }

        static void Postfix(HostPick? __state)
        {
            if (__state != null) RememberHostPick(__state);
        }
    }

    [HarmonyPatch(typeof(EventSynchronizer), "ChooseOptionForSharedEvent")]
    private static class SharedEventResult
    {
        static void Prefix(EventSynchronizer __instance, uint optionIndex)
        {
            if (active.Length == 0 || __instance != Manager.EventSynchronizer) return;
            foreach (var team in active)
            {
                try { team.RecordSharedResult(optionIndex); }
                catch (Exception e) { Entry.Error(e); }
            }
        }
    }

    private bool Rewards()
    {
        var stack = Manager.RewardsSetSynchronizer.GetRewardStateForPlayer(Bot).rewardsStack;
        if (stack.Count == 0) return false;
        var set = stack[^1].set;
        if (Godot.Time.GetTicksMsec() < waitRewardUntil ||
            set.Rewards.Any(reward => selecting.TryGetValue(reward, out var t) && !t.IsCompleted)) return true;
        var index = set.Rewards.FindIndex(r => !r.SuccessfullySelected && !attempted.Contains(r));
        if (index < 0)
        {
            Send(new RewardSetSkippedMessage { setId = set.Id, location = Location });
            return true;
        }
        var reward = set.Rewards[index];
        // Only skip the individual bottle. Continue processing gold, cards
        // and other rewards, even when a prohibited potion is listed first.
        if (!set.DisallowSkipping && reward is PotionReward { Potion: { } bottle } && RejectPotion(bottle))
        {
            attempted.Add(reward);
            Note(M("log.skipPotion", Title(bottle)));
            return true;
        }
        // A mod may put a mandatory picker inside an optional reward set.
        // Decline the outer entry before it can force a forbidden pick.
        if (!set.DisallowSkipping && reward is CardReward { CanSkip: false, CanReroll: false } locked &&
            locked._cards.Count > 0 && locked.Cards.All(Vetoed))
        {
            bool assisted = VoteSettings.Local.HostPicksUnknown && locked.Cards.Any(UnknownCard);
            if (assisted && !MenuPick(reward, "timeout.reward", [MenuAction(Verb.Skip, GameRef.None)], out _))
                return true;
            Note(MarkPick(assisted, M("log.reward", M("log.skip"), Phrase.List(locked.Cards.Select(c => Title(c))))));
            attempted.Add(reward);
            return true;
        }
        // A single fixed reward bypasses CardReward.OnSelect. Decline only
        // this entry, leaving gold, potions and other claims available.
        if (InspectGains && reward is SpecialCardReward or RelicReward)
        {
            var claim = MenuAction(Verb.ChooseOption, GameRef.OfReward(reward, index));
            var cards = PreviewCards(claim, Bot);
            if (cards.Length != 0)
            {
                bool blocked = !set.DisallowSkipping && cards.Any(Vetoed);
                bool manual = VoteSettings.Local.HostPicksUnknown && cards.Any(UnknownCard);
                if (manual)
                {
                    var legal = new List<LegalAction>();
                    if (!blocked) legal.Add(claim);
                    if (!set.DisallowSkipping) legal.Add(MenuAction(Verb.Skip, GameRef.None));
                    if (!MenuPick(reward, "timeout.reward", legal, out var action)) return true;
                    blocked = action?.Verb == Verb.Skip;
                }
                var names = Phrase.List(cards.Select(c => Title(c)));
                if (manual || blocked || cards.Any(Vetoed))
                    Note(MarkPick(manual, ExplainVeto(M("log.reward", blocked ? M("log.skip") : names, names),
                        !blocked && cards.Any(Vetoed))));
                if (blocked)
                {
                    attempted.Add(reward);
                    return true;
                }
            }
        }
        attempted.Add(reward);
        waitRewardUntil = Godot.Time.GetTicksMsec() + 500;
        Entry.Info($"Reward {reward.GetType().Name}");
        if (reward is GoldReward gold) Note(M("log.gold", gold.Amount));
        if (reward is RelicReward relic) Note(M("log.getRelic", Title(relic.Relic)));
        if (reward is PotionReward potion)
            Note(M(!Bot.HasOpenPotionSlots ? "log.fullBelt" :
                potion.Potion is { } required && RejectPotion(required) ? "log.forcedPotion" : "log.getPotion", Title(potion.Potion)));
        Send(new RewardSelectedMessage { setId = set.Id, rewardIndex = index, location = Location });
        return true;
    }

    private bool Treasure()
    {
        if (room is TreasureRoom chest && opened != chest)
        {
            opened = chest;
            Send(new MegaCrit.Sts2.Core.Multiplayer.Messages.Game.TreasureChestOpenedMessage { Location = Location });
            return true;
        }
        var sync = Manager.TreasureRoomRelicSynchronizer;
        if (sync.CurrentRelics is not { Count: > 0 } relics)
        {
            if (NRun.Instance?.TreasureRoom?._relicCollection?.RelicPickingFinished().IsCompleted == false)
                return true;
            if (pendingAward != null)
            {
                Note(pendingAward);
                pendingAward = null;
            }
            return false;
        }
        if (sync.GetPlayerVote(Bot).voteReceived || votedChest == room) return true;
        // A predicted local click is not yet a vote. Only count choices that
        // the game's synchronizer has accepted, including an explicit skip.
        var reserved = new HashSet<int>();
        if (!contestRelics)
        {
            foreach (var player in Run.Players)
            {
                if (Lobby.IsBot(player.NetId) || Manager.RunLobby is { } lobby &&
                    !lobby.PlayerIds.Contains(player.NetId)) continue;
                int slot = Run.GetPlayerSlotIndex(player);
                if (slot >= sync._votes.Count || !sync._votes[slot].voteReceived) return true;
                if (sync._votes[slot].index is int held) reserved.Add(held);
            }
        }
        var ctx = new TreasureContext { Room = (TreasureRoom)room!, Relics = relics };
        var d = new Decision(DecisionKind.Treasure, null, Seat, (int)TreasurePhase.Relic, ctx);
        for (int i = 0; i < relics.Count; i++)
            if (!reserved.Contains(i)) d.Add(Verb.ChooseOption, Seat, GameRef.OfTreasureRelic(relics[i], i));
        // A chest permits an explicit pass. Remove a vetoed relic even
        // when no unclaimed alternative remains.
        bool yielded = d.Actions.Count == 0;
        if (InspectGains) d.Add(Verb.Skip, Seat);
        bool assisted = FilterGains(d.Actions);
        if (!assisted) d.Actions.RemoveAll(a => a.Verb == Verb.Skip);
        LegalAction? pick = null;
        if (assisted && !MenuPick(room!, "timeout.treasure", d.Actions, out pick)) return true;
        if (d.Actions.Count == 0 || pick?.Verb == Verb.Skip)
        {
            wanted = null;
            Entry.Info($"Treasure yield player={Bot.NetId} " + (yielded ? "no unclaimed relic" : "pass"));
            Note(MarkPick(assisted, M(yielded ? "chest.yield" : "log.skip")));
            VoteForRelic(null);
            return true;
        }
        if (!assisted && !Query(d, out pick)) return true;
        int index = pick?.Source.Index ?? d.Actions.Select(a => a.Source.Index)
            .OrderByDescending(i => RelicScore(relics[i])).First();
        wanted = relics[index];
        Entry.Info($"Treasure vote player={Bot.NetId} index={index} wants={wanted.Id.Entry}");
        Note(MarkPick(assisted, M("chest.want", Title(wanted))));
        VoteForRelic(index);
        return true;
    }

    private void VoteForRelic(int? index)
    {
        votedChest = room;
#if STS2_BETA
        Submit(new PickRelicAction(Bot, index, Manager.TreasureRoomRelicSynchronizer._currentRound));
#else
        Submit(new PickRelicAction(Bot, index));
#endif
    }

    private AbstractRoom? votedChest;
    private RelicModel? wanted;
    // The vanilla result is known before the fight animation. Don't spoil the roll.
    private Phrase? pendingAward;

    private int RelicScore(RelicModel relic)
    {
        var cards = Bot.Deck.Cards;
        int attacks = cards.Count(c => c.Type == CardType.Attack);
        bool hurt = Bot.Creature.CurrentHp * 2 < Bot.Creature.MaxHp;
        int score = relic.Rarity.ToString() switch { "Rare" => 36, "Uncommon" => 30, _ => 24 };
        return score + (relic.Id.Entry switch
        {
            "MEAT_ON_THE_BONE" or "BLOOD_VIAL" or "PANTOGRAPH" => hurt ? 25 : 5,
            "SHURIKEN" or "KUNAI" or "ORNAMENTAL_FAN" or "NUNCHAKU" => Math.Min(20, 2 * attacks),
            "LETTER_OPENER" => Math.Min(20, 2 * cards.Count(c => c.Type == CardType.Skill)),
            "MUMMIFIED_HAND" or "BIRD_FACED_URN" => Math.Min(23, 6 * cards.Count(c => c.Type == CardType.Power)),
            "BAG_OF_PREPARATION" or "ANCHOR" or "VAJRA" => 12,
            "POTION_BELT" => Bot.HasOpenPotionSlots ? 0 : 14,
            _ => 0
        });
    }

    [HarmonyPatch(typeof(NTreasureRoomRelicCollection), "OnRelicsAwarded")]
    private static class Awards
    {
        static void Prefix(List<RelicPickingResult> results)
        {
            foreach (var t in Controlled())
            {
                if (t.Run.CurrentRoom is not TreasureRoom) continue;
                var award = results.FirstOrDefault(r => r.player == t.Bot);
                if (award != null)
                {
                    Entry.Info($"Treasure result player={t.Bot.NetId} type={award.type} wanted={t.wanted?.Id.Entry} actual={award.relic.Id.Entry}");
                    t.pendingAward = award.type switch
                    {
                        RelicPickingResultType.ConsolationPrize => M("chest.lost", Title(t.wanted), Title(award.relic)),
                        RelicPickingResultType.FoughtOver => M("chest.won", Title(award.relic)),
                        _ => M("chest.received", Title(award.relic))
                    };
                }
                else if (t.votedChest == t.Run.CurrentRoom && t.wanted != null)
                {
                    Entry.Info($"Treasure result player={t.Bot.NetId} type=NoRemainder wanted={t.wanted.Id.Entry}");
                    t.pendingAward = M("chest.none", Title(t.wanted));
                }
                else if (results.Count == 0) t.pendingAward = M("chest.empty");
            }
        }
    }
}
