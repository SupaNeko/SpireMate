int checks = 0;
void Expect(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
    checks++;
}
Team Ended(Action<Team>? setup = null)
{
    var t = new Team();
    setup?.Invoke(t);
    t.Tick();
    if (t.Sent.Single() is not EndPlayerTurnAction) throw new Exception("Expected voluntary end");
    t.Resolve();
    return t;
}

var t = Ended();
t.Tick(80);
Expect(t.Sent.Count == 1 && t.policy!.Calls == 1, "no changes");
var gift = t.Give();
t.policy!.Choose = a => a.FindIndex(x => x.Verb == Verb.PlayCard);
t.Tick(80);
Expect(t.Sent.Last() is UndoEndPlayerTurnAction { Turn: 1 } undo && undo.Owner == t.Bot &&
    t.UndoCount == 1 && t.policy.Calls == 1, "send only a synchronized undo before play");
t.Tick();
t.Tick();
Expect(t.Sent.Count == 2 && t.Notes.Count == 1 && t.Cm.IsPlayerReadyToEndTurn(t.Bot),
    "no duplicate request or false log while undo pending");
t.Resolve();
t.Tick(80);
Expect(t.Sent.Last() is PlayCardAction play && play.Card == gift && play.Target == t.Phase.State.Enemies[0] &&
    t.Plays == 1 && t.policy.Calls == 2, "re-evaluate and play the new card");
Expect(t.Notes.Count == 3 && t.Notes[1].Contains("撤销结束回合") && t.Notes[1].Contains("Gift") &&
    t.Notes[2].Contains("打出"), "battle log records accepted undo before play");
t.Resolve();
t.policy.Choose = a => a.FindIndex(x => x.Verb == Verb.EndTurn);
t.Tick(); t.Resolve(); t.Tick();
Expect(t.UndoCount == 1 && t.Sent.Count == 4 && t.Cm.IsPlayerReadyToEndTurn(t.Bot), "end again without oscillation");
t.Give(key: "Second gift");
t.Tick(80);
Expect(t.UndoCount == 2 && t.Plays == 1, "another gift in the same turn and preserved action count");

t = Ended();
t.Give(2);
t.Tick();
Expect(t.UndoCount == 0, "unaffordable card");
t.Pcs.Energy = 1;
t.Tick();
Expect(t.UndoCount == 0, "not enough energy yet");
t.Pcs.Energy = 2;
t.Tick();
Expect(t.UndoCount == 1, "previous gift becomes playable after energy arrives");
t = Ended(x => x.Give().Stars = 2);
t.Pcs.Stars++;
t.Tick();
Expect(t.UndoCount == 0, "not enough stars");
t.Pcs.Stars++;
t.Tick();
Expect(t.UndoCount == 1, "star cost now affordable");
t = Ended(x => x.Give());
t.Pcs.Hand.Cards.Clear();
t.Give();
t.Tick();
Expect(t.UndoCount == 1, "same count and same card ID, new instance");
t.Resolve();
t.Tick(); t.Resolve();
for (int i = 0; i < 8; i++) t.Tick();
Expect(t.UndoCount == 1 && t.policy!.Calls == 2 && t.Sent.Count == 3, "respect decision to hold gift");
t = Ended();
t.Give().Enabled = false;
t.Tick();
Expect(t.UndoCount == 0, "status or unplayable card");
t.Pcs.Hand.Cards[0].Enabled = true;
t.Tick();
Expect(t.UndoCount == 1, "delayed unlock without a separate action id");
t = Ended();
t.Give();
t.Phase.State.Enemies[0].Hittable = false;
t.Tick();
Expect(t.UndoCount == 0, "no valid target");
t.Phase.State.Enemies[0].Hittable = true;
t.Tick();
Expect(t.UndoCount == 1, "target becomes hittable");
t = Ended();
t.policy = null;
var free = t.Give();
t.Tick(); t.Resolve(); t.Tick();
Expect(t.Sent.Last() is PlayCardAction fallback && fallback.Card == free, "fallback uses new card after undo");

t = Ended();
var transient = t.Give();
t.Tick(); t.Resolve();
t.policy!.Busy = true;
t.Tick();
Expect(t.Sent.Count == 2 && t.Notes.Last().Contains("撤销"), "no play before inference finishes");
t.Pcs.Hand.Cards.Remove(transient);
t.policy.Busy = false;
t.Tick();
Expect(t.Sent.Last() is EndPlayerTurnAction, "re-evaluate when the gifted card disappears");

