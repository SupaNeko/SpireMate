using System.Linq;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Sync;
using SpireHost.Driver;

namespace SpireMate;

internal sealed partial class Team
{
    private bool Event(ulong now)
    {
        var sync = Manager.EventSynchronizer;
        if (sync.Events.Count() < Run.Players.Count) return true;
        var ev = sync.GetEventForPlayer(Bot);
        if (ev == null) return true;
        bool shared = sync.IsShared;
        uint page = sync._pageIndex;
        if (eventProgress == null || eventProgress.Model != ev || eventProgress.Page != page)
            eventProgress = new(ev, page) { FollowAfterTimeout = eventProgress?.Model == ev && eventProgress.FollowAfterTimeout };
        var progress = eventProgress;

        // Shared resolution advances the ballot before replacing the buttons.
        // Personal handlers can finish at different times, including on a new page.
        if (shared ? sync._pendingOptionTasks.Any(t => !t.IsCompleted) : progress.Pending is { IsCompleted: false })
            return EventBlocked(progress, now, "resolving");
        if (ev.IsFinished) return false;
        // The host broadcasts before its local handler runs. If a mod swallows
        // that message, a retry could apply the same cost twice on a peer.
        if ((progress.SentVote is { } vote && sync.GetPlayerVote(Bot) != vote) ||
            (progress.Sent is { WasChosen: false } sent && ev.CurrentOptions.Contains(sent)))
            return EventBlocked(progress, now, "unconfirmed");
        progress.SentVote = null;
        progress.Sent = null;
        if (ev.CurrentOptions.Count == 0) return EventBlocked(progress, now, "no-buttons");
        if (ev.CurrentOptions.All(o => o.IsProceed)) return false;

        uint? mine = null, host = null;
        bool follow = shared && (sharedEventMode == VoteMode.FollowHost || progress.FollowAfterTimeout);
        if (shared)
        {
            mine = sync.GetPlayerVote(Bot);
            if ((!follow || progress.HostVote) && mine.HasValue) return true;
            if (page >= EventIndexLimit || sync.Events.Any(e => e.IsFinished || e.CurrentOptions.Count == 0))
                return EventBlocked(progress, now, "incomplete-shared-page");
            if (follow) host = sync.GetPlayerVote(Human);
            if (sync.Events.Any(e => e.CurrentOptions.Count != ev.CurrentOptions.Count)) progress.Reason = "unequal-buttons";
        }
        var options = ev.CurrentOptions.ToArray();
        if (!PrepareEventGains(progress, options, out var manual)) return true;
        if (!manual.HasValue && follow && (!host.HasValue || host == mine)) return true;
        progress.ReadySince ??= now;
        if (options.Length > EventIndexLimit) progress.Reason = "large-page";
        if (progress.Reason == null && (shared ? sync.Events.Any(IsModdedEvent) : IsModdedEvent(ev)))
            progress.Reason = "modded";
        if (progress.FollowAfterTimeout) progress.Reason = "inference-timeout";
        if (progress.Reason == null && now >= progress.ReadySince + DecisionTimeoutMs && !InferencePending(DecisionKind.Event))
            progress.Reason = "timeout";

        int index = -1;
        Phrase? label = null;
        if (manual is { } assisted)
        {
            index = assisted;
            label = M("assist.host");
        }
        else if (progress.Reason == null)
        {
            try
            {
                if (host is { } voted && voted < options.Length && progress.Allows((int)voted) && Clickable(options[voted]) &&
                    options[voted].WillKillPlayer?.Invoke(Bot) != true)
                {
                    index = (int)voted;
                    label = M("vote.follow");
                }
                else
                {
                    if (mine.HasValue || !ChooseEventOption(ev, progress, out index)) return true;
                    if (shared) label = follow ? M("vote.alternative")
                        : M("vote.solo");
                }
            }
            catch (System.Exception ex)
            {
                // A mod may replace a vanilla button, tooltip or page builder.
                // Recover only before submission. Never retry a network send here.
                progress.Reason = "option-error-" + ex.GetType().Name;
            }
        }
        if (progress.Reason != null && !manual.HasValue)
        {
            if (shared)
            {
                host ??= sync.GetPlayerVote(Human);
                // A human vote may win even when we vote differently. Never
                // complete a ballot with an out-of-range index on another seat.
                int limit = System.Math.Min(EventIndexLimit, sync.Events.Min(e => e.CurrentOptions.Count));
                if (Run.Players.Any(p => sync.GetPlayerVote(p) is { } v && v >= limit))
                    return EventBlocked(progress, now, "unsafe-shared-ballot");
                if (mine.HasValue && (host == null ||
                    !sync.Events.All(e => CanUseFallback(e, (int)host, progress.FollowAfterTimeout))))
                    return true;
            }
            if (CompatibleOption(progress, now, host, out label) is not { } compatible) return true;
            index = compatible;
        }
        if ((uint)index >= options.Length || index >= EventIndexLimit || !progress.Allows(index))
            return EventBlocked(progress, now, "no-safe-choice");
        var option = options[index];
        if (page != sync._pageIndex || shared != sync.IsShared || Run.CurrentRoom != room || ev.IsFinished ||
            ev != sync.GetEventForPlayer(Bot) || !ev.CurrentOptions.SequenceEqual(options) || !Clickable(option) ||
            shared && (sync.GetPlayerVote(Bot) != mine || mine == index ||
                host.HasValue && sync.GetPlayerVote(Human) != host)) return true;

        progress.HostVote = shared && manual.HasValue;
        SubmitEventOption(now, progress, option, index, label);
        return true;
    }

