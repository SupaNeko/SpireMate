using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using SpireHost.Driver;

namespace SpireMate;

internal sealed partial class Team
{
    private const ulong OfferHelpAfterMs = 5000;

    // The viewer only holds an offer. A click does not send a packet or take
    // ownership of an action. The next decision tick validates the offer again.
    internal sealed class CardHelp(Player player, uint id, AbstractModel? source, string? instruction,
        LegalAction[] actions, bool required, string? heading = null)
    {
        internal Player Player { get; } = player;
        internal uint Id { get; } = id;
        internal AbstractModel? Source { get; } = source;
        internal string? Instruction { get; } = instruction;
        internal IReadOnlyList<LegalAction> Actions { get; } = actions;
        internal bool Required { get; } = required;
        internal string? Heading { get; } = heading;
        internal CardModel[][] Cards { get; } = actions.Select(a => PreviewCards(a, player)).ToArray();
        internal int[] Costs { get; } = actions.Select(Cost).ToArray();
        internal int? Requested { get; private set; }

        private static int Cost(LegalAction action) =>
            action.Source.Object is MerchantEntry item ? item.Cost : -1;

        internal bool Request(int row)
        {
            if ((uint)row >= Actions.Count || Requested.HasValue || HelpFor(Player) != this) return false;
            Requested = row;
            return true;
        }

        internal bool Matches(IReadOnlyList<LegalAction> current)
        {
            if (Actions.Count != current.Count) return false;
            for (int i = 0; i < current.Count; i++)
            {
                var before = Actions[i];
                var after = current[i];
                if (before.Verb != after.Verb || before.Seat != after.Seat ||
                    before.Source.Index != after.Source.Index || !ReferenceEquals(before.Source.Object, after.Source.Object))
                    return false;
                if (Costs[i] != Cost(after)) return false;
                if (before.Source.Object is CardModel) continue;
                var cards = PreviewCards(after, Player);
                // Some vanilla hover tips recreate an equivalent preview on
                // every read. Real cards, shop slots and bundles use identity.
                if (before.Source.Object is MegaCrit.Sts2.Core.Events.EventOption or RelicModel or
                    MerchantRelicEntry or MegaCrit.Sts2.Core.Rewards.RelicReward)
                {
                    if (!Cards[i].Select(c => (c.Id, c.CurrentUpgradeLevel)).SequenceEqual(
                        cards.Select(c => (c.Id, c.CurrentUpgradeLevel)))) return false;
                }
                else if (!Cards[i].SequenceEqual(cards, ReferenceEqualityComparer.Instance)) return false;
            }
            return true;
        }
    }

    // No request handler exists on the network. Only the host owns active
    // teams, including in an offline room. Never instantiate a team from UI.
    internal static CardHelp? HelpFor(Player player)
    {
        foreach (var team in active)
        {
            if (team.Bot != player) continue;
            if (team.answers.TryPeek(out var next))
                return next.Help is { } help && team.LiveChoice(next) && help.Id == next.Id ? help : null;
            return team.menuHelp != null && team.LiveRoom(team.room) ? team.menuHelp : null;
        }
        return null;
    }

    private bool LiveChoice(PendingChoice next) =>
        !next.Waiting.IsCompleted && next.Sync == Manager.PlayerChoiceSynchronizer && LiveRoom(next.Room);

    private bool LiveRoom(AbstractRoom? current) =>
        current == Run.CurrentRoom && Run.CurrentRoom != null && Manager.DebugOnlyGetState() == Run &&
        Manager.NetService == Host && Host.IsConnected && !Host.IsGameLoading && !Manager.IsGameOver &&
        Manager.RunLobby?.PlayerIds.Contains(Bot.NetId) == true;

    private Phrase ChoiceLabel(Phrase text) =>
        answers.TryPeek(out var next) && next.Assisted ? M("assist.record", text) : text;

    private static bool SameCards(Prompt prompt, CardSelectContext ctx)
    {
        // Pile choices use the actual card instances. Only offer a selection
        // while those instances still belong to the same player's pile.
        CardPile? pile = ctx.Kind switch
        {
            CardSelectKind.Hand or CardSelectKind.HandDiscard or CardSelectKind.HandUpgrade =>
                ctx.Player.PlayerCombatState?.Hand,
            CardSelectKind.CombatPile => prompt.Args.OfType<CardPile>().FirstOrDefault(),
            CardSelectKind.DeckGeneric or CardSelectKind.DeckUpgrade or CardSelectKind.DeckRemoval or
                CardSelectKind.DeckTransform or CardSelectKind.DeckEnchant => ctx.Player.Deck,
            _ => null
        };
        if (pile != null)
            return ctx.Options.All(card => card.Owner == ctx.Player && card.Pile == pile);

        // These commands return indices into a specific list. Do not present
        // an index from a previous page, even if titles happen to match.
        IEnumerable<CardModel>? cards = prompt.Kind switch
        {
            "FromChooseACardScreen" or "FromSimpleGrid" => prompt.Args.OfType<IReadOnlyList<CardModel>>().FirstOrDefault(),
            "FromSimpleGridForRewards" => prompt.Args.OfType<List<CardCreationResult>>().FirstOrDefault()?.Select(c => c.Card),
            _ => null
        };
        return cards != null && ctx.Options.SequenceEqual(cards, ReferenceEqualityComparer.Instance);
    }

