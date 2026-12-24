using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Enchantments;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rewards;
using SpireHost.Driver;

namespace SpireMate;

internal sealed partial class Team
{
    // A shop, event or fixed reward has no PlayerChoiceSynchronizer wait.
    // Keep one expiring host offer per seat and use the original room handler
    // to submit the validated action, exactly as for an automatic decision.
    private CardHelp? menuHelp;
    private object? menuOwner;
    private bool menuSeen;

    private static bool InspectGains => VoteSettings.Local.HostPicksUnknown || VoteSettings.Local.AdjustedCards > 0;

    private bool MenuPick(object owner, string heading, IReadOnlyList<LegalAction> actions,
        out LegalAction? pick, AbstractModel? source = null)
    {
        pick = null;
        if (actions.Count == 0 || !LiveRoom(room)) return false;
        menuSeen = true;
        if (menuHelp == null || !ReferenceEquals(menuOwner, owner) || !menuHelp.Matches(actions))
        {
            menuOwner = owner;
            menuHelp = new(Bot, 0, source, null, actions.ToArray(), true, heading);
            Entry.Info($"Host card choice player={Bot.NetId} menu={owner.GetType().Name} options={actions.Count}");
            return false;
        }
        if (menuHelp.Requested is not { } row) return false;
        pick = actions[row];
        Entry.Info($"Host card choice player={Bot.NetId} menu={owner.GetType().Name} row={row} accepted");
        menuHelp = null;
        menuOwner = null;
        return true;
    }

    private static Phrase MarkPick(bool assisted, Phrase text) => assisted ? M("assist.record", text) : text;

    private LegalAction MenuAction(Verb verb, GameRef source) =>
        new() { Verb = verb, Seat = Seat, Source = source, Target = GameRef.None };

    // For grouped choices, remove whole actions. Never remove a card within
    // a bundle, renumber a button or mutate the underlying game collection.
    private bool FilterGains(List<LegalAction> actions, bool permanent = true)
    {
        if (!InspectGains || actions.Count == 0) return false;
        var gains = actions.Select(a => PreviewCards(a, Bot)).ToArray();
        bool manual = VoteSettings.Local.HostPicksUnknown && gains.Any(group => group.Any(UnknownCard));
        if (permanent && VoteSettings.Local.AdjustedCards > 0)
        {
            var counts = gains.Select(group => group.Count(Vetoed)).ToArray();
            int min = counts.Min();
            for (int i = actions.Count - 1; i >= 0; i--)
                if (counts[i] > min) actions.RemoveAt(i);
        }
        return manual;
    }

    private static CardModel[] PreviewCards(LegalAction action, Player player) => action.Source.Object switch
    {
        CardModel card => [card],
        IReadOnlyList<CardModel> pack => pack.ToArray(),
        MerchantCardEntry { CreationResult.Card: { } card } => [card],
        SpecialCardReward { _card: { } card } => [card],
        CloneRestSiteOption => player.Deck.Cards.Where(c => c.Enchantment is Clone).ToArray(),
        EventOption option => EventGains(option, player),
        MerchantRelicEntry { Model: { } relic } => RelicGains(relic, player),
        RelicReward { Relic: { } relic } => RelicGains(relic, player),
        RelicModel relic => RelicGains(relic, player),
        _ => []
    };

