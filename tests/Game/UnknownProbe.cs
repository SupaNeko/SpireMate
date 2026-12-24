using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.ValueProps;
using SpireHost.Driver;

namespace SpireMate;

// A real card in a different assembly. The shipping project never references
// this driver. Both peers register the same definition before ModelDb starts.
public sealed class LabSpark : CardModel
{
    public LabSpark() : base(0, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy) {}
    public override string Title => "Lab Spark";
    public override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(12m, ValueProp.Move)];
    public override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target!).Execute(choiceContext);
    }
    public override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

internal static class UnknownProbe
{
    private static string? Scenario => CommandLineHelper.GetValue("scenario");
    internal static bool Battle => Scenario is "unknown" or "unknownVeto" or "unknownOff";
    internal static bool Shop => Scenario == "unknownShop";
    internal static bool Chain => Scenario is "unknownChain" or "gainChain";
    internal static bool Temp => Scenario == "unknownTemp";
    internal static bool Enabled => Battle || Shop || Chain || Temp;
    private static bool Veto => Scenario == "unknownVeto";
    private static bool Manual => Scenario is not ("unknownOff" or "gainChain");
    private static bool Guest => CommandLineHelper.GetValue("mate-lab")!.StartsWith("client", StringComparison.Ordinal);
    private static bool guestChecked, closed, policySet;
    private static ulong openedAt;
    private static Team.CardHelp? last, waiting;

    internal static void Register()
    {
        if (Enabled) ModHelper.AddModelToPool<IroncladCardPool, LabSpark>();
    }