    private static string? Instruction(CardSelectContext? selection)
    {
        if (selection == null) return null;
        try
        {
            if (selection.Prefs?.Prompt is { } prompt) return Caption.Plain(prompt.GetFormattedText());
        }
        catch (Exception) { /* Missing text must not block a selection. */ }
        return selection.Kind switch
        {
            CardSelectKind.HandDiscard => Locale.T("log.chooseDiscard", "").Trim(),
            CardSelectKind.HandUpgrade => Locale.T("log.chooseUpgrade", "").Trim(),
            _ => null
        };
    }

    private bool Supported(PendingChoice next, Decision d)
    {
        if (d.Context is CardRewardContext reward)
            return reward.Reward == next.Prompt.Owner && reward.Reward.Player == Bot;
        return d.Context is CardSelectContext ctx && ctx == next.Prompt.Selection && ctx.Player == Bot &&
            (next.RequiresHost || ctx is { RawMax: 1, MaxSelect: 1, Picked.Count: 0 }) && SameCards(next.Prompt, ctx);
    }

    private bool TryHostPick(Decision d, out LegalAction? picked)
    {
        picked = null;
        if (!answers.TryPeek(out var next)) return false;
        // Base the gate on the whole prompt. After the first pick a modded card
        // may no longer appear among the remaining options of a multi-select.
        if (!next.RequiresHost && VoteSettings.Local.HostPicksUnknown)
            next.RequiresHost = d.Context switch
            {
                CardRewardContext r => r.Options.Any(c => UnknownCard(c.Card)),
                CardSelectContext s => s.Options.Any(UnknownCard),
                _ => false
            };
        if (!next.RequiresHost && Godot.Time.GetTicksMsec() < next.Started + OfferHelpAfterMs) return false;
        try { return CheckHostPick(next, d, out picked); }
        catch (Exception e)
        {
            // Only an optional rescue may resume automatic scoring on error.
            // A required offer is rebuilt on the next tick.
            next.Help = null;
            Entry.Error(e);
            return next.RequiresHost;
        }
    }

    private bool CheckHostPick(PendingChoice next, Decision d, out LegalAction? picked)
    {
        picked = null;
        // A true result with no pick suspends this decision. In particular,
        // closing the inspector never consents to an automatic answer.
        if (!LiveChoice(next))
        {
            next.Help = null;
            return next.RequiresHost;
        }
        if (!Supported(next, d))
        {
            next.Help = null;
            // A live pile or list may have changed while the host was
            // reading it. Rebuild from the current source, never reuse a
            // stale row or silently hand the choice back to the policy.
            if (next.RequiresHost && d.Context is CardSelectContext)
                next.Prompt.Selection = null;
            return next.RequiresHost;
        }
        var legal = d.Actions.Where(a => a.Seat == Seat && a.Verb switch
        {
            Verb.SelectCard or Verb.PickOfferCard => a.Source.Object is CardModel,
            Verb.Skip => d.Context is CardSelectContext { MinSelect: 0 },
            Verb.ConfirmSelection => d.Context is CardSelectContext s && s.Picked.Count >= s.MinSelect,
            Verb.ChooseOption => d.Context is CardRewardContext r && a.Source.Object is CardRewardAlternative alt &&
                (alt.OptionId is "SKIP" or "Skip" ? r.Reward.CanSkip : next.RequiresHost),
            _ => false
        }).ToArray();
        if (legal.Length == 0)
        {
            next.Help = null;
            return next.RequiresHost;
        }
        if (next.Help == null || !next.Help.Matches(legal))
        {
            var ctx = next.Prompt.Args.OfType<PlayerChoiceContext>().FirstOrDefault();
            AbstractModel? source = ctx?.LastInvolvedModel ?? (ctx as HookPlayerChoiceContext)?.Source ??
                next.Prompt.Selection?.SourceModel;
            if (source == null && Run.CurrentRoom is EventRoom) source = Manager.EventSynchronizer.GetEventForPlayer(Bot);
            var instruction = Instruction(next.Prompt.Selection);
            if (next.Prompt.Selection is { MaxSelect: > 1 } many)
                instruction = (instruction + " " + Locale.T("assist.progress", many.Picked.Count.ToString(),
                    many.MinSelect.ToString(), many.MaxSelect.ToString())).Trim();
            next.Help = new(Bot, next.Id, source, instruction, legal, next.RequiresHost);
            Entry.Info($"Card help available player={Bot.NetId} id={next.Id} prompt={next.Prompt.Kind} source={source?.Id.Entry} choices={legal.Length}");
            return next.RequiresHost;
        }
        if (next.Help.Requested is not { } row) return next.RequiresHost;
        policy?.InvalidateCardChoice();
        picked = legal[row];
        next.Assisted = true;
        next.Help = null;
        return true;
    }
}
