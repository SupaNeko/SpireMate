using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rewards;
using SpireHost.Driver;
using static SpireMate.Caption;

namespace SpireMate;

internal sealed partial class Inspector
{
    private readonly VBoxContainer helpSlot;
    private Button? helpButton;
    private Team.CardHelp? offered, preview;
    private string? helpLanguage;
    private bool wasPreviewing;

    // Closing the viewer leaves a required prompt pending on its own seat.
    // A new offer never replaces selectable cards under the user's pointer.
    private void UpdateHelp()
    {
        if (preview != null && Team.HelpFor(preview.Player) != preview)
        {
            preview = null;
            Refresh();
        }
        var next = Team.HelpFor(bots[index]);
        if (next?.Required != true)
            foreach (var bot in bots)
                if (Team.HelpFor(bot) is { } waiting)
                {
                    if (waiting.Required) { next = waiting; break; }
                    next ??= waiting;
                }
        bool viewing = preview != null;
        if (offered == next && helpLanguage == Locale.Language && wasPreviewing == viewing) return;
        bool restyle = (next == null) != (offered == null);
        offered = next;
        helpLanguage = Locale.Language;
        wasPreviewing = viewing;
        access.Text = Locale.T(viewing ? "assist.host" : "view.readOnly");
        launcher.Text = Locale.T(next == null ? "view.open" : next.Required ? "assist.waiting" : "assist.open");
        if (restyle) Ui.Style(launcher, next != null, 17);
        launcher.TooltipText = Locale.T("view.openTip");
        helpSlot.Visible = next != null;
        if (next == null) return;

        if (helpButton == null)
        {
            helpButton = Ui.Button("", () =>
            {
                if (preview != null) { preview = null; Refresh(); }
                else if (offered != null) PreviewHelp(offered);
            }, 17, true).Into(helpSlot);
            helpButton.Name = "MateCardHelp";
            helpButton.ClipText = true;
            helpButton.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        }
        string call = Locale.T(next.Required ? "assist.request" : "assist.invite", Journal.Name(next.Player.NetId));
        launcher.TooltipText = call;
        helpButton.Text = viewing ? Locale.T(preview!.Required ? "assist.return" : "assist.back") : call;
        helpButton.TooltipText = Locale.T((preview ?? next).Required ? "assist.required" : "assist.hint");
    }

    private void PreviewHelp(Team.CardHelp offer)
    {
        int slot = Array.IndexOf(bots, offer.Player);
        if (slot < 0 || Team.HelpFor(offer.Player) != offer) return;
        if (index != slot) Switch(slot, page);
        preview = offer;
        Refresh();
    }

    private void ShowCards(Team.CardHelp offer)
    {
        string source = offer.Source == null ? Locale.T(offer.Heading ?? "timeout.cards") : Title(offer.Source);
        Paragraph(body, Locale.T("assist.title", Journal.Name(offer.Player.NetId), source), Ui.Gold, 20);
        if (!string.IsNullOrWhiteSpace(offer.Instruction)) Paragraph(body, offer.Instruction, Ui.Teal, 18);
        Paragraph(body, Locale.T(offer.Required ? "assist.required" : "assist.hint"), offer.Required ? Ui.Gold : Ui.Muted, 16);
        for (int i = 0; i < offer.Actions.Count; i++)
        {
            int row = i;
            void Select()
            {
                if (preview != offer || !window.IsVisibleInTree() || bots[index] != offer.Player ||
                    !offer.Request(row)) return;
                foreach (var button in body.FindChildren("*", "Button", true, false))
                    ((Button)button).Disabled = true;
            }
            var action = offer.Actions[row];
            string label = OptionLabel(action, offer.Costs[row], offer.Source);
            bool skip = action.Verb is Verb.Skip or Verb.Proceed ||
                action.Source.Object is CardRewardAlternative { OptionId: "Skip" or "SKIP" };
            if (skip || action.Verb == Verb.ConfirmSelection)
            {
                var button = Ui.Button(label, Select, 17).Into(body);
                button.Name = skip ? "MateHelpSkip" : "MateHelpConfirm";
                continue;
            }

            var tile = Ui.Row(Ui.Panel(body, Ui.Slate, Ui.Edge, 12, 9), 12);
            var cards = offer.Cards[row];
            if (cards.Length == 1) Picture(tile, () => cards[0].Portrait, 78, 56);
            var copy = Ui.Column(tile, 4);
            copy.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            if (label.Length > 0) Paragraph(copy, label, Ui.White, 18);
            if (action.Source.Object is EventOption ev)
            {
                try { Paragraph(copy, EventText(ev.Description, offer.Source), Ui.Muted, 16); }
                catch (Exception) { /* A missing translation cannot hide an action. */ }
            }
            foreach (var card in cards)
            {
                bool unknown = offer.Required && Team.UnknownCard(card);
                string name = Title(card);
                Paragraph(copy, unknown ? Locale.T("assist.unknown", name) : name, unknown ? Ui.Teal : Ui.White, 18);
                try
                {
                    Paragraph(copy, Plain(card.GetDescriptionForPile(card.Pile?.Type ?? PileType.None)), Ui.Muted, 16);
                }
                catch (Exception) { /* Third-party cards can be missing tooltips. */ }
            }
            var pick = Ui.Button(Locale.T(action.Source.Object is MerchantEntry ? "assist.buy" :
                action.Source.Object is CardModel ? "assist.pick" : "assist.select"), Select, 17, true).Into(tile);
            pick.Name = "MateHelpPick" + row;
            pick.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            pick.TooltipText = label.Length == 0 && cards.Length > 0 ? Title(cards[0]) : label;
        }
    }

    // Unlike a local event screen, the remote seat's option has not had its
    // event variables attached. Render a private copy without changing gameplay.
    private static string EventText(LocString text, AbstractModel? source)
    {
        var display = new LocString(text.LocTable, text.LocEntryKey);
        if (source is EventModel ev) ev.DynamicVars.AddTo(display);
        display.AddVariablesFrom(text);
        return Plain(display.GetFormattedText());
    }

    private static string OptionLabel(LegalAction action, int cost, AbstractModel? source)
    {
        if (action.Verb == Verb.ConfirmSelection) return Locale.T("assist.confirm");
        if (action.Verb == Verb.Proceed && cost == -1) return Locale.T("assist.leave");
        if (action.Verb == Verb.Skip) return Locale.T("log.skip");
        try
        {
            var label = action.Source.Object switch
            {
                CardRewardAlternative alt => Plain(alt.Title.GetFormattedText()),
                EventOption ev => EventText(ev.Title, source),
                RestSiteOption rest => Plain(rest.Title.GetFormattedText()),
                MerchantPotionEntry potion => Title(potion.Model),
                MerchantRelicEntry relic => Title(relic.Model),
                MerchantCardRemovalEntry => Locale.T("log.removeService"),
                RelicReward reward => Title(reward.Relic),
                RelicModel relic => Title(relic),
                IReadOnlyList<CardModel> => Locale.T("assist.bundleNumber", action.Source.Index + 1),
                _ => ""
            };
            return cost < 0 ? label : (label + "  " + Locale.T("assist.cost", cost)).TrimStart();
        }
        catch (Exception)
        {
            return action.Source.Object is CardRewardAlternative alt ? alt.OptionId :
                Locale.T("assist.option", action.Source.Index + 1);
        }
    }
}