// Without a new legal opportunity the AI must stay ready.
t = Ended();
t.Pcs.Energy += 2;
t.Pcs.Stars++;
t.Tick();
Expect(t.UndoCount == 0, "no usable card after gaining resources");
t = Ended(x => { x.Pcs.Energy = 2; x.Give(2); });
t.Pcs.Hand.Cards.Single().EnergyCost.Cost = 1;
t.Tick();
Expect(t.UndoCount == 1, "cheaper playable card");
t = Ended(x => { x.Pcs.Stars = 2; x.Give().Stars = 2; });
t.Pcs.Hand.Cards.Single().Stars = 1;
t.Tick();
Expect(t.UndoCount == 1, "star discount");
t = Ended(x => x.Give());
t.Pcs.Hand.Cards.Single().CurrentUpgradeLevel++;
t.Tick();
Expect(t.UndoCount == 1, "in-place upgrade");
t = Ended(x => x.Give());
t.Pcs.Energy++;
t.Tick();
Expect(t.UndoCount == 1, "energy support when an existing card can be used");
t = Ended(x => x.Give().HasStarCostX = true);
t.Pcs.Stars++;
t.Tick();
Expect(t.UndoCount == 1, "more stars on a variable-cost card");
t = Ended(x => { x.Give(); x.Give(key: "Other"); });
t.Pcs.Hand.Cards.Reverse();
t.Manager.ActionQueueSet.NextActionId++;
t.Tick();
Expect(t.UndoCount == 0, "reordering old cards does not reopen the turn");
t = Ended();
t.Bot.PotionSlots[0] = new PotionModel(t.Bot) { Usage = PotionUsage.Passive };
t.Tick();
Expect(t.UndoCount == 0, "discard-only potion ignored");
t.Bot.PotionSlots[0] = new PotionModel(t.Bot) { IsQueued = true };
t.Tick();
Expect(t.UndoCount == 0, "queued potion ignored");
t.Bot.PotionSlots[0]!.IsQueued = false;
t.Bot.CanUseOrRemovePotions = false;
t.Tick();
Expect(t.UndoCount == 0, "temporarily locked potion belt");
t.Bot.CanUseOrRemovePotions = true;
t.Tick();
Expect(t.UndoCount == 1, "new usable potion");
t.Resolve();
t.policy!.Choose = a => a.FindIndex(x => x.Verb == Verb.UsePotion);
t.Tick();
Expect(t.Sent.Last() is UsePotionAction use && use.Potion == t.Bot.PotionSlots[0] && use.Target == t.Bot.Creature,
    "potion can be used after synchronized undo");
t = Ended(x => x.Bot.PotionSlots[0] = new PotionModel(x.Bot));
t.Bot.PotionSlots.Reverse();
t.Tick();
Expect(t.UndoCount == 0, "moving the same potion between slots");
t = Ended();
t.Give().TargetType = TargetType.AnyAlly;
foreach (var player in t.Run.Players.Where(p => p != t.Bot)) player.Creature.IsAlive = false;
t.Tick();
Expect(t.UndoCount == 0, "cannot target a dead ally or oneself");
t.Run.Players[0].Creature.IsAlive = true;
t.Tick();
Expect(t.UndoCount == 1, "valid ally target");

// The end request may not have taken effect by the time the gift arrives.
t = new Team();
t.Tick();
t.Give();
t.Tick();
Expect(t.Sent.Count == 1 && t.UndoCount == 0, "no undo while the end request is queued");
t.Resolve();
t.Tick();
Expect(t.UndoCount == 1, "notice a gift delivered while ending");
t.Resolve(canceled: true);
t.Tick(); t.Tick();
Expect(t.UndoCount == 1 && t.Notes.Count == 1 && t.Sent.Count == 2, "canceled undo is not a successful resume");
t = new Team();
t.Phase.PlayersReadyToEndTurn.Add(t.Bot);
t.Give();
t.Tick();
Expect(t.Sent.Count == 0 && t.policy!.Calls == 0, "never undo a forced end");
t = Ended();
var peer = new Team(t);
peer.Tick(); peer.Resolve();
peer.Give();
t.Tick();
Expect(t.UndoCount == 0 && t.Cm.IsPlayerReadyToEndTurn(t.Bot), "other AI received the gift");
peer.Tick();
Expect(peer.UndoCount == 1 && peer.Sent.Last().Owner == peer.Bot, "only the recipient requests undo");
peer.Resolve();
t.Tick();
Expect(t.UndoCount == 0 && !peer.Cm.IsPlayerReadyToEndTurn(peer.Bot), "two independent AI end states");
t = Ended(x => x.Run.Players.RemoveAt(2));
t.Give();
t.Tick();
Expect(t.UndoCount == 1, "local two-seat host");
t = Ended();
t.Phase.PlayersReadyToEndTurn.Add(t.Run.Players[0]);
t.Cm.PlayerActionsDisabled = true;
t.Give();
t.Tick();
Expect(t.UndoCount == 1 && t.Cm.IsPlayerReadyToEndTurn(t.Run.Players[0]),
    "host ended but guest still active, do not change the host ready flag");

