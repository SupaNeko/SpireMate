using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using SpireHost.Driver;

namespace SpireMate;

// The driver injects a stuck inference only on the worker. The shipped clock,
// retry counter, cancellation and network/choice handlers remain untouched.
internal static class TimeoutProbe
{
    internal static bool Enabled => CommandLineHelper.GetValue("scenario") is "timeout" or "timeoutFast" or "timeoutLoad";
    internal static bool Rooms => CommandLineHelper.GetValue("scenario") == "retryRooms";
    private sealed record Fault(int Floor, bool Stall);
    private static readonly ConcurrentDictionary<Policy, Fault> faults = new();
    private static readonly Dictionary<Policy, object> previous = new();
    private static readonly HashSet<(int floor, ulong seat)> bubbles = new();
    private static ulong release;
    private static readonly HashSet<(Policy, DecisionKind)> roomsDone = new();
    private static readonly ConcurrentDictionary<Policy, DecisionKind> roomsActive = new();
    private static readonly Dictionary<Policy, int> loads = new();

    // Fault four model starts, including initialization before first inference.
    [HarmonyPatch(typeof(Policy), "StartLoad")]
    private static class Loads
    {
        static bool Prefix(Policy __instance, ref System.Threading.Tasks.Task<(Neural.Actor, SpireHost.Obs.Encoding.ObsEncoder)> __result)
        {
            if (CommandLineHelper.GetValue("scenario") != "timeoutLoad") return true;
            int count = loads.GetValueOrDefault(__instance);
            if (count >= 4) return true;
            loads[__instance] = count + 1;
            __result = System.Threading.Tasks.Task.FromException<(Neural.Actor, SpireHost.Obs.Encoding.ObsEncoder)>(
                new TimeoutException("LAB forced model load timeout"));
            return false;
        }
    }

    [HarmonyPatch(typeof(Policy), nameof(Policy.TryChoose))]
    private static class RetryRooms
    {
        internal static void Prefix(Policy __instance, Decision decision)
        {
            if (!Rooms) return;
            if (roomsDone.Contains((__instance, decision.Kind))) roomsActive.TryRemove(__instance, out _);
            else roomsActive[__instance] = decision.Kind;
        }

        internal static void Postfix(Policy __instance, Decision decision, bool __result, int row)
        {
            if (!Rooms || !__result || !roomsDone.Add((__instance, decision.Kind))) return;
            bool exhausted = decision.Kind == DecisionKind.Combat;
            if (__instance.LastTimedOut != exhausted || (row < 0) != exhausted || __instance.Disabled)
                throw new Exception("Wrong retry outcome " + decision.Kind);
            Entry.Info($"LAB rooms kind={decision.Kind} retries={__instance.retry.Retries} exhausted={exhausted}");
        }
    }

    [HarmonyPatch(typeof(Policy), nameof(Policy.TryScores))]
    private static class RetryJoint
    {
        static void Prefix(Policy __instance, Decision decision) => RetryRooms.Prefix(__instance, decision);
        static void Postfix(Policy __instance, Decision decision, bool __result, float[]? scores) =>
            RetryRooms.Postfix(__instance, decision, __result, scores == null ? -1 : 0);
    }

    [HarmonyPatch(typeof(Policy), nameof(Policy.TryChoose))]
    private static class Decisions
    {
        static void Prefix(Policy __instance, Decision decision)
        {
            if (!Enabled) return;
            if (decision.Kind != DecisionKind.Event) { faults.TryRemove(__instance, out _); return; }
            int floor = RunManager.Instance.DebugOnlyGetState()!.ActFloor;
            faults[__instance] = new(floor, floor == 1 && CommandLineHelper.GetValue("scenario") == "timeout");
        }

        static void Postfix(Policy __instance, Decision decision, int row, bool __result)
        {
            if (!Enabled || !__result || decision.Kind != DecisionKind.Event ||
                !faults.TryGetValue(__instance, out var fault)) return;
            if (__instance.Disabled) throw new Exception("Timeout disabled model");
            if (fault.Floor is 1 or 3)
            {
                if (!__instance.LastTimedOut || row >= 0 || !__instance.reload || __instance.retry.Retries != 3)
                    throw new Exception("Faulted request returned an answer");
                previous[__instance] = __instance.loading.IsCompletedSuccessfully ? __instance.loading.Result.Encoder : new object();
                Entry.Info($"LAB exhausted floor={fault.Floor} retries={__instance.retry.Retries}");
            }
            else
            {
                if (row < 0 || __instance.LastTimedOut || __instance.reload || !__instance.loading.IsCompletedSuccessfully)
                    throw new Exception("Policy could not recover");
                if (!previous.Remove(__instance, out var old)) return;
                if (ReferenceEquals(old, __instance.loading.Result.Encoder))
                    throw new Exception("A timed-out encoder was reused");
                Entry.Info($"LAB recovered floor={fault.Floor} retries={__instance.retry.Retries}");
            }
        }
    }

