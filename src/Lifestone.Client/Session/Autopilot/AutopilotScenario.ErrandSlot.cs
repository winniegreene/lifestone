using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The ladder errand's three answers, each in one place (docs/session.md section 195.1): whether one is due now (<see cref="LadderErrandNow"/>, every guard the cycle's check, the fight's level-up and the trip's end read), what
/// holds the way's one errand and what frees it (<see cref="ErrandSlotTake"/>, <see cref="ErrandSlotFree"/>), and when an errand is callable again (<see cref="ErrandAgain"/>).
/// </summary>
public sealed partial class AutopilotScenario
{
    private bool _questTripTried; // the way's one errand is held for this trip: written only by ErrandSlotTake, ErrandSlotHoldForTask and ErrandSlotFree
    private string? _errandSlotBy; // what holds it, in a line's words
    private bool _errandSlotRefusalLogged; // the way home's refusal for the slot was logged for this hold
    private int _wayEnds; // the logistics trips and deaths ended this run: each frees the slot, and an errand waiting to be called again counts them
    private readonly ErrandAgain _again = new();
    private readonly HashSet<string> _errandCheckRefused = new(StringComparer.Ordinal); // the cycle's check's refusals logged this cycle, by token
    private int _errandCheckRefusedCycle = -1;
    private bool _errandQuestsOffLogged;

    /// <summary>Who asks whether a ladder errand is due now.</summary>
    private enum ErrandAsker
    {
        /// <summary>The cycle's check (<see cref="LadderErrandAtCycle"/>).</summary>
        Cycle,

        /// <summary>The fight at a level-up (<see cref="LadderErrandDueAtLevel"/>): a yes ends the fight, for the next cycle's check.</summary>
        LevelUp,

        /// <summary>The logistics trip's end at home (<see cref="HomeJobAtTripEnd"/>): a probe of the check after it, so the gates that end clears are not read.</summary>
        TripEnd,
    }

    /// <summary>A guard's refusal of a ladder errand now.</summary>
    /// <param name="Token">The guard's name.</param>
    /// <param name="Why">The refusal in a line's words.</param>
    private sealed record ErrandRefusal(string Token, string Why);

    /// <summary>The answer to "is a ladder errand due now?": the errand to start, or the guard's refusal (both null: none is due).</summary>
    /// <param name="Call">The errand the cycle's check starts.</param>
    /// <param name="Refusal">The guard that refused, before any pick.</param>
    private readonly record struct ErrandNow(LadderErrandCall? Call, ErrandRefusal? Refusal);

    /// <summary>What holds the way's one errand for this trip, in a line's words, or null while it is free.</summary>
    private string? ErrandSlotHolder => _questTripTried ? _errandSlotBy ?? "an errand" : null;

    /// <summary>
    /// A started errand takes the way's one errand (docs/session.md section 83): a ladder errand and a trophy's turn-in hold it until a logistics trip or a death ends, so a way home calls one errand a trip and never loops.
    /// The owner's order, the start quest, a kill task's talk and the villa's stone fetch are no way home's errand: each holds it only while it runs, as every asker refuses while an errand runs. A trophy takes the trophies' own slot too.
    /// </summary>
    private void ErrandSlotTake(QuestReason reason, string key, bool ladder)
    {
        _trophyTripTried |= reason.Purpose == QuestPurpose.Trophy;
        var what = SlotWord(reason.Purpose, ladder) + " " + key;
        if (reason.Purpose is QuestPurpose.Order or QuestPurpose.StartQuest or QuestPurpose.KillTask or QuestPurpose.VillaWrit || (reason.Purpose == QuestPurpose.Resume && !ladder))
        {
            _log.Info(LogCategory, $"autopilot quest: key={key}: {what} holds the way's one errand only while it runs: it is no way home's errand (m6-errand-slot)");
            return;
        }

        (_questTripTried, _errandSlotBy, _errandSlotRefusalLogged) = (true, what, false);
        _log.Info(LogCategory, $"autopilot quest: key={key}: {what} takes the way's one errand for this trip; a logistics trip's or a death's end frees it (m6-errand-slot)");
    }

    private static string SlotWord(QuestPurpose purpose, bool ladder) => purpose switch
    {
        QuestPurpose.Ladder => "the ladder errand",
        QuestPurpose.Trophy => "the trophy turn-in",
        QuestPurpose.Order => "the order's errand",
        QuestPurpose.StartQuest => "the start quest",
        QuestPurpose.KillTask => "the kill task's talk",
        QuestPurpose.VillaWrit => "the villa's stone fetch",
        QuestPurpose.Resume => ladder ? "the ladder errand taken up again" : "the errand taken up again",
        _ => "the errand",
    };