    private void SubmitEventOption(ulong now, EventProgress progress, EventOption option, int index, Phrase? label)
    {
        var ev = progress.Model;
        var page = progress.Page;
        bool shared = Manager.EventSynchronizer.IsShared;
        eventAt = shared ? now : now + 650;
        Entry.Info($"Event {ev.Id.Entry} player={Bot.NetId} page={page} shared={shared} -> {option.TextKey}" +
            (progress.Reason == null ? "" : $" compatibility={progress.Reason} step={progress.Step} index={index}"));
        var choice = OptionTitle(option);
        if (shared)
        {
            Note(M("event.vote", page + 1, label ?? M("vote.solo"), Title(ev), choice));
            progress.SentVote = (uint)index;
            Send(new VotedForSharedEventOptionMessage { pageIndex = page, optionIndex = (uint)index, location = Location });
        }
        else
        {
            Note(label == null ? M("event.personal", Title(ev), choice) : M("event.compat", label, Title(ev), choice));
            var sync = Manager.EventSynchronizer;
            int before = sync._pendingOptionTasks.Count;
            progress.Sent = option;
            Send(new OptionIndexChosenMessage { type = OptionIndexType.Event, optionIndex = (uint)index, location = Location });
            progress.Pending = sync._pendingOptionTasks.Count > before ? sync._pendingOptionTasks[before] : null;
            progress.Step++;
        }
        progress.ReadySince = progress.BlockedSince = null;
        progress.Reported = false;
        progress.Reason = null;
    }

    private static bool Clickable(EventOption option) =>
        !option.IsLocked && !option.IsProceed && !(option.WasChosen && option.DisableOnChosen);

    private bool ChooseEventOption(EventModel ev, EventProgress progress, out int index)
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
            if (i >= EventIndexLimit || !Clickable(option) || lethal || !progress.Allows(i)) continue;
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
        if (InferenceTimedOut)
        {
            progress.FollowAfterTimeout = true;
            progress.Reason = "inference-timeout";
            return true;
        }
        if (pick is { Verb: Verb.ChooseOption } && d.Actions.Any(a => a.Source.Index == pick.Value.Source.Index &&
                a.Source.Object == pick.Value.Source.Object))
            index = pick.Value.Source.Index;
        else
            index = d.Actions.Select(a => a.Source.Index).OrderBy(i => options[i].WillKillPlayer != null)
                .ThenByDescending(i => options[i].Relic != null).First();
        return true;
    }

    private static Phrase OptionTitle(EventOption option)
    {
        try { return Caption.Reference(option.Title); }
        catch { return option.TextKey?.Split('.').Last() ?? "—"; }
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
        var label = mine == index ? M("event.selected") : M("event.notSelected");
        var text = M("event.result", sync._pageIndex + 1, result, label);
        deferred.Enqueue(() => Note(text));
    }
}
