using System;
using System.Linq;
using SpireHost.Driver;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Sync;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;

namespace SpireMate;

internal sealed partial class Team
{
    private MerchantRoom? visitedShop;

    // v0.111.1 distributes purchases as gold loss and reward messages. Never invoke the
    // local shop UI for a remote player: its unqualified SyncLocal* calls would debit the host.
    private bool Shop()
    {
        if (room is not MerchantRoom shop || visitedShop == shop) return false;
        var inv = shop.Inventories.FirstOrDefault(i => i.Player == Bot);
        if (inv == null) return false;
        var ctx = new ShopContext { Inventory = inv };
        var d = new Decision(DecisionKind.Shop, null, Seat, context: ctx);
        int Rank(MerchantEntry e) => e switch
            {
                MerchantRelicEntry => 90,
                MerchantCardRemovalEntry when Bot.Deck.Cards.Any(c => c.IsRemovable && CardRank(c) < 0) => 100,
                MerchantCardRemovalEntry when Bot.Deck.Cards.Any(c => c.IsRemovable && CardRank(c) < 16) => 52,
                MerchantCardEntry c when c.CreationResult != null => CardRank(c.CreationResult.Card) + (c.IsOnSale ? 12 : 0),
                MerchantPotionEntry when Bot.HasOpenPotionSlots => 20,
                _ => -1
            };
        var entries = inv.AllEntries.ToList();
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (!e.IsStocked || !e.EnoughGold || e.Cost < 0 || Rank(e) <= 0) continue;
            d.Add(Verb.ChooseOption, Seat, GameRef.OfShopEntry(e, i));
        }
        d.Add(Verb.Proceed, Seat);
        if (!Query(d, out var pick)) return true;
        visitedShop = shop;
        if (pick?.Verb == Verb.Proceed) { Note(T("离开商店，保留金币", "Leave shop and save gold")); return false; }
        var item = (pick?.Source.Object as MerchantEntry) ?? d.Actions.Select(a => a.Source.Object)
            .OfType<MerchantEntry>().OrderByDescending(Rank).FirstOrDefault();
        if (item == null) return false;
        Entry.Info($"Shop {item.GetType().Name} cost {item.Cost}");
        if (item is MerchantCardRemovalEntry && Bot.Deck.Cards.Any(c => c.IsRemovable))
        {
            Send(new MerchantCardRemovalMessage { Location = Location, goldCost = item.Cost });
        }
        else
        {
            RewardObtainedMessage reward;
            if (item is MerchantRelicEntry { Model: { } relic })
                reward = new() { rewardType = RewardType.Relic, relicModel = RelicModel.FromSerializable(relic.ToSerializable()), location = Location, wasSkipped = false };
            else if (item is MerchantCardEntry { CreationResult.Card: { } card })
                reward = new() { rewardType = RewardType.Card, cardModel = CardModel.FromSerializable(card.ToSerializable()), location = Location, wasSkipped = false };
            else if (item is MerchantPotionEntry { Model: { } potion } && Bot.HasOpenPotionSlots)
                reward = new() { rewardType = RewardType.Potion, potionModel = ModelDb.GetById<PotionModel>(potion.Id), location = Location, wasSkipped = false };
            else return false;
            Send(new GoldLostMessage { goldLost = item.Cost, location = Location });
            Send(reward);
        }
        RecordPurchase(item);
        nextThink = Godot.Time.GetTicksMsec() + 950;
        return true;
    }
}