    [HarmonyPatch(typeof(Policy), "Predict")]
    private static class Block
    {
        static bool Prefix(Policy __instance, CancellationToken token, ref float[] __result)
        {
            if (roomsActive.TryGetValue(__instance, out var kind) &&
                (kind == DecisionKind.Combat || __instance.retry.Retries == 0))
                throw new TimeoutException("LAB forced " + kind);
            if (!faults.TryGetValue(__instance, out var fault)) return true;
            if (fault.Stall)
            {
                while (!token.IsCancellationRequested) Thread.Sleep(10);
                // Deliberately finish late. This result must never be applied.
                __result = [-1, 1000];
                return false;
            }
            if (fault.Floor is 1 or 3 || fault.Floor == 4 && __instance.retry.Retries < 2)
                throw new TimeoutException("LAB forced worker timeout");
            return true;
        }
    }

    internal static bool HoldHost(int floor, ulong player, ulong now)
    {
        if (floor is not (1 or 3) || player != 1) return false;
        int count = int.Parse(CommandLineHelper.GetValue("mates")!);
        if (bubbles.Count(b => b.floor == floor) < count || inspecting != null) return true;
        if (floor == 3) return false;
        if (release == 0) release = now + 3500;
        return now < release;
    }

    internal static int HumanChoice(int floor, EventModel ev, int fallback)
    {
        if (ev.CurrentOptions.Count < 2) return fallback;
        int pick = floor == 1 ? (ev.CurrentOptions[1].TextKey.EndsWith("REACH_DEEPER_1", StringComparison.Ordinal) ? 1 : 0) : 1;
        if (ev.Owner!.NetId != 1 && floor is 1 or 3) pick = 0; // Guest deliberately disagrees with the host.
        Entry.Info($"LAB human floor={floor} event={ev.Id.Entry} option={ev.CurrentOptions[pick].TextKey}");
        return pick;
    }

    internal static void CheckRestoredHistory()
    {
        // A bubble stays attached (hidden) after it is first displayed. The
        // loaded inspector should never have created one from saved records.
        if (Inspector.instance == null || Inspector.instance.bubble != null || Journal.NextAlert() != null)
            throw new Exception("Old timeout popup replayed on load or inspector missing");
        int count = Journal.Lines.Count(n => n.Kind == Journal.Adventure &&
            n.Payload?.Contains("\"timeout.follow\"", StringComparison.Ordinal) == true);
        if (count != 2 * int.Parse(CommandLineHelper.GetValue("mates")!))
            throw new Exception("Missing timeout history after loading");
        Entry.Info($"LAB timeout history restored={count} popups=0");
    }

    internal static void CheckBubble()
    {
        if (NRun.Instance is not { } root) return;
        if (inspecting is { } notice)
        {
            var content = SettingsProbe.Find<Control>(root, "InspectorContent");
            if (!content.FindChildren("*", "Label", true, false).OfType<Label>()
                .Any(label => label.IsVisibleInTree() && label.Text == notice.Display)) return;
            Entry.Info($"LAB F8 verified floor={notice.Floor} player={notice.Id}");
            SettingsProbe.Click(root, "CloseViewer");
            inspecting = null;
        }
        if (root.FindChild("MateTimeoutBubble", true, false) is not Control bubble || !bubble.IsVisibleInTree() ||
            Inspector.instance?.alert is not { } alert || bubbles.Contains((alert.Floor, alert.Id))) return;
        var label = SettingsProbe.Find<Label>(bubble, "MateTimeoutMessage");
        if (bubble.Size.X <= 0 || label.Size.X <= 0) return;
        if (!new Rect2(Vector2.Zero, root.GetViewportRect().Size).Encloses(bubble.GetGlobalRect()) ||
            bubble.MouseFilter != Control.MouseFilterEnum.Ignore || label.MouseFilter != Control.MouseFilterEnum.Ignore ||
            label.Text != alert.Display || !label.Text.Contains(Journal.Name(alert.Id)) ||
            !Journal.Lines.Any(n => n.Floor == alert.Floor && n.Id == alert.Id &&
                n.Kind == (Rooms ? Journal.Battle : Journal.Adventure) && n.Display == label.Text))
            throw new Exception($"Broken timeout alert {bubble.GetGlobalRect()} viewport={root.GetViewportRect()} " +
                $"label={label.GetGlobalRect()} history={Journal.Lines.Count()} displayed={label.Text} expected={alert.Display}");
        Entry.Info($"LAB timeout bubble floor={alert.Floor} player={alert.Id} ui={Locale.Language} bounds={bubble.GetGlobalRect()} {label.Text}");
        bubbles.Add((alert.Floor, alert.Id));
        SettingsProbe.Click(root, "InspectAI");
        SettingsProbe.Click(root, "ViewSeat" + Array.FindIndex(Inspector.instance.bots, bot => bot.NetId == alert.Id));
        SettingsProbe.Click(root, Rooms ? "ViewerTab3" : "ViewerTab2");
        inspecting = alert;
    }

    private static Journal.Note? inspecting;
}
