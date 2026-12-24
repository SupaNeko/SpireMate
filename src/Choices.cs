using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using SpireHost.Driver;

namespace SpireMate;

internal sealed partial class Team
{
    // Capture the public options at the actual async selection boundary. A human can have a
    // simultaneous prompt, so never install a global selector or assume the latest screen is ours.
    private sealed record Prompt(string Kind, object? Owner, object[] Args)
    {
        internal SpireHost.Driver.CardSelectContext? Selection;
    }
    private static readonly AsyncLocal<Prompt?> pending = new();
    private sealed class PendingChoice(uint id, Prompt prompt, Task<PlayerChoiceResult> waiting,
        PlayerChoiceSynchronizer sync, AbstractRoom? room)
    {
        internal readonly uint Id = id;
        internal readonly Prompt Prompt = prompt;
        internal readonly Task<PlayerChoiceResult> Waiting = waiting;
        internal readonly PlayerChoiceSynchronizer Sync = sync;
        internal readonly AbstractRoom? Room = room;
        internal readonly ulong Started = Godot.Time.GetTicksMsec();
        internal CardHelp? Help;
        internal bool Assisted;
        internal bool RequiresHost;
    }
    private readonly Queue<PendingChoice> answers = new();
    private readonly Dictionary<uint, Prompt> prompts = new();

    // Read late-bound list arguments directly. Harmony's __args is a snapshot
    // from before other prefixes and can even restore an old list over a mod's
    // ref replacement. Use it only on the remaining, list-free commands.
    private static bool ListInput(MethodBase method) => method.Name is
        "FromChooseACardScreen" or "FromSimpleGrid" or "FromSimpleGridForRewards" ||
        method.Name == "FromDeckForEnchantment" && method.GetParameters()[0].ParameterType != typeof(Player);

    [HarmonyPatch]
    private static class CardLists
    {
        static IEnumerable<MethodBase> TargetMethods() => typeof(CardSelectCmd)
            .GetMethods(BindingFlags.Public | BindingFlags.Static).Where(ListInput);
        [HarmonyPriority(Priority.Last)]
        static void Prefix(MethodBase __originalMethod, object __0, object __1, object __2, object __3, out Prompt? __state)
        {
            __state = pending.Value;
            if (Running) pending.Value = new(__originalMethod.Name, null, [__0, __1, __2, __3]);
        }
        static void Finalizer(Prompt? __state) => pending.Value = __state;
    }

    [HarmonyPatch(typeof(CardSelectCmd), nameof(CardSelectCmd.FromChooseABundleScreen))]
    private static class BundleList
    {
        [HarmonyPriority(Priority.Last)]
        static void Prefix(Player player, IReadOnlyList<IReadOnlyList<CardModel>> bundles,
#if STS2_BETA
            bool canSkip,
#endif
            out Prompt? __state)
        {
            __state = pending.Value;
#if !STS2_BETA
            const bool canSkip = false;
#endif
            if (Running) pending.Value = new(nameof(CardSelectCmd.FromChooseABundleScreen), null, [player, bundles, canSkip]);
        }
        static void Finalizer(Prompt? __state) => pending.Value = __state;
    }

