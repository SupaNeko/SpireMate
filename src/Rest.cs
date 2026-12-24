using System.Linq;
using SpireHost.Driver;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Sync;

namespace SpireMate;

internal sealed partial class Team
{
    private object? lastRest;
    private bool Rest()
    {
        var sync = Manager.RestSiteSynchronizer;
        var options = sync.GetOptionsForPlayer(Bot);
        if (options.Count == 0) return false;
        bool low = Bot.Creature.CurrentHp * 2 < Bot.Creature.MaxHp;
        var ctx = new RestContext { Options = options,
            Successes = Run.CurrentMapPointHistoryEntry?.GetEntry(Bot.NetId).RestSiteChoices.Count ?? 0 };
        var d = new Decision(DecisionKind.Rest, null, Seat, context: ctx);
        for (int i = 0; i < options.Count; i++)
            if (options[i].IsEnabled) d.Add(Verb.ChooseOption, Seat, GameRef.OfRestOption(options[i], i));
        if (ctx.Successes > 0) d.Add(Verb.Proceed, Seat);
        bool assisted = FilterGains(d.Actions);
        LegalAction? pick;
        if (assisted ? !MenuPick(room!, "term.rest", d.Actions, out pick) : !Query(d, out pick)) return true;
        var index = pick?.Source.Index ?? d.Actions.Where(a => a.Verb == Verb.ChooseOption).Select(a => a.Source.Index)
            .OrderByDescending(i => options[i].OptionId switch
            {
                "HEAL" => low ? 100 : 20,
                "SMITH" => 60,
                "MEND" => Run.Players.Any(p => p != Bot && p.Creature.CurrentHp * 3 < p.Creature.MaxHp) ? 80 : 5,
                "DIG" or "LIFT" => 55,
                _ => 30
            }).FirstOrDefault(-1);
        if (index < 0)
        {
            if (assisted) Note(M("assist.record", M("log.skip")));
            Send(new RestSiteSkippedMessage { Location = Location });
        }
        else if (!ReferenceEquals(lastRest, options[index]))
        {
            lastRest = options[index];
            Entry.Info("Rest " + options[index].OptionId);
            var key = options[index].OptionId;
            Phrase action = key switch
            {
                "SMITH" => M("rest.smith"), "HEAL" => M("rest.heal"), "MEND" => M("rest.mend"),
                "DIG" => M("rest.dig"), "LIFT" => M("rest.lift"),
                _ => Phrase.Game("rest_site_ui", "OPTION_" + key + ".name", key)
            };
            Note(MarkPick(assisted, M("rest.action", M("term.rest"), action)));
            Send(new OptionIndexChosenMessage { type = OptionIndexType.RestSite, optionIndex = (uint)index, location = Location });
        }
        return true;
    }
}
