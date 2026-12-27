using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;
using SpireHost.Driver;
using static SpireMate.SettingsProbe;

namespace SpireMate;

// Only the driver creates the scenario. Use the real UI, policy and queues.
internal static class PotionProbe
{
    private static string? Scenario => CommandLineHelper.GetValue("scenario");
    internal static bool Keep => Scenario == "potionKeep";
    // Replay the previous save with a different settings file. No fixtures
    // or UI operations may create, remove or replace bottles on this run.
    internal static bool Resume => Scenario == "potionResume";
    internal static bool Enabled => Keep || Scenario == "potions";
    internal static bool Observed => CombatManager.Instance.DebugOnlyGetState()?.RoundNumber >= (Resume ? 2 : 4);

    private static int stage;
    internal static bool Configure(Node root)
    {
        if (Reveal(root)) return false;
        var panel = Find<Control>(root, "MateSettingsPanel");
        Control Search(string id)
        {
            var input = Find<LineEdit>(panel, "MatePotionSearch");
            input.Text = id.ToLowerInvariant();
            input.EmitSignal(LineEdit.SignalName.TextChanged, input.Text);
            return Find<Control>(panel, "MatePotion_" + id);
        }
        switch (stage++)
        {
            case 0:
                Click(panel, "MateSettingsPotions");
                return false;
            case 1:
                Visible(Find<Button>(panel, "MateSettingsPotions"));
                Visible(Find<Control>(panel, "MatePotionPage"));
                Click(panel, "MatePotionNext");
                Click(panel, "MatePotionPrev");
                Select(panel, "MatePotionGroup", 2);
                Click(Search("FOUL_POTION"), "MatePotionReject");
                if (Saved().PotionFor("FOUL_POTION") != PotionRule.Reject) throw new Exception("Reject not persisted");
                Select(panel, "MatePotionGroup", 1);
                return false;
            case 2:
                var row = Find<Control>(panel, "MatePotion_FOUL_POTION");
                foreach (var control in row.GetChildren().OfType<Control>()) Visible(control);
                if (Find<Control>(panel, "MatePotionRows").GetChildCount() != 1 ||
                    !Find<Button>(row, "MatePotionReject").Text.StartsWith("✓"))
                    throw new Exception("Edited potion filter lost the active rule");
                Click(row, "MatePotionAuto");
                if (Saved().AdjustedPotions != 0) throw new Exception("Auto did not remove a rule");
                Select(panel, "MatePotionGroup", 0);
                Click(Search("FOUL_POTION"), "MatePotionKeep");
                Click(panel, "MateSettingsCards");
                return false;
            case 3:
                Click(panel, "MateSettingsPotions");
                Click(panel, "MatePotionResetAll");
                if (Saved().AdjustedPotions != 1) throw new Exception("Potion reset skipped confirmation");
                Click(panel, "MatePotionResetAll");
                if (Saved().AdjustedPotions != 0) throw new Exception("Potion reset failed");
                Click(Search("FOUL_POTION"), Keep ? "MatePotionKeep" : "MatePotionReject");
                if (!Keep)
                {
                    Click(Search("BLOCK_POTION"), "MatePotionKeep");
                    Click(Search("FIRE_POTION"), "MatePotionReject");
                }
                Click(panel, "MateSettingsClose");
                return false;
            default:
                Click(panel, "MateSettingsPotions");
                var saved = Saved();
                if (saved.PotionFor("FOUL_POTION") != (Keep ? PotionRule.Keep : PotionRule.Reject) ||
                    saved.AdjustedPotions != (Keep ? 1 : 3)) throw new Exception("Potion rules did not survive reopening");
                Entry.Info($"LAB potion UI ok rules={saved.AdjustedPotions} language={Locale.Language}");
                Click(panel, "MateSettingsClose");
                return true;
        }
    }

    [HarmonyPatch(typeof(Player), "PopulateStartingInventory")]
    private static class Belt
    {
        static void Postfix(Player __instance)
        {
            if (!Enabled) return;
            bool bot = Lobby.IsBot(__instance.NetId);
            if (Keep && bot)
            {
                var belt = ModelDb.Relic<PotionBelt>().ToMutable();
                belt.FloorAddedToDeck = 1;
                __instance.AddRelicInternal(belt, silent: true);
                __instance.AddToMaxPotionCount(2);
                for (int i = 0; i < 3; ++i) __instance.AddPotionInternal(ModelDb.Potion<FoulPotion>().ToMutable());
            }
            else if (!Keep)
            {
                // Existing AI inventory must obey the host's preferences too.
                if (bot) __instance.AddPotionInternal(ModelDb.Potion<FirePotion>().ToMutable());
                else __instance.AddPotionInternal(ModelDb.Potion<FoulPotion>().ToMutable());
            }
        }
    }