    [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Localization.LocTable), "GetRawText")]
    private static class Strings
    {
        static bool Prefix(string key, ref string __result)
        {
            if (!Enabled) return true;
            if (key == "LAB_SPARK.description") __result = "Deal 12 damage.";
            else if (key == "LAB_SPARK.title") __result = "Lab Spark";
            else return true;
            return false;
        }
    }

    [HarmonyPatch(typeof(CardReward), "OnSelect")]
    private static class ExtraCard
    {
        static void Prefix(CardReward __instance)
        {
            if (!Battle || !Lobby.IsBot(__instance.Player.NetId) || __instance._cards.Count < 2) return;
            var player = __instance.Player;
            var card = player.RunState.CreateCard<LabSpark>(player);
            if (!Team.UnknownCard(card) || Team.UnknownCard(ModelDb.Card<StrikeIronclad>()))
                throw new Exception("Card source or vocabulary misclassified");
            __instance._cards[1] = new CardCreationResult(card);
            Entry.Info($"LAB unknown injected player={player.NetId} id={card.Id.Entry}");
        }
    }

    [HarmonyPatch(typeof(Team), "Offer")]
    private static class Result
    {
        static void Postfix(CardReward reward, int? index, bool __result)
        {
            if (!Battle || !__result || !reward.Cards.Any(c => c is LabSpark)) return;
            var card = index is int i && i >= 0 && i < reward._cards.Count ? reward._cards[i].Card : null;
            if (Manual && (last == null || last.Player != reward.Player || (card is LabSpark) == Veto))
                throw new Exception("Manual gate bypassed or wrong selected card");
            Entry.Info($"LAB unknown resolved player={reward.Player.NetId} card={card?.Id.Entry ?? "skip"} manual={Manual}");
        }
    }

    internal static void Check(ulong now)
    {
        if (!policySet && !Guest)
        {
            VoteSettings.Local.SelectHostPicksUnknown(Manual);
            if (Veto || Temp) VoteSettings.Local.SetOffset("LAB_SPARK", -100);
            if (Chain)
            {
                VoteSettings.Local.SetOffset("BASH", -100);
                VoteSettings.Local.SetOffset("STRIKE_IRONCLAD", -100);
            }
            policySet = true;
        }
        if (NRun.Instance is not { } root || Inspector.instance is not { } viewer || Lab.Finished) return;
        if (Guest)
        {
            if (!viewer.window.Visible) SettingsProbe.Click(root, "InspectAI");
            if (viewer.preview != null || viewer.bots.Any(b => Team.HelpFor(b) != null) ||
                root.FindChild("MateCardHelp", true, false) != null || viewer.access.Text != Locale.T("view.readOnly"))
                throw new Exception("Guest can override a required pick");
            if (!guestChecked) Entry.Info("LAB unknown guest read-only");
            guestChecked = true;
            return;
        }
        if (last != null)
        {
            if (Team.HelpFor(last.Player) == last) return;
            if (last.Request(0)) throw new Exception("Expired pick accepted");
            last = null;
        }
        if (waiting != null && Team.HelpFor(waiting.Player) != waiting)
            throw new Exception("Manual offer expired without a click");
        if (viewer.offered is not { } offer) return;
        if (!Manual || !offer.Required || offer.Request(-1) || offer.Request(offer.Actions.Count))
            throw new Exception("Wrong help mode or invalid index accepted");
        if (waiting == null)
        {
            waiting = offer;
            if (!closed && Team.Current(offer.Player.NetId)!.answers.TryPeek(out var next)
                && now >= next.Started + 5000) throw new Exception("Required pick waited for optional rescue");
        }
        if (offer != waiting) return;
        if (closed && now < openedAt + 5600) return;
        if (!viewer.window.Visible)
        {
            if (viewer.launcher.Text != Locale.T("assist.waiting")) throw new Exception("Missing host hint");
            SettingsProbe.Click(root, "InspectAI");
            return;
        }
        if (viewer.preview == null)
        {
            SettingsProbe.Click(root, "MateCardHelp");
            return;
        }
        if (viewer.previous != "help" || viewer.preview != offer || viewer.helpButton == null) return;
        if (!closed)
        {
            closed = true;
            openedAt = now;
            SettingsProbe.Click(root, "CloseViewer");
            if (offer.Requested.HasValue) throw new Exception("Close was treated as a pick");
            Entry.Info("LAB unknown closed while waiting");
            return;
        }
        var row = Array.FindIndex(offer.Cards, cs => cs.Any(c => c is LabSpark));
        bool confirm = Chain && offer.Actions.Any(a => a.Verb == Verb.ConfirmSelection);
        if (Chain && offer.Cards.SelectMany(cs => cs).Any(c => c is Bash or StrikeIronclad))
            throw new Exception("Vetoed choice in manual page");
        if (Veto ? row >= 0 : row < 0 && !confirm) throw new Exception("Wrong unknown card eligibility");
        if (Veto) row = offer.Actions.ToList().FindIndex(a => a.Source.Object is CardModel);
        if (confirm) row = offer.Actions.ToList().FindIndex(a => a.Verb == Verb.ConfirmSelection);
        if (row < 0) throw new Exception("Missing known alternative");
        if (Shop && (offer.Costs[row] <= 0 || offer.Costs[row] > offer.Player.Gold))
            throw new Exception("Shop price missing or unaffordable");
        SettingsProbe.Click(root, confirm ? "MateHelpConfirm" : "MateHelpPick" + row);
        if (offer.Requested != row || offer.Request(row)) throw new Exception("Duplicate manual answer");
        Entry.Info($"LAB unknown host click player={offer.Player.NetId} waited={now-openedAt} index={offer.Actions[row].Source.Index}");
        last = offer;
        waiting = null;
    }

    [HarmonyPatch(typeof(MerchantInventory), "CreateForNormalMerchant")]
    private static class ShopCard
    {
        static void Postfix(MerchantInventory __result)
        {
            var owner = __result.Player;
            if (!Shop || !Lobby.IsBot(owner.NetId)) return;
            var slot = __result.CardEntries.First(c => c.IsStocked && c.EnoughGold);
            slot.CreationResult = new CardCreationResult(owner.RunState.CreateCard<LabSpark>(owner));
            Entry.Info($"LAB unknown shop price={slot.Cost} player={owner.NetId}");
        }
    }

    [HarmonyPatch(typeof(CardSelectCmd), nameof(CardSelectCmd.FromChooseACardScreen))]
    private static class TempCard
    {
        static void Prefix(Player player, ref IReadOnlyList<CardModel> cards)
        {
            if (!Temp || !Lobby.IsBot(player.NetId)) return;
            var copy = cards.ToArray();
            copy[1] = player.Creature.CombatState!.CreateCard<LabSpark>(player);
            cards = copy;
            Entry.Info($"LAB unknown temporary player={player.NetId}");
        }
    }
}
