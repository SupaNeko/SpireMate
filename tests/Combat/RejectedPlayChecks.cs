// Simulated late vetoes from the game or other mods. The selector always
// prefers the first legal card, so stale rows would cause a deterministic loop.
internal static class RejectedPlayChecks
{
    private static Action Step(Team t, bool universal)
    {
        if (universal)
        {
            var model = Team.Universal(t);
            model.Rank = rows => rows.Select(a => a.Verb == Verb.PlayCard ? 10f : 0f).ToArray();
            return () => Team.StepTogether(600, t);
        }
        t.policy!.Choose = rows => rows.FindIndex(a => a.Verb == Verb.PlayCard);
        return () => t.Tick(600);
    }

    internal static void Run(Action<bool, string> expect)
    {
        SupportOrder(expect);
        foreach (bool joint in new[] { false, true })
        {
            var t = new Team();
            var step = Step(t, joint);
            t.Pcs.Energy = 3;
            t.Give(key: "Locked").Enabled = false;
            var first = t.Give(key: "Pair");
            var second = t.Give(key: "Pair");
            first.VetoOnSubmit = true;
            step();
            expect(t.Sent.Count == 0 && t.Plays == 0 && t.Notes.Single().Contains("未能打出"),
                "a late veto does not submit or claim a play");
            step();
            expect(t.Sent.Single() is PlayCardAction sent && sent.Card == second,
                "same-ID copy is still offered after a refusal");
            t.Resolve();
            step();
            step();
            expect(t.Sent.Count == 2 && t.Sent.Last() is EndPlayerTurnAction && t.Pcs.Energy == 3,
                "can end with blocked cards and unspent energy");
            t.Resolve();
            for (int n = 0; n < 4; ++n) step();
            expect(t.UndoCount == 0, "a refused play by itself must not trigger an undo loop");
            var human = t.Run.Players[0];
            t.Cm.History.Entries.Add(new CardPlayFinishedEntry(new(human, new CardModel(human, "DEFEND"))));
            t.Manager.ActionQueueSet.NextActionId++;
            step();
            expect(t.UndoCount == 0, "an unrelated human play cannot make a vetoed card a new gift");
            t.Phase.PlayersReadyToEndTurn.Clear();
            t.Pcs.TurnNumber++;
            first.VetoOnSubmit = false;
            step();
            expect(t.Sent.Last() is PlayCardAction retry && retry.Card == first,
                "next turn never inherits a rejection");

            t = new Team();
            step = Step(t, joint);
            var costly = t.Give();
            costly.VetoOnSubmit = true;
            step();
            costly.VetoOnSubmit = false;
            t.Pcs.Energy++;
            step();
            expect(t.Sent.Single() is PlayCardAction again && again.Card == costly,
                "new energy allows re-evaluation of a previously refused play");

            foreach (var failure in new[] { "canceled", "ignored", "faulted" })
            {
                t = new Team();
                step = Step(t, joint);
                var card = t.Give();
                step();
                t.Resolve(canceled: failure == "canceled", ignored: failure == "ignored", faulted: failure == "faulted");
                step();
                expect(t.Sent.Count == 2 && t.Sent.Last() is EndPlayerTurnAction && t.Pcs.Hand.Cards.Contains(card),
                    "queue refusal is not an unlimited retry: " + failure);
            }

            t = new Team();
            step = Step(t, joint);
            var reusable = t.Give();
            step();
            t.Resolve();
            t.Pcs.Hand.Cards.Add(reusable);
            t.Cm.History.Entries.Add(new CardPlayFinishedEntry(new(t.Bot, reusable)));
            step();
            expect(t.Sent.OfType<PlayCardAction>().Count() == 2 && !t.Notes.Any(n => n.Contains("未能打出")),
                "a resolved card returned to hand is not considered a canceled action");

            t = new Team();
            step = Step(t, joint);
            t.Give();
            t.Phase.State._enemies.Add(new Creature());
            step();
            var oldTarget = ((PlayCardAction)t.Sent.Single()).Target;
            t.Resolve(canceled: true);
            step();
            expect(t.Sent.Last() is PlayCardAction alternate && alternate.Target != oldTarget,
                "a refused target still allows the same card against another target");

            t = new Team();
            step = Step(t, joint);
            t.Give().VetoOnSubmit = true;
            step();
            step();
            t.Resolve();
            var gift = t.Give();
            step();
            expect(t.Sent.Last() is UndoEndPlayerTurnAction, "a new card still wakes a seat after a late veto");
            t.Resolve();
            step(); step();
            expect(t.Sent.Last() is PlayCardAction gave && gave.Card == gift, "a gift remains usable after recheck");
        }
    }

    private static void SupportOrder(Action<bool, string> expect)
    {
        // A and B both have support. The lower seat wins the tie, but its
        // support play gets refused. Each seat also has an ordinary attack,
        // so the empty-hand shortcut cannot conceal two different rankings.
        foreach (var support in new[] { "BEAM_CELL", "SHOCKWAVE" })
        foreach (bool reverse in new[] { false, true })
        {
            var a = new Team(smart: true);
            var b = new Team(a, smart: true);
            var first = a.Give(key: support);
            var other = b.Give(key: support);
            if (support == "SHOCKWAVE") first.TargetType = other.TargetType = TargetType.AllEnemies;
            first.VetoOnSubmit = true;
            var attack = a.Give(key: "STRIKE");
            b.Give(key: "STRIKE");
            var stepA = Step(a, false);
            var stepB = Step(b, false);
            if (reverse) stepB();
            stepA();
            stepA();
            expect(a.Wait == SmartWait.Ally && a.Sent.Count == 0, "ready peer takes over after support is refused");
            stepB();
            expect(b.Sent.Single() is PlayCardAction play && play.Card == other,
                "both smart seats agree on the remaining support, regardless of polling order");
            b.Resolve();
            stepA();
            expect(a.Sent.Single() is PlayCardAction next && next.Card == attack, "remaining attack still gets offered");
        }

        var lead = new Team(smart: true);
        var peer = new Team(lead, smart: true);
        var help = lead.Give(key: "BASH");
        lead.Give(key: "STRIKE");
        peer.Give(key: "BASH");
        var second = new Creature();
        lead.Phase.State._enemies.Add(second);
        var playFirst = Step(lead, false);
        var playNext = Step(peer, false);
        playFirst();
        lead.Resolve(canceled: true);
        lead.policy!.Busy = true;
        playFirst();
        playNext();
        expect(peer.Wait == SmartWait.Ally && peer.Sent.Count == 0,
            "an alternate legal support target still counts");
        second.Hittable = false;
        playNext();
        expect(peer.Sent.Single() is PlayCardAction, "a rejected last target cannot reserve support priority");
        peer.Resolve();
        lead.Pcs.Energy++;
        lead.policy.Busy = false;
        playFirst();
        expect(lead.Sent.Last() is PlayCardAction retry && retry.Card == help, "new resources restore old support");

        lead = new Team(smart: true);
        peer = new Team(lead, smart: true);
        lead.Give(key: "BASH");
        peer.Give(key: "BASH").Enabled = false;
        peer.Tick();
        expect(peer.Sent.Single() is EndPlayerTurnAction, "no playable card means no wait for another AI");
    }
}
