internal static class PauseChecks
{
    internal static void Run(Action<bool, string> expect)
    {
        foreach (bool joint in new[] { false, true })
        {
            var a = new Team();
            var b = new Team(a);
            var player = a.Run.Players[0];
            var old = a.Give();
            b.Give();
            var model = joint ? Team.Universal(a, b) : a.policy!;
            void Step()
            {
                if (joint) Team.StepTogether(300, a, b);
                else { a.Tick(); b.Tick(); }
            }
            model.Busy = true;
            b.policy!.Busy = true;
            Step();
            var turn = HostTurn.Capture(player, a.Cm, a.Manager)!;
            expect(turn != null && turn.Current(a.Cm, a.Manager), "host window open");
            Team.HoldForTest(turn, a, b);
            expect(model.Invalidations > 0, "discard in-flight score");
            var calls = model.Calls;
            model.Busy = b.policy.Busy = false;
            a.Pcs.Hand.Cards.Remove(old);
            var gift = a.Give();
            model.Rank = rows => rows.Select(row => row.Source.Object == gift ? 10f : 0f).ToArray();
            model.Choose = rows => rows.FindIndex(row => row.Source.Object == gift);
            for (int i = 0; i < 24; i++) Step();
            expect(a.Sent.Count + b.Sent.Count == 0 && model.Calls == calls, "all AI stay stopped beyond smart wait");
            a.Cm.IsPaused = true;
            expect(turn!.Current(a.Cm, a.Manager), "resolving an effect does not end the hold");
            a.Cm.IsPaused = false;
            Team.HoldForTest(null, a, b);
            Step();
            expect(a.Sent.Single() is PlayCardAction play && play.Card == gift && model.Calls > calls,
                "fresh observation on resume");
            a.Phase.PlayersReadyToEndTurn.Add(b.Bot);
            expect(turn.Current(a.Cm, a.Manager), "another player's end does not release the hold");
            a.Phase.PlayersReadyToEndTurn.Add(player);
            expect(!turn.Current(a.Cm, a.Manager) && HostTurn.Capture(player, a.Cm, a.Manager) == null,
                "host ending releases hold and closes menu");
            a.Phase.PlayersReadyToEndTurn.Clear();
            a.Phase.State.RoundNumber++;
            expect(!turn.Current(a.Cm, a.Manager), "expired bubble cannot affect next round");
            expect(HostTurn.Capture(a.Bot, a.Cm, a.Manager) == null, "bot not eligible");
        }
    }
}