void Refuse(string reason, Action<Team> block)
{
    var ended = Ended();
    ended.Give();
    block(ended);
    for (int i = 0; i < 3; i++) ended.Tick();
    Expect(ended.Sent.Count == 1 && ended.Notes.Count == 1, reason);
}
Refuse("all players ready", x => x.Phase.PlayersReadyToEndTurn.UnionWith(x.Run.Players));
Refuse("turn closing phase 1", x => x.Phase.EndingPlayerTurnPhaseOne = true);
Refuse("turn closing phase 2", x => x.Phase.EndingPlayerTurnPhaseTwo = true);
Refuse("post-play effects", x => x.Pcs.Phase = PlayerTurnPhase.AutoPostPlay);
Refuse("enemy side", x => x.Phase.State.CurrentSide = CombatSide.Enemy);
Refuse("another seat's extra turn", x => x.Phase.PlayersTakingExtraTurn.Add(x.Run.Players[0]));
Refuse("player dead", x => x.Bot.Creature.IsAlive = false);
Refuse("combat over", x => x.Cm.IsEnding = true);
Refuse("combat inactive", x => x.Phase.IsInProgress = false);
Refuse("combat paused", x => x.Cm.IsPaused = true);
Refuse("non-play phase", x => x.Manager.ActionQueueSynchronizer.CombatState = ActionSynchronizerCombatState.NotPlayPhase);
Refuse("executor paused", x => x.Manager.ActionExecutor.IsPaused = true);
Refuse("executor running", x => x.Manager.ActionExecutor.IsRunning = true);
Refuse("gift effect still resolving", x => x.Cm.ExecutingEffect = true);
Refuse("other actions still queued", x => x.Manager.ActionQueueSet.IsEmpty = false);
Refuse("no bot queue", x => x.Manager.ActionQueueSet._actionQueues.Remove(x.Queue));
Refuse("queue paused", x => x.Queue.isPaused = true);
Refuse("card queue canceling", x => x.Queue.IsCancellingPlayCardActions = true);
Refuse("player queue canceling", x => x.Queue.isCancellingPlayerDrivenCombatActions = true);
Refuse("combat queue canceling", x => x.Queue.isCancellingCombatActions = true);
Refuse("old end from previous turn", x => x.Pcs.TurnNumber++);
Refuse("same turn number but new fight", x =>
{
    x.Cm._turnState = new CombatTurnState(new CombatState(x.Run.Players));
    x.Phase.PlayersReadyToEndTurn.Add(x.Bot);
});
t = Ended();
t.Give();
t.Cm.ExecutingEffect = true;
t.Tick();
t.Cm.ExecutingEffect = false;
t.Tick(80);
Expect(t.UndoCount == 1, "resume once the effect resolves");
t = Ended();
t.Phase.PlayersTakingExtraTurn.Add(t.Bot);
t.Give();
t.Tick();
Expect(t.UndoCount == 1, "the AI takes part in this extra turn");
t = Ended();
t.Phase.PlayersReadyToEndTurn.Clear();
t.Pcs.TurnNumber++;
t.Give();
t.policy!.Choose = a => a.FindIndex(x => x.Verb == Verb.PlayCard);
t.Tick();
Expect(t.UndoCount == 0 && t.Sent.Last() is PlayCardAction, "normal turn begins without a phantom undo");
t = new Team();
t.policy!.Choose = actions => actions.FindIndex(a => a.Verb == Verb.PlayCard);
for (int i = 0; i < 55; i++)
{
    t.Give();
    t.Tick();
    t.Resolve();
}
t.Give();
t.Tick(); t.Resolve();
t.Give();
t.Tick();
Expect(t.Plays == 55 && t.Sent.Last() is EndPlayerTurnAction && t.UndoCount == 0, "respect per-turn action cap");

// Local errors must not leave a seat waiting forever on an action that was never queued.
Expect(Entry.Errors.Count == 0, "ordinary checks did not throw");
t = Ended(x => x.Give().EnergyCost.FailsDuringSnapshot = true);
Expect(Entry.Errors.Count == 1 && t.Cm.IsPlayerReadyToEndTurn(t.Bot), "broken modifier does not block voluntary end");
t = new Team { FailSubmit = true };
try { t.Tick(); } catch (IOException) { }
t.FailSubmit = false;
t.Tick();
Expect(t.Sent.Single() is EndPlayerTurnAction && t.Notes.Count == 1, "end can retry after failed submission");
t.Resolve();
t.Give();
t.FailSubmit = true;
try { t.Tick(); } catch (IOException) { }
t.FailSubmit = false;
t.Tick();
Expect(t.UndoCount == 1 && t.Notes.Count == 1, "undo can retry after failed submission");

Console.WriteLine($"Passed {checks} offline combat checks.");
