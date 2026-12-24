using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Localization;
using SpireHost.Driver;

namespace SpireMate;

internal static class Caption
{
    internal static string Plain(string? text) => Regex.Replace(text ?? "", @"\[[^\]\r\n]{1,80}\]", "").Trim();
    internal static string Title(AbstractModel? model)
    {
        if (model == null) return "—";
        try
        {
            return Plain(model switch
            {
                CardModel card => card.Title,
                RelicModel relic => relic.Title.GetFormattedText(),
                PotionModel potion => potion.Title.GetFormattedText(),
                CharacterModel character => character.Title.GetFormattedText(),
                EventModel ev => ev.Title.GetFormattedText(),
                _ => model.Id.Entry
            });
        }
        catch { return model.Id.Entry; }
    }

    // Capture the game key before mutable cards, targets or event options
    // disappear. Preserve a literal for dynamic names and third-party content.
    internal static Phrase Reference(LocString loc, string? display = null)
    {
        var title = Plain(loc.GetFormattedText());
        display ??= title;
        if (title.Length == 0 || !display.StartsWith(title, StringComparison.Ordinal)) return display;
        return Phrase.Game(loc.LocTable, loc.LocEntryKey, title, display[title.Length..]);
    }

    internal static Phrase Reference(AbstractModel? model)
    {
        try
        {
            return model switch
            {
                CardModel card => Reference(card.TitleLocString, Plain(card.Title)),
                RelicModel relic => Reference(relic.Title),
                PotionModel potion => Reference(potion.Title),
                CharacterModel character => Reference(character.Title),
                EventModel ev => Reference(ev.Title),
                MonsterModel monster => Reference(monster.Title),
                _ => Title(model)
            };
        }
        catch { return Title(model); }
    }

    internal static Phrase PlayerName(Player p)
    {
        if (Lobby.IsBot(p.NetId)) return Journal.Name(p.NetId);
        return new Phrase("player.seat", [p.RunState.GetPlayerSlotIndex(p) + 1, Reference(p.Character)]);
    }

    internal static Phrase Target(Creature? c)
    {
        if (c == null) return "";
        try { return new Phrase("log.target", [c.Player != null ? PlayerName(c.Player) : Reference(c.Monster)]); }
        catch { return " → #" + c.CombatId; }
    }
}

internal sealed partial class Team
{
    private record Item(string Key, int Level, Phrase Text);
    private List<Item>? deckBefore;
    private string? inventoryKey;
    private ulong observeAgain;

    private static Phrase Title(AbstractModel? model) => Caption.Reference(model);

    private void Note(Phrase message) => Journal.Add(this, false, message);
    private void BattleNote(Phrase message) => Journal.Add(this, true, message, Bot.PlayerCombatState?.TurnNumber ?? Math.Max(1, turn));

    // Observe confirmed inventory changes, including changes triggered by relics, potions and events.
    // Compare model IDs + upgrade levels because vanilla can recreate cards during a room sync.
    private void WatchDeck(ulong now)
    {
        if (now < observeAgain || Host.IsGameLoading) return;
        observeAgain = now + 350;
        var key = string.Join(",", Bot.Deck.Cards.Select(c => c.Id.Entry + c.CurrentUpgradeLevel));
        if (inventoryKey == key) return;
        inventoryKey = key;
        var previous = deckBefore;
        deckBefore = Bot.Deck.Cards.Select(c => new Item(c.Id.Entry, c.CurrentUpgradeLevel, Title(c))).ToList();
        if (previous == null) return;
        var added = new List<Item>();
        foreach (var card in deckBefore)
        {
            int same = previous.FindIndex(c => c.Key == card.Key && c.Level == card.Level);
            if (same >= 0) previous.RemoveAt(same); else added.Add(card);
        }
        foreach (var card in added)
        {
            int upgraded = previous.FindIndex(c => c.Key == card.Key && c.Level < card.Level);
            if (upgraded >= 0)
            {
                Note(M("log.upgrade", previous[upgraded].Text, card.Text));
                previous.RemoveAt(upgraded);
            }
            else Note(M("log.add", card.Text));
        }
        foreach (var removed in previous) Note(M("log.remove", removed.Text));
    }

    private void RecordOffer(CardReward offer, int? index)
    {
        var cards = offer.Cards.Select(c => Title(c)).ToArray();
        Phrase selected;
        if (index is { } i && i >= 0 && i < cards.Length) selected = cards[i];
        else if (index is { } k && k >= cards.Length && extra.TryGetValue(offer, out var alts) && k - cards.Length < alts.Count)
            selected = alts[k - cards.Length].OptionId switch
            {
                "REROLL" => M("log.reroll"), "Skip" or "SKIP" => M("log.skip"),
                var other => Phrase.Game("card_reward_ui", "OPTION_" + other + ".name", other)
            };
        else selected = M("log.skip");
        bool mandatory = index is int picked && (uint)picked < offer._cards.Count && Vetoed(offer._cards[picked].Card);
        Note(ChoiceLabel(ExplainVeto(M("log.reward", selected, Phrase.List(cards)), mandatory)));
    }

    private void RecordPick(CardSelectContext ctx)
    {
        string key = ctx.Kind switch
        {
            CardSelectKind.DeckUpgrade or CardSelectKind.HandUpgrade => "log.chooseUpgrade",
            CardSelectKind.DeckTransform => "log.chooseTransform",
            CardSelectKind.DeckRemoval => "log.chooseRemove",
            CardSelectKind.DeckEnchant => "log.chooseEnchant",
            CardSelectKind.HandDiscard => "log.chooseDiscard",
            _ => "log.chooseCard"
        };
        var cards = ctx.Picked.Count > 0 ? Phrase.List(ctx.Picked.Select(c => Title(c))) : M("log.skip");
        var line = ChoiceLabel(ExplainVeto(M(key, cards), PermanentSelection(ctx) && ctx.Picked.Any(Vetoed)));
        if (ctx.InCombat) BattleNote(line); else Note(line);
    }

    private static Phrase PurchaseLabel(MerchantEntry item)
    {
        Phrase chosen = item switch
        {
            MerchantCardEntry card => Title(card.CreationResult?.Card),
            MerchantRelicEntry relic => Title(relic.Model),
            MerchantPotionEntry potion => Title(potion.Model),
            _ => M("log.removeService")
        };
        return M("log.purchase", M("term.shop"), chosen, item.Cost);
    }
}