    // A relic may mention cards it plays in combat or removes from the deck.
    // Only use a preview as a permanent gain for known pickup effects.
    private static CardModel[] RelicGains(RelicModel relic, Player player)
    {
        if (relic is DollysMirror)
        {
            var targets = player.Deck.Cards.Where(c => c.Type != CardType.Quest).ToArray();
            // Multiple targets will have their own prompt. A lone target can
            // be copied by the game immediately without ever opening one.
            return targets.Length == 1 || targets.All(Vetoed) ? targets : [];
        }
        // Read already rolled outcomes. Never generate a reward or advance
        // the player's random stream just to inspect a possible pickup.
        try
        {
            if (relic is DustyTome { AncientCard: { } ancient })
                return [ModelDb.GetById<CardModel>(ancient)];
            if (relic is ArchaicTooth { AncientCard.Id: { } transformed })
                return [ModelDb.GetById<CardModel>(transformed)];
            if (relic is LargeCapsule)
                return [LargeCapsule.GetStrikeForCharacter(player.Character), LargeCapsule.GetDefendForCharacter(player.Character)];
            if (relic is Byrdpip && player.Deck.Cards.Any(c => c is ByrdonisEgg))
                return [ModelDb.Card<ByrdSwoop>()];
#if STS2_BETA
            if (relic is Byrdine && player.Deck.Cards.Any(c => c is ByrdSwoop))
                return [ModelDb.Card<GodByrd>()];
#endif
        }
        catch (Exception) { return []; } // A modded character may not have a Strike/Defend.
        if (relic.GetType().Assembly != typeof(RelicModel).Assembly ||
            relic.GetType().Name is not ("BloodSoakedRose" or "CallingBell" or "CursedPearl" or
                "DistinguishedCape" or "DowsingRod" or "HeftyTablet" or "JewelryBox" or "NeowsSacrifice" or
                "NeowsTorment" or "PaelsHorn" or "PreservedFog" or "SereTalon" or "Storybook" or "TanxsWhistle"))
            return [];
        try { return relic.HoverTipsExcludingRelic.OfType<CardHoverTip>().Take(1).Select(t => t.Card).ToArray(); }
        catch (Exception) { return []; }
    }

    private bool PrepareEventGains(EventProgress progress, EventOption[] options, out int? manual)
    {
        manual = null;
        progress.CardChoices = null;
        if (!InspectGains) return true;
        var sync = Manager.EventSynchronizer;
        var ev = progress.Model;
        var actions = options.Take(EventIndexLimit).Select((o, i) =>
            MenuAction(Verb.ChooseOption, GameRef.OfEventOption(o, i))).ToList();
        if (!actions.Any(a => PreviewCards(a, Bot).Any(c => Vetoed(c) ||
            VoteSettings.Local.HostPicksUnknown && UnknownCard(c)))) return true;
        // A shared ballot is resolved by the game, never imposed by us.
        // Offer only indices that exist and are safe for every seat.
        bool Safe(int i) => sync.IsShared
            ? sync.Events.All(e => CanUseFallback(e, i, true)) : CanUseFallback(ev, i, true);
        actions.RemoveAll(a => !Safe(a.Source.Index));
        if (actions.Count == 0) return false;
        bool assisted = FilterGains(actions);
        progress.CardChoices = actions.Select(a => a.Source.Index).ToHashSet();
        if (!assisted) return true;
        if (sync.IsShared && Run.Players.Any(p => sync.GetPlayerVote(p) is { } v &&
            (v >= EventIndexLimit || sync.Events.Any(e => v >= e.CurrentOptions.Count)))) return false;
        if (!MenuPick(progress, "timeout.event", actions, out var pick, ev)) return false;
        manual = pick?.Source.Index;
        return manual.HasValue;
    }

    private static CardModel[] EventGains(EventOption option, Player player)
    {
        if (option.Relic != null) return RelicGains(option.Relic, player);
        var key = option.TextKey ?? "";
        // These previews identify payment or a loss, not the offered reward.
        if (key.StartsWith("SLIPPERY_BRIDGE.", StringComparison.Ordinal) ||
            key.StartsWith("WAR_HISTORIAN_REPY.", StringComparison.Ordinal)) return [];
        try
        {
            var cards = option.HoverTips.OfType<CardHoverTip>().Select(t => t.Card)
                .Where(c => !player.Deck.Cards.Contains(c)).ToList();
            if (key == "REFLECTIONS.pages.INITIAL.options.SHATTER") cards.AddRange(player.Deck.Cards);
            return cards.ToArray();
        }
        catch (Exception) { return []; } // A third-party tooltip is not a decision API.
    }
}
