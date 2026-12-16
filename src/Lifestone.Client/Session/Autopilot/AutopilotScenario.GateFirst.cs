using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The next rung first (<see cref="GateFirstRule"/>, docs/session.md section 195.4), in the one place the cycle's check, the level-up's ask and the trip's end share: the gate's trip before any ladder errand
/// (<see cref="GateFirstAtCycle"/>) and the errand's refusal while the next rung is open (<see cref="GateFirstErrandRefusal"/>).
/// </summary>
public sealed partial class AutopilotScenario
{
    private (string Gate, int Level)? _gateFirstAsked; // the gate and the level the cycle's check last made a trip for
    private (uint Id, string Spell, string Gate)? _gateFirstBuying; // the spell the trip was made for, until the book holds it and the story says so
    private string? _gateFirstNoted; // the last reading logged, so one line a reading
    private string? _gateFirstSkipNoted; // the last errand skipped for an open rung, so one line a skip

    /// <summary>
    /// Rule 1, at the cycle's check at home before any ladder errand: the next rung's gate is held and the counters name a scroll of it that the purse pays, now or after the sale of what she carries
    /// (<see cref="LogisticsCounters.GateScrollTrip"/>), so a logistics trip is made from here: it sells first, buys and reads the scrolls (the gate-learn plan, <c>m6-gate-learn-floor</c>), and her pass and the read again of the
    /// rung follow as at any trip home. Null: no trip is made here (the reading is logged once).
    /// </summary>
    private ScenarioStatus? GateFirstAtCycle(IGameSessionView session, Ladder ladder, int level)
    {
        if (!_options.GateFirst || _options.Job != AutopilotJob.LevelUp || _options.Task.Kind != AutopilotTaskKind.Job)
        {
            return null;
        }

        GateFirstBoughtNote(session);
        var atHome = Classify(session.State, _ground) == AutopilotPlace.Home;
        if (!atHome)
        {
            return null;
        }

        var choice = AskRung(session, ladder, level, "the cycle's check, for the gate first", probe: true);
        var held = choice.Reason.StartsWith("gate-held:", StringComparison.Ordinal) ? choice.Reason["gate-held:".Length..] : choice.AheadShut; // the rung ahead of the band is no hold, but its scrolls are bought before the band's lower level
        var trip = held is null ? null : _counters.GateScrollTrip(session.State, held);
        var asked = _gateFirstAsked is { } last && last.Gate == held && last.Level == level;
        if (!GateFirstRule.TripDue(true, atHome, held is null ? choice.Reason : "gate-held:" + held, trip is null ? null : held, asked, out var why))
        {
            if (held is not null)
            {
                GateFirstLog(string.Create(CultureInfo.InvariantCulture, $"ladder: gate first: check before (cycle {_cycle}): level {level}: no trip for the {held} gate's scrolls: {why}: the ladder errand's own rule decides ({GateFirstRule.Token})"));
            }

            return null;
        }

        var verdict = trip!.Value;
        if (_tripLoop.Holding(TripLoopKills()))
        {
            GateFirstLog($"ladder: gate first: check before (cycle {_cycle}): the {held} gate's scrolls are payable, and the trip loop's hold stands: no trip from here ({GateFirstRule.Token})");
            return null;
        }

        _gateFirstAsked = (held!, level);
        var spell = verdict.Learn?.Spell?.Name;
        _gateFirstBuying = verdict.Learn?.Spell is { } bought ? (bought.SpellId, bought.Name, held!) : null;
        _log.Info(LogCategory, $"ladder: gate first: check before (cycle {_cycle}): {why}; the counters call a trip: {verdict.Reason} (trigger={verdict.Trigger})");
        _story.Add(_clock, AutopilotPlain.GateFirstShopping(spell ?? "the spells", AutopilotPlain.Place(_ground.Home.Town), GatePlace(held!)));
        _tripCadence = false;
        CallTrip(session, verdict);
        return BeginRun(AutopilotState.Trip, TripSpec(forced: false), $"the cycle's check at home: the {held} gate's scrolls before any ladder errand ({verdict.Reason})");
    }

    /// <summary>The story says the scroll the gate's trip was made for is bought, once the book holds it.</summary>
    private void GateFirstBoughtNote(IGameSessionView session)
    {
        if (_gateFirstBuying is not { } buying)
        {
            return;
        }

        if (!session.State.Self.Spellbook.IsKnown || !session.State.Self.Spellbook.Knows(buying.Id))
        {
            return;
        }

        _gateFirstBuying = null;
        _story.Add(_clock, AutopilotPlain.GateFirstBought(buying.Spell, AutopilotPlain.Place(_ground.Home.Town), GatePlace(buying.Gate)));
    }

    private void GateFirstLog(string line)
    {
        if (!string.Equals(_gateFirstNoted, line, StringComparison.Ordinal))
        {
            _gateFirstNoted = line;
            _log.Info(LogCategory, line);
        }
    }

    /// <summary>
    /// Rule 2, for the cycle's check, the level-up's ask and the trip's end, after the pick: with the option on, the errand <paramref name="call"/> is refused while the next rung is open to her, by the one read every caller shares
    /// (<see cref="NextRungOpen"/>). A gate held only by lapses of lines she has learned is met by her pass before the rung change, so it counts as open. Null: the errand runs.
    /// </summary>
    private ErrandRefusal? GateFirstErrandRefusal(LadderErrandCall call, int level, bool log)
    {
        if (!_options.GateFirst || _session is not { } session || NextRungOpen(session, level) is not { } open)
        {
            return null;
        }

        if (GateFirstRule.ErrandAllowed(true, true, out var why))
        {
            return null;
        }

        if (log && !string.Equals(_gateFirstSkipNoted, call.Quest.Key + "@" + level, StringComparison.Ordinal))
        {
            _gateFirstSkipNoted = call.Quest.Key + "@" + level;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot quest: key={call.Quest.Key}: skipped at level {level}: {open}; {why}"));
            _story.Add(_clock, AutopilotPlain.ErrandSkippedOpen(QuestPlain(call.Quest.Key), GatePlace(open.Rung)));
        }

        return new ErrandRefusal("next-rung-open", $"the next rung ({open.Rung}) is open to her: {why}");
    }

    /// <summary>The rung that is open to her now, with the reason (the rung read moves her to another rung's ground, or holds her only by lapses her pass recasts), or null when the next rung is shut.</summary>
    private (string Rung, string Why)? NextRungOpen(IGameSessionView session, int level)
    {
        var ladder = _ladder ??= LadderLoader.WarMage;
        var choice = AskRung(session, ladder, level, "the ladder errand's check", probe: true);
        var decision = choice.Decision;
        if (decision.Kind == LadderStepKind.Moved && decision.Rung?.GroundKey is { } key && !string.Equals(key, _ground.Key, StringComparison.Ordinal))
        {
            return (decision.Rung.Key, $"the read moves her to {decision.Rung.Key} ({choice.Reason})");
        }

        if (choice.Reason.StartsWith("gate-held:", StringComparison.Ordinal))
        {
            var shut = choice.Gates.Where(g => !g.Open && !g.Ahead).ToList();
            if (shut.Count > 0 && shut.All(g => RungGateRule.LapseOnly(g.Gate, g.Conditions)))
            {
                var rung = choice.Reason["gate-held:".Length..];
                return (rung, $"the {rung} gate is held only by lines she has learned and her pass recasts ({choice.Reason})");
            }
        }

        return null;
    }
}