    /// <summary>A task holds both slots: the D58 trophy errand and the ladder errands are the job's, never called on a task's way home.</summary>
    private void ErrandSlotHoldForTask() => (_questTripTried, _trophyTripTried, _errandSlotBy) = (true, true, "the task");

    /// <summary>A logistics trip or a death ended: the way's one errand and the trophies' slot are free, and an errand waiting for a way's end is callable again.</summary>
    private void ErrandSlotFree(string reason)
    {
        _wayEnds++;
        if (_questTripTried)
        {
            _log.Info(LogCategory, $"autopilot quest: {reason}: the way's one errand, held by {ErrandSlotHolder}, is free again (m6-errand-slot)");
        }

        (_questTripTried, _trophyTripTried, _cutErrandRanAgain, _errandSlotBy) = (false, false, false, null);
    }

    /// <summary>The way home finds the slot held: logged once a hold, so the line names why no ladder errand is called there.</summary>
    private bool ErrandSlotRefusesWayHome(string why)
    {
        if (ErrandSlotHolder is not { } holder)
        {
            return false;
        }

        if (!_errandSlotRefusalLogged)
        {
            _errandSlotRefusalLogged = true;
            _log.Info(LogCategory, $"autopilot quest: {why}: no ladder errand is called on this way home: the way's one errand is held this trip by {holder}; a logistics trip's or a death's end frees it (m6-errand-slot)");
        }

        return true;
    }

    /// <summary>The errand <paramref name="key"/> ended undone and still callable (<paramref name="why"/>): it waits for the next way's end, and the promise in words.</summary>
    private string ErrandCallableAgain(string key, string why)
    {
        _again.AfterWayEnd(key, _wayEnds, why);
        return _again.Text(key, _wayEnds, _cycle);
    }

    /// <summary>The errands held for the rest of this cycle: what <see cref="AutopilotQuestRule.LadderCalls"/> refuses as <see cref="AutopilotQuestRule.HeldThisCycle"/>.</summary>
    private IReadOnlyDictionary<string, string> QuestsHeld => _again.HeldIn(_cycle);

    /// <summary>A scripted test's hold of <paramref name="key"/> for the rest of the cycle, as a sub-fight's leave holds it.</summary>
    internal void QuestHeldForTest(string key, string why) => _again.HoldForCycle(key, _cycle, why);

    /// <summary>The cycle <paramref name="ended"/> ended: the errands held for it are named, callable again from the next.</summary>
    private void ErrandsHeldCycleEnded(int ended)
    {
        if (_again.HeldIn(ended) is { Count: > 0 } held)
        {
            _log.Info(LogCategory, $"autopilot quest: the cycle ended: {string.Join(", ", held.Keys)} held for that cycle may be called again");
        }
    }

    /// <summary>
    /// When the errand <paramref name="key"/>, which <paramref name="purpose"/> called and which ended undone, is called again, in a line's words: its set-aside, the order that ended with it, the villa's or the kill task's own
    /// call, the trophies' slot, or its <see cref="ErrandAgain"/> state.
    /// </summary>
    private string CallAgainText(string key, QuestPurpose purpose) =>
        AsideNow(key) ? AsideText(key)
        : purpose switch
        {
            QuestPurpose.Order => "its order ended with it: nothing calls it again unasked",
            QuestPurpose.VillaWrit => "the villa's schedule asks for it again at its next boundary",
            QuestPurpose.KillTask => "the kill task's own call asks it again, within its tries",
            QuestPurpose.Trophy => "the trophy stays held; " + ErrandAgain.AfterWayEndText,
            QuestPurpose.StartQuest when QuestOf(key)?.Ladder is null => "the start quest is asked once a process run: nothing calls it again unasked",
            _ => _again.Text(key, _wayEnds, _cycle),
        };

    // ------------------------------------------------------------------------------------------------ is a ladder errand due now

    /// <summary>
    /// The one answer to "is a ladder errand due now?" for the cycle's check, the fight's level-up and the trip's end: every guard (<see cref="LadderErrandGate"/>), then the pick over the errands callable now
    /// (<see cref="LadderErrandCalled"/>). The level-up ends the fight only on its yes, so the cycle's check that follows takes the same errand.
    /// </summary>
    /// <param name="asker">Who asks.</param>
    /// <param name="log">False for a probe: no decision line.</param>
    private ErrandNow LadderErrandNow(ErrandAsker asker, bool log)
    {
        if (LadderErrandGate(asker, out var input) is { } refused)
        {
            return new(null, refused);
        }

        if (asker == ErrandAsker.Cycle)
        {
            LadderCheckAsked();
        }

        var atHome = asker == ErrandAsker.TripEnd || (_session is { } s && Classify(s.State, _ground) == AutopilotPlace.Home); // at home the next move is the walk out (AutopilotQuestRule.EarlyTag)
        var call = LadderErrandCalled(input!, AskerWords(asker), log, beforeOut: atHome, atTripEnd: asker == ErrandAsker.TripEnd);
        return new(asker == ErrandAsker.TripEnd && call is not null && !string.Equals(call.From, JourneyPlans.FromHome, StringComparison.Ordinal) ? null : call, null);
    }

