using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;

namespace SpireMate;

internal sealed partial class Team
{
    // No guest command exists. Even the local button must still belong to
    // the active host and the same turn in which the bubble was opened.
    internal static bool CanControl(Player player)
    {
        if (active.Length == 0) return false;
        var lead = active[0];
        return lead.Host == Manager.NetService && lead.Host.IsConnected && !lead.Host.IsGameLoading &&
            lead.Host.NetId == player.NetId && lead.Run == Manager.DebugOnlyGetState() &&
            lead.Human == player && CombatManager.Instance.IsInProgress &&
            HostTurn.Available(player, CombatManager.Instance, Manager);
    }

    internal static bool SetPlayPaused(HostTurn turn, bool pause)
    {
        if (!CanControl(turn.Host) || !turn.Current(CombatManager.Instance, Manager) ||
            pause == (heldTurn != null) || !pause && heldTurn != turn) return false;
        ChangeHold(pause ? turn : null);
        return true;
    }

    private static void ChangeHold(HostTurn? turn)
    {
        var lead = active[0];
        ApplyHold(active, turn);
        Entry.Info($"AI combat {(turn == null ? "resumed" : "paused")} host={lead.Host.NetId} seats={active.Length}");
        Journal.ReportHold(lead.Host, turn != null);
    }
}
