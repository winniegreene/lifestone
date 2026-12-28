using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// A job that starts from home, due while a trip is at home, runs from there before any walk back out (docs/session.md section 149, <c>m6-trip-owes-home</c>, <c>m6-errand-before-out</c>): the trip's end asks
/// <see cref="HomeJobAtTripEnd"/>, and the known state at home checks after that a move began (<see cref="HomeJobCheckAfter"/>).
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>A job the trip's end named as starting from home.</summary>
    /// <param name="Why">The reason, for the trip's log line.</param>
    /// <param name="Plain">The job in a player's words, for the story.</param>
    private sealed record HomeJob(string Why, string Plain);

    private HomeJob? _homeJob; // named at the trip's end at home: the move that begins next from home is its check after

    /// <summary>
    /// <c>JourneyFacts.HomeErrandDue</c> (docs/session.md section 149, <c>m6-trip-owes-home</c> and <c>m6-errand-before-out</c>): read by the logistics trip at home, after its buys and the buff bot, before the way back. Named,
    /// the trip makes no way back, so the job starts where she stands, and the known state at home checks after that a move began (<see cref="HomeJobCheckAfter"/>). The story gets the plain sentence once.
    /// </summary>
    private string? HomeErrandAtTripEnd(IGameSessionView session)
    {
        _homeJob = HomeJobAtTripEnd(session);
        if (_homeJob is { } job)
        {
            _story.Add(_clock, AutopilotPlain.StaysInTownFor(job.Plain));
        }

        return _homeJob?.Why;
    }

    /// <summary>
    /// The first job the trip's end, or the known state at home after it, would start from home, in the order they run after the trip ends, each by its owner's own pick read as a probe; or null. Only the order is this
    /// rule's: each job's own checks before are its owner's, and one that holds its job leaves her at home, where the known state takes the way out as after any recall.
    /// </summary>
    private HomeJob? HomeJobAtTripEnd(IGameSessionView session)
    {
        var c = CultureInfo.InvariantCulture;
        if (_errandPending is { } pending && string.Equals(pending.From, JourneyPlans.FromHome, StringComparison.Ordinal))
        {
            return new($"the quest errand {pending.Key} that waited for {(pending.Wait == ErrandWait.Stock ? "its stock trip" : "her way home")} starts from home", QuestPlain(pending.Key)); // ErrandPendingStarts
        }

        if (StopDue() is not null)
        {
            return null; // a stop takes its own way home
        }

        if (_errandAfterTrip && LadderErrandNow(ErrandAsker.AfterTrip, log: false).Call is { } waited && string.Equals(waited.From, JourneyPlans.FromHome, StringComparison.Ordinal))
        {
            return new($"the ladder errand {waited.Quest.Key} that waited for its trip starts from home", QuestPlain(waited.Quest.Key)); // ErrandAfterTrip
        }

        if (VillaOn && !_villaActive && !_questTripActive && VillaSchedule.Decide(VillaRead(session, newBoundary: true)) is { Runs: true } call && call.Token != "status-unread")
        {
            return new($"the villa step {VillaSchedule.Name(call.Step)} ({call.Token}) starts from home after the trip", "work on the villa"); // VillaErrand at the trip's end
        }

        if (_resumeErrand is { } cut)
        {
            return new($"the errand {cut.Key} the order's trip cut runs again from home", QuestPlain(cut.Key)); // the known state at home: ResumeCutErrand
        }

        if (Rating.RatedSwitch.HomeJob(_order, _options.Leases) is { } switching)
        {
            return new(switching, AutopilotPlain.SwitchJob); // the known state at home: OrderAtKnownState, LeaseEndAtKnownState
        }

        if (_order is { State: ScenarioOrderState.Waiting } order && OrderStartsFromHome(order.Kind))
        {
            return new($"the order {order.Id} ({Describe(order)}) is taken at home", "the order you gave her"); // the known state at home: OrderAtKnownState
        }

        if (LadderErrandNow(ErrandAsker.TripEnd, log: false).Call is { } errand)
        {
            return new(string.Create(c, $"the ladder errand {errand.Quest.Key} is due ({errand.Quest.Ladder}) and starts from home: the cycle's check after the trip takes it"), QuestPlain(errand.Quest.Key)); // LadderErrandAtCycle
        }

        if (FinishWorkNow(session, atTripEnd: true) is { } work)
        {
            return new($"the level stop's hold: {work.Why}: the cycle's check after the trip starts it", FinishPlain(work.Goal)); // FinishWorkAtCycle
        }

        return null;
    }

    /// <summary>A quest in a player's words: its name as its file writes it.</summary>
    private string QuestPlain(string key) => (HerQuests.FirstOrDefault(q => string.Equals(q.Key, key, StringComparison.Ordinal)) ?? SpecializeSkills.Find(key)) is { } quest ? "the quest " + AutopilotPlain.Place(quest.Name) : "a quest";

    /// <summary>
    /// Check after for the job the trip's end named (<see cref="HomeJobAtTripEnd"/>): called when a run other than a buff pass begins, and by the known state at home when it reaches its own way out. A run that begins is
    /// named with it; reaching the way out means the job's owner held it (its own check before said why), and a warning names the job: she goes on from home, as after any recall.
    /// </summary>
    /// <param name="began">The state and reason of the run that begins, or null when the known state at home takes its way out.</param>
    private void HomeJobCheckAfter(string? began)
    {
        if (_homeJob is not { } job)
        {
            return;
        }

        _homeJob = null;
        if (began is not null)
        {
            _log.Info(LogCategory, $"autopilot trip: check after the trip's end at home: it named {job.Why}; the move that begins from home: {began} (m6-errand-before-out)");
            return;
        }

        _log.Warn(LogCategory, $"autopilot trip: check after the trip's end at home: it named {job.Why}, and nothing started it (its own check before said why): the way out from home follows (m6-errand-before-out)");
    }
}