    [HarmonyPatch(typeof(EventModel), "GenerateInitialOptionsWrapper")]
    private static class EventGifts
    {
        static void Postfix(EventModel __instance, ref IReadOnlyList<EventOption> __result)
        {
            if (Scenario != "potions" || __instance is not TabletOfTruth) return;
            var ev = __instance;
            var player = ev.Owner!;
            async Task Resolve()
            {
                if (Lobby.IsBot(player.NetId))
                {
                    if (player.Potions.Any(p => p is FirePotion))
                        throw new Exception("Banned starting potion survived until the event");
                    int before = player.Gold;
                    var veto = new PotionReward(ModelDb.Potion<FoulPotion>().ToMutable(), player);
                    var safe = new PotionReward(ModelDb.Potion<BlockPotion>().ToMutable(), player);
                    await new RewardsSet(player).WithCustomRewards([veto, new GoldReward(7, 7, player), safe]).Offer();
                    if (veto.SuccessfullySelected || !safe.SuccessfullySelected || player.Gold != before + 7)
                        throw new Exception("A banned bottle was taken or an unrelated reward was lost");
                    var required = new PotionReward(ModelDb.Potion<FoulPotion>().ToMutable(), player);
                    await new RewardsSet(player).WithCustomRewards([required]).WithSkippingDisallowed().Offer();
                    if (!required.SuccessfullySelected || !(await PotionCmd.TryToProcure<FoulPotion>(player)).success)
                        throw new Exception("Mandatory or directly gifted bottle not received");
                    Entry.Info($"LAB potion rewards ok seat={player.NetId}");
                }
                ev.SetEventFinished(ev.InitialDescription);
            }
            var entry = __result[0];
            __result = [new EventOption(ev, Resolve, entry.Title, entry.Description, entry.TextKey, [])];
        }
    }

    [HarmonyPatch(typeof(MerchantInventory), "CreateForNormalMerchant")]
    private static class Shop
    {
        static void Postfix(MerchantInventory __result)
        {
            if (Scenario != "potions" || !Lobby.IsBot(__result.Player.NetId)) return;
            if (__result.Player.Potions.Any(p => p is FoulPotion))
                throw new Exception("Banned bottle survived the event");
            var slot = __result.PotionEntries.First(e => e.IsStocked && e.EnoughGold);
            slot.Model = ModelDb.Potion<FirePotion>().ToMutable();
            Entry.Info($"LAB potion shop stocked seat={__result.Player.NetId} price={slot.Cost}");
        }
    }

    [HarmonyPatch(typeof(Team), "Query")]
    private static class ShopChoices
    {
        static void Prefix(Decision d)
        {
            if (Scenario != "potions" || d.Kind != DecisionKind.Shop) return;
            if (d.Actions.Any(a => a.Source.Object is MerchantPotionEntry { Model: FirePotion }))
                throw new Exception("Banned purchase reached the shop selector");
            Entry.Info("LAB potion shop filtered");
        }
    }

    [HarmonyPatch(typeof(CombatManager), "SetupPlayerTurn")]
    private static class Gift
    {
        static void Postfix(Player player, ref Task __result)
        {
            if (Scenario == "potions" && Lobby.IsBot(player.NetId)) __result = After(__result, player);
        }

        static async Task After(Task setup, Player player)
        {
            await setup;
            if (player.PlayerCombatState?.TurnNumber != 1) return;
            if (!(await PotionCmd.TryToProcure<FoulPotion>(player)).success)
                throw new Exception("No room for combat gift");
            Entry.Info($"LAB potion combat gift seat={player.NetId}");
        }
    }

    internal static void Verify(RunState run)
    {
        foreach (var p in run.Players)
        {
            bool bot = Lobby.IsBot(p.NetId);
            int foul = p.Potions.Count(potion => potion is FoulPotion);
            int expected = bot ? (Keep ? 3 : 0) : (Scenario == "potions" ? 1 : 0);
            if (foul != expected || Scenario == "potions" && bot &&
                (p.Potions.Any(potion => potion is FirePotion) || !p.Potions.Any(potion => potion is BlockPotion)))
                throw new Exception($"Unexpected belt player={p.NetId} foul={foul}");
            Entry.Info($"LAB potion verified seat={p.NetId} bot={bot} foul={foul}");
        }
    }
}