    private static string AskerWords(ErrandAsker asker) => asker switch
    {
        ErrandAsker.Cycle => "the cycle's check",
        ErrandAsker.LevelUp => "the level-up's ask",
        _ => "the check after the trip",
    };

    /// <summary>
    /// The guards before the pick, in one place, or null when they pass (<paramref name="input"/> then holds the rule's inputs). The cycle's check asks once a cycle, and its chain (<c>m6-errand-chain</c>) passes that ask and the way's one
    /// errand. The trip's end does not read what that end clears: the cycle's one ask, the way's one errand and the trip owed.
    /// </summary>
    private ErrandRefusal? LadderErrandGate(ErrandAsker asker, out TrophyQuestInput? input)
    {
        input = null;
        var after = _errandChainAfter;
        if (_options.Job != AutopilotJob.LevelUp || _options.Task.Kind != AutopilotTaskKind.Job)
        {
            return new("not-the-job", "the run is not the level up job's own loop");
        }

        if (asker == ErrandAsker.Cycle && _errandCycleAsked == _cycle && after is null)
        {
            return new("asked", "it asked once in this cycle already, and no errand has ended since");
        }

        if (!_options.LadderQuests)
        {
            return new("quests-off", $"the ladder quests are off ({AutopilotOptions.LadderQuestsOption})");
        }

        if (_questTripActive)
        {
            return new("errand-runs", $"the errand {_questKey} runs");
        }

        if (asker != ErrandAsker.TripEnd && after is null && ErrandSlotHolder is { } holder)
        {
            return new("slot", $"the way's one errand is held this trip by {holder}; a logistics trip's or a death's end frees it");
        }

        if (asker == ErrandAsker.LevelUp && _rung is null)
        {
            return new("no-rung", "no rung is chosen yet");
        }

        if (!_startQuestAsked && StartQuestKey is { } start)
        {
            return new("start-quest", $"the start quest {start} is named and not asked yet: it goes first, at the run's start (AutopilotScenario.StartQuest.cs); the ladder errands are asked after it");
        }

        if ((asker != ErrandAsker.TripEnd && _tripPending) || _errandRoomPending is not null)
        {
            return new("owed", $"{(_tripPending && asker != ErrandAsker.TripEnd ? "a trip is owed" : "a sale waits")}{(_errandRoomPending is { } waiting ? " for the errand " + waiting.Key : string.Empty)}, and it goes first");
        }

        input = LadderInput();
        return input is null ? new("no-input", "the ladder errands' inputs are unread") : null;
    }

    /// <summary>The cycle's check's refusal, logged: the start quest's each time, the quests off once a run, and every other once a cycle by its guard's name.</summary>
    private void LadderCheckRefused(int level, ErrandRefusal refused)
    {
        if (refused.Token == "start-quest")
        {
            _log.Info(LogCategory, $"autopilot quest: check before: {refused.Why} (m6-errand-chain)");
            return;
        }

        if (refused.Token == "owed")
        {
            // M7 S3 (scenario#2, #3): an errand begun while a trip is owed or a sale waits would end that trip unmade; the chain, if open, waits for the next cycle's check
            if (_errandCycleAsked != _cycle)
            {
                _errandCycleAsked = _cycle;
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot quest: the cycle's check at level {level} asks no ladder errand in cycle {_cycle}: {refused.Why}; the next cycle's check asks again (m7-errand-owed-trip)"));
            }

            return;
        }

        if (refused.Token == "quests-off")
        {
            if (!_errandQuestsOffLogged)
            {
                _errandQuestsOffLogged = true;
                _log.Info(LogCategory, $"autopilot quest: the cycle's check asks no ladder errand: {refused.Why}; logged once a run");
            }

            return;
        }

        if (_errandCheckRefusedCycle != _cycle)
        {
            _errandCheckRefusedCycle = _cycle;
            _errandCheckRefused.Clear();
        }

        if (_errandCheckRefused.Add(refused.Token))
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot quest: the cycle's check at level {level} asks no ladder errand in cycle {_cycle}: {refused.Why} (m6-errand-at-cycle)"));
        }
    }
}
