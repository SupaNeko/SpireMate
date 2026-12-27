using MegaCrit.Sts2.Core.MonsterMoves.Intents;

internal static class PotionChecks
{
    private const string Foul = "FOUL_POTION";
    private static PotionModel Bottle(Player owner, int index = 0, string id = Foul) =>
        owner.PotionSlots[index] = new PotionModel(owner, id) { Usage = PotionUsage.AnyTime, TargetType = TargetType.AllEnemies };

    internal static void Run(Action<bool, string> expect)
    {
        string file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var original = Team.Preferences;
        try
        {
            var settings = Team.Preferences = new VoteSettings(file);
            foreach (bool joint in new[] { false, true })
            foreach (bool fallback in new[] { false, true })
            foreach (var rule in new[] { PotionRule.Auto, PotionRule.Keep, PotionRule.Reject })
            {
                settings.SetPotion(Foul, rule);
                var t = new Team(smart: true);
                var human = t.Run.Players[0];
                Bottle(human);
                var first = Bottle(t.Bot);
                var second = Bottle(t.Bot, 1);
                t.Phase.State.Enemies[0].Intents.Add(new AttackIntent(99));
                bool observed = false;
                int Read(List<LegalAction> rows)
                {
                    observed = true;
                    int bot = t.Run.GetPlayerSlotIndex(t.Bot);
                    var available = rows.Where(r => r.Verb is Verb.UsePotion or Verb.DiscardPotion).ToList();
                    expect(available.Count(r => r.Seat == bot) == (rule == PotionRule.Auto ? 4 : 0),
                        "only automatic potions have policy actions");
                    expect(available.Count(r => r.Seat == 0) == (joint ? 2 : 0), "human actions unchanged");
                    return rows.FindIndex(r => r.Seat == bot && r.Verb == Verb.UsePotion);
                }
                var model = joint ? Team.Universal(t) : t.policy!;
                model.Choose = rows => { int i = Read(rows); return fallback ? -1 : i; };
                model.Rank = rows =>
                {
                    int i = Read(rows);
                    return fallback ? null : rows.Select((r, index) => i == index ? 100f : 0f).ToArray();
                };
                void Step() { if (joint) Team.StepTogether(600, t); else t.Tick(600); }
                Step();
                if (rule == PotionRule.Auto)
                    expect(t.Sent.Single() is UsePotionAction use && use.Potion == first, "automatic use stays available under lethal threat");
                if (rule == PotionRule.Keep)
                    expect(t.Sent.Single() is EndPlayerTurnAction && t.Bot.PotionSlots.SequenceEqual([first, second]),
                        "keep protects against both use and voluntary discard");
                if (rule == PotionRule.Reject)
                {
                    Step();
                    expect(!observed && t.Sent.Single() is DiscardPotionGameAction { Index: 0, InCombat: true } &&
                        !t.Notes.Any(), "one synchronized discard, no speculative log or inference");
                    t.Resolve();
                    Step();
                    expect(t.Sent.Last() is DiscardPotionGameAction { Index: 1 } && t.Notes.Count == 1,
                        "separate bottles are discarded one at a time");
                    t.Resolve();
                    Step();
                    expect(t.Sent.Count == 3 && t.Sent.Last() is EndPlayerTurnAction &&
                        t.Notes.Count(s => s.Contains("按设置丢弃")) == 2, "resume the same turn after the belt clears");
                }
                expect(observed && human.PotionSlots[0] != null, "human inventory unaffected");
            }

            settings.SetPotion(Foul, PotionRule.Reject);
            var x = new Team();
            Bottle(x.Bot);
            x.Tick(); x.Resolve(canceled: true);
            x.Tick();
            expect(x.Sent.Last() is EndPlayerTurnAction && x.Notes.Any(s => s.Contains("未能丢弃")),
                "a rejected discard never strands the combat turn");
            x.Resolve();
            x.Phase.PlayersReadyToEndTurn.Clear();
            x.Pcs.TurnNumber++;
            x.Tick();
            expect(x.Sent.Last() is DiscardPotionGameAction, "retry only in a new turn");

            x = new Team();
            x.Tick(); x.Resolve();
            Bottle(x.Bot);
            x.Tick();
            expect(x.UndoCount == 0 && x.Sent.Count == 1, "rejected potion never wakes an ended turn");
            settings.SetPotion("OTHER", PotionRule.Keep);
            Bottle(x.Bot, 1, "OTHER");
            x.Tick();
            expect(x.UndoCount == 0, "a kept potion does not wake an ended turn either");

            x = new Team();
            var p = Bottle(x.Bot);
            x.Cm.IsPaused = true;
            x.Tick();
            expect(x.Sent.Count == 0, "never discard during a paused action");
            x.Cm.IsPaused = false;
            x.Phase.State.CurrentSide = CombatSide.Enemy;
            x.Tick();
            expect(x.Sent.Count == 0, "no discard during enemy phase");
            x.Phase.State.CurrentSide = CombatSide.Player;
            x.Tick();
            expect(x.Sent.Single() is DiscardPotionGameAction, "discard at the first playable opportunity");
            x.Resolve(ignored: true);
            x.Tick();
            expect(x.Sent.Last() is EndPlayerTurnAction && x.Bot.PotionSlots[0] == p,
                "an ignored action is not treated as a fresh bottle");

            x = new Team();
            x.Manager.ActionQueueSynchronizer.CombatState = ActionSynchronizerCombatState.NotInCombat;
            var reserved = Bottle(x.Bot, 0, "OTHER");
            var received = Bottle(x.Bot, 1);
            x.Bot.CanUseOrRemovePotions = false;
            expect(!x.DropOutside(), "do not force a locked belt");
            x.Bot.CanUseOrRemovePotions = true;
            received.IsQueued = true;
            expect(!x.DropOutside(), "leave a queued slot alone");
            received.IsQueued = false;
            x.Manager.ActionExecutor.IsRunning = true;
            expect(!x.DropOutside(), "wait for the effect granting a potion");
            x.Manager.ActionExecutor.IsRunning = false;
            expect(x.DropOutside() && x.Sent.Single() is DiscardPotionGameAction { Index: 1, InCombat: false },
                "discard outside of combat uses the correct slot and action type");
            x.Resolve();
            var replacement = Bottle(x.Bot, 1, "ALLOWED");
            expect(!x.DropOutside() && x.Notes.Count == 1 && x.Bot.PotionSlots.SequenceEqual([reserved, replacement]),
                "an allowed replacement is not removed due to a stale slot");

            x = new Team { FailSubmit = true };
            x.Manager.ActionQueueSynchronizer.CombatState = ActionSynchronizerCombatState.NotInCombat;
            var failed = Bottle(x.Bot);
            expect(!x.DropOutside() && x.Notes.Single().Contains("未能丢弃") && x.Bot.PotionSlots[0] == failed,
                "enqueue failure does not report a successful discard");
            x.FailSubmit = false;
            expect(!x.DropOutside() && x.Sent.Count == 0 && x.Notes.Count == 1,
                "one notice per failed bottle, no repeated enqueue");
            Bottle(x.Bot);
            expect(x.DropOutside() && x.Sent.Single() is DiscardPotionGameAction,
                "a different banned bottle in the same slot is still removed");

            foreach (var verb in new[] { Verb.UsePotion, Verb.DiscardPotion })
            foreach (string change in new[] { "OTHER", Foul, "SHRINK" })
            {
                x = new Team();
                Bottle(x.Bot, 1, "ALLOWED");
                x.policy!.Choose = rows =>
                {
                    if (change == "SHRINK") x.Bot.PotionSlots.RemoveAt(1);
                    else Bottle(x.Bot, 1, change);
                    return rows.FindIndex(r => r.Verb == verb);
                };
                x.Tick();
                expect(x.Sent.Count == 0 && x.Notes.Count == 0, "stale potion slot is checked again before " + verb);
                x.policy.Choose = rows => rows.FindIndex(r => r.Verb == Verb.EndTurn);
                x.Tick();
                expect(change == Foul ? x.Sent.Single() is DiscardPotionGameAction { Index: 1 }
                    : x.Sent.Single() is EndPlayerTurnAction, "new slot contents follow their own rule after " + verb);
            }
        }
        finally
        {
            Team.Preferences = original;
            File.Delete(file);
        }
    }
}
