using System.Linq;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Sync;
using SpireHost.Driver;

namespace SpireMate;

internal sealed partial class Team
{
    private EventOption? lastOption;

    private bool Event(ulong now)
    {
        var sync = Manager.EventSynchronizer;
        if (sync.Events.Count() < Run.Players.Count) return true;
        var ev = sync.GetEventForPlayer(Bot);
        if (ev == null || ev.IsFinished) return false;
        var options = ev.CurrentOptions;
        bool shared = sync.IsShared;
        uint page = sync._pageIndex;
        // The synchronizer clears all ballots and advances its page before applying
        // the old option. Wait for the new buttons on every seat, not for a human vote.
        if (sync._pendingOptionTasks.Any(t => !t.IsCompleted) &&
            (shared || lastOption != null && options.Contains(lastOption))) return true;
        if (options.Count == 0) return true;
        if (options.All(o => o.IsProceed)) return false;

        int index;
        string label = "";
        if (shared)
        {
            var mine = sync.GetPlayerVote(Bot);
            if (sharedEventMode == VoteMode.Independent && mine.HasValue) return true;
            if (sync.Events.Any(e => e.IsFinished || e.CurrentOptions.Count != options.Count)) return true;

            if (sharedEventMode == VoteMode.FollowHost)
            {
                if (sync.GetPlayerVote(Human) is not { } host || host == mine || host >= options.Count)
                    return true;
                index = (int)host;
                label = T("跟随房主", "Follow host");
                // Do not send an impossible local button press if a requirement
                // differs by seat. Use a legal alternative to keep the vote moving.
                if (!Clickable(options[index]) || options[index].WillKillPlayer?.Invoke(Bot) == true)
                {
                    if (mine.HasValue || !ChooseEventOption(ev, out index)) return true;
                    label = T("房主选项不可用，改投", "Host choice unavailable, voted");
                }
            }
            else
            {
                if (!ChooseEventOption(ev, out index)) return true;
                label = T("自主投票", "Independent vote");
            }
            if (page != sync._pageIndex || Run.CurrentRoom != room || ev.IsFinished ||
                ev != sync.GetEventForPlayer(Bot) || sync.GetPlayerVote(Bot) != mine) return true;
        }
        else if (!ChooseEventOption(ev, out index)) return true;

        if ((uint)index >= options.Count) return shared;
        var option = options[index];
        if (!shared && lastOption == option && option.DisableOnChosen) return false;
        if (!Clickable(option)) return true;
        lastOption = option;
        eventAt = shared ? now : now + 650;
        Entry.Info($"Event {ev.Id.Entry} player={Bot.NetId} page={page} shared={shared} -> {option.TextKey}");
        var choice = OptionTitle(option);
        if (shared)
        {
            Note(T($"公共事件 · 第 {page + 1} 页 · {label}", $"Shared event · Page {page + 1} · {label}") +
                $"  ·  {Title(ev)}  ·  {choice}");
            Send(new VotedForSharedEventOptionMessage { pageIndex = page, optionIndex = (uint)index, location = Location });
        }
        else
        {
            Note(Title(ev) + "   ·   " + choice);
            Send(new OptionIndexChosenMessage { type = OptionIndexType.Event, optionIndex = (uint)index, location = Location });
        }
        return true;
    }

    private static bool Clickable(EventOption option) =>
        !option.IsLocked && !option.IsProceed && !(option.WasChosen && option.DisableOnChosen);

    private bool ChooseEventOption(EventModel ev, out int index)
    {
        index = -1;
        var options = ev.CurrentOptions;
        // Deliberately leave SeatVotes empty. Each seat sees the event, its own
        // character and the public party state, independent of who voted first.
        var ctx = new EventContext();
        ctx.BeginPage(ev);
        var d = new Decision(DecisionKind.Event, null, Seat, context: ctx);
        for (int i = 0; i < options.Count; i++)
        {
            var option = options[i];
            bool lethal = !option.IsLocked && option.WillKillPlayer?.Invoke(Bot) == true;
            var view = ctx.AddOption(option, i, lethal);
            if (!Clickable(option) || lethal) continue;
            view.Legal = true;
            d.Add(Verb.ChooseOption, Seat, GameRef.OfEventOption(option, i));
        }
        if (d.Actions.Count == 0) return true;
        if (ev.IsShared && d.Actions.Count == 1)
        {
            index = d.Actions[0].Source.Index;
            return true;
        }
        if (!Query(d, out var pick)) return false;
        if (pick is { Verb: Verb.ChooseOption } && d.Actions.Any(a => a.Source.Index == pick.Value.Source.Index &&
                a.Source.Object == pick.Value.Source.Object))
            index = pick.Value.Source.Index;
        else
            index = d.Actions.Select(a => a.Source.Index).OrderByDescending(i => options[i].Relic != null).First();
        return true;
    }

    private static string OptionTitle(EventOption option)
    {
        try { return Caption.Plain(option.Title.GetFormattedText()); }
        catch { return option.TextKey.Split('.').Last(); }
    }

    // Capture the winning text before the game replaces the buttons. Publish on
    // the next tick, outside the network handler that resolves the shared event.
    private void RecordSharedResult(uint index)
    {
        var sync = Manager.EventSynchronizer;
        if (sync.GetPlayerVote(Bot) is not { } mine) return;
        var ev = sync.GetEventForPlayer(Bot);
        if (index >= ev.CurrentOptions.Count) return;
        var result = OptionTitle(ev.CurrentOptions[(int)index]);
        string label = mine == index ? T("投票被采纳", "Vote selected") : T("投票未被采纳", "Vote not selected");
        var text = T($"公共事件 · 第 {sync._pageIndex + 1} 页 · 全队结果", $"Shared event · Page {sync._pageIndex + 1} · Outcome") +
            $"  ·  {result}  ·  {label}";
        deferred.Enqueue(() => Note(text));
    }
}