    [HarmonyPatch]
    private static class PromptScope
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var method in typeof(CardSelectCmd).GetMethods(BindingFlags.Public | BindingFlags.Static))
                if (method.Name.StartsWith("From") && typeof(Task).IsAssignableFrom(method.ReturnType) &&
                    !ListInput(method) && method.Name != nameof(CardSelectCmd.FromChooseABundleScreen)) yield return method;
            yield return AccessTools.Method(typeof(RelicSelectCmd), nameof(RelicSelectCmd.FromChooseARelicScreen));
            yield return AccessTools.Method(typeof(CardReward), "OnSelect");
            yield return AccessTools.Method(typeof(MendRestSiteOption), nameof(MendRestSiteOption.OnSelect));
        }

        [HarmonyPriority(Priority.Last)]
        static void Prefix(MethodBase __originalMethod, object? __instance, object[] __args, out Prompt? __state)
        {
            __state = pending.Value;
            if (!Running) return;
            var name = (__state?.Kind, __originalMethod.Name) switch
            {
                ("FromHandForDiscard", "FromHand") => "FromHandForDiscard",
                ("FromDeckForRemoval", "FromDeckGeneric") => "FromDeckForRemoval",
                _ => __originalMethod.Name
            };
            pending.Value = new(name, __instance, __args);
        }
        static void Finalizer(Prompt? __state) => pending.Value = __state;
    }

    [HarmonyPatch(typeof(PlayerChoiceSynchronizer), nameof(PlayerChoiceSynchronizer.ReserveChoiceId))]
    private static class Remember
    {
        static void Postfix(Player player, uint __result)
        {
            if (Current(player.NetId) is { } team && pending.Value is { } prompt)
                team.prompts[__result] = prompt;
        }
    }

    [HarmonyPatch(typeof(PlayerChoiceSynchronizer), nameof(PlayerChoiceSynchronizer.WaitForRemoteChoice))]
    private static class Answer
    {
        static void Postfix(PlayerChoiceSynchronizer __instance, Player player, uint choiceId, Task<PlayerChoiceResult> __result)
        {
            if (Current(player.NetId) is not { } team || team.Bot != player || __instance != Manager.PlayerChoiceSynchronizer) return;
            team.prompts.Remove(choiceId, out var prompt);
            if (__result.IsCompleted || team.answers.Any(a => a.Id == choiceId && a.Sync == __instance)) return;
            prompt ??= pending.Value;
            if (prompt == null)
            {
                Entry.Info($"Unidentified prompt {choiceId} player={player.NetId} " +
                    $"room={team.Run.CurrentRoom?.GetType().FullName} model={team.Run.CurrentRoom?.ModelId}");
                return;
            }
            // A newly opened nested prompt invalidates any earlier room click.
            team.menuHelp = null;
            team.menuOwner = null;
            team.answers.Enqueue(new(choiceId, prompt, __result, __instance, team.Run.CurrentRoom));
        }
    }

    private bool DrainChoices()
    {
        if (!answers.TryPeek(out var next)) return false;
        // Another resolver may have supplied the answer before our turn. Never
        // broadcast a second reply to an already completed or replaced wait.
        if (next.Waiting.IsCompleted || next.Sync != Manager.PlayerChoiceSynchronizer)
        {
            answers.Dequeue();
            policy?.InvalidateCardChoice();
            return true;
        }
        PlayerChoiceResult? choice;
        if (next.Prompt.Owner is CardReward reward)
        {
            if (!Offer(reward, out var index)) return true;
            RecordOffer(reward, index);
            choice = PlayerChoiceResult.FromIndex(index);
        }
        else choice = Select(next.Prompt);
        if (choice == null) return true;
        var message = new PlayerChoiceMessage { choiceId = next.Id, result = choice.ToNetData() };
        answers.Dequeue();
        Entry.Info($"Choice {next.Id} {next.Prompt.Owner?.GetType().Name ?? next.Prompt.Kind}: {choice}" +
            (next.Assisted ? $" assisted player={Bot.NetId}" : ""));
        Send(message);
        nextThink = Godot.Time.GetTicksMsec() + 350;
        return true;
    }

    internal static int CardRank(CardModel card)
    {
        var rank = card.Rarity switch { CardRarity.Rare => 60, CardRarity.Uncommon => 42, CardRarity.Common => 30,
            CardRarity.Ancient => 68, CardRarity.Basic => 14, CardRarity.Curse => -90, CardRarity.Status => -75, _ => 21 };
        if (card.Id.Entry.StartsWith("STRIKE_")) rank -= 5;
        if (card.Id.Entry is "BASH" or "NEUTRALIZE" or "ZAP" or "UNLEASH" or "DEBRIS") rank += 23;
        if (card.Type == CardType.Power) rank += 6;
        if (card.TargetType == TargetType.AnyAlly) rank += 7;
        return rank + card.CurrentUpgradeLevel * 8;
    }

    private PlayerChoiceResult? Select(Prompt prompt)
    {
        var args = prompt.Args;
        if (prompt.Owner is MendRestSiteOption)
        {
            var ally = Run.Players.Where(p => p != Bot).OrderBy(p => (double)p.Creature.CurrentHp / p.Creature.MaxHp).First();
            Note(M("log.mend", Caption.PlayerName(ally)));
            return PlayerChoiceResult.FromPlayerId(ally.NetId);
        }
        if (prompt.Kind == "FromChooseARelicScreen")
        {
            var items = args.OfType<IReadOnlyList<RelicModel>>().First();
            var actions = items.Select((r, i) => MenuAction(Verb.ChooseOption, GameRef.OfTreasureRelic(r, i))).ToList();
            if (!PickGroup(actions, i => RelicScore(items[i]), "timeout.treasure", out int best)) return null;
            if (best >= 0) Note(ChoiceLabel(M("log.relic", Title(items[best]))));
            return PlayerChoiceResult.FromIndex(best);
        }
        if (prompt.Kind == "FromChooseABundleScreen")
        {
            var packs = args.OfType<IReadOnlyList<IReadOnlyList<CardModel>>>().First();
            var actions = packs.Select((p, i) => MenuAction(Verb.SelectCard, GameRef.OfBundle(p, i))).ToList();
            if (args.OfType<bool>().FirstOrDefault()) actions.Add(MenuAction(Verb.Skip, GameRef.None));
            bool permanent = !MegaCrit.Sts2.Core.Combat.CombatManager.Instance.IsInProgress;
            if (!PickGroup(actions, i => packs[i].Sum(CardRank), "assist.bundle", out int best, permanent)) return null;
            if (best >= 0) Note(ChoiceLabel(ExplainVeto(M("log.bundle", Phrase.List(packs[best].Select(c => Title(c)))),
                permanent && packs[best].Any(Vetoed))));
            else Note(ChoiceLabel(M("log.skip")));
            return PlayerChoiceResult.FromIndex(best);
        }
        return ChooseCards(prompt);
    }

    private bool PickGroup(List<LegalAction> actions, Func<int, int> rank, string heading, out int index,
        bool permanent = true)
    {
        index = -1;
        if (actions.Count == 0) return true;
        var next = answers.Peek();
        next.RequiresHost |= FilterGains(actions, permanent);
        if (!next.RequiresHost)
        {
            index = actions.Where(a => a.Verb != Verb.Skip).Select(a => a.Source.Index)
                .OrderByDescending(rank).FirstOrDefault(-1);
            return true;
        }
        if (!LiveChoice(next)) return false;
        if (next.Help == null || !next.Help.Matches(actions))
            next.Help = new(Bot, next.Id, null, null, actions.ToArray(), true, heading);
        if (next.Help.Requested is not { } row) return false;
        index = actions[row].Source.Index;
        next.Assisted = true;
        next.Help = null;
        return true;
    }
}
