using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Runs;

namespace SpireMate;

// Tied to one host turn. An old popup cannot stop a new battle, a new
// round, or the same round's extra turn. Action animations don't end a hold.
internal sealed record HostTurn(CombatState Battle, int Round, Player Host, int Turn)
{
    internal static bool Available(Player host, CombatManager cm, RunManager rm) =>
        !cm.IsOverOrEnding && !cm.EndingPlayerTurnPhaseOne && !cm.EndingPlayerTurnPhaseTwo &&
        cm.DebugOnlyGetState()?.CurrentSide == CombatSide.Player && host.PlayerCombatState != null &&
        HumanTurns.Participates(host, rm, cm) && !cm.IsPlayerReadyToEndTurn(host);

    internal static HostTurn? Capture(Player host, CombatManager cm, RunManager rm)
    {
        if (!Available(host, cm, rm)) return null;
        var state = cm.DebugOnlyGetState()!;
        return new(state, state.RoundNumber, host, host.PlayerCombatState!.TurnNumber);
    }

    internal bool Current(CombatManager cm, RunManager rm) => Available(Host, cm, rm) &&
        cm.DebugOnlyGetState() == Battle && Round == Battle.RoundNumber && Host.PlayerCombatState!.TurnNumber == Turn;
}
