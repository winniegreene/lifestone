using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// M6 sprint (<c>m6-session-top-up</c>, docs/session.md section 191; section 149's open item, run 7): her measured use survives a relaunch in the checkpoint, as the bind's proof, the portal tie and the big pack rule's state do
/// (<see cref="AutopilotCheckpoint.ReadSupplyUse"/>), and the session's first audit tops up what would not last (<see cref="SupplyTopUp"/>).
/// <list type="bullet">
/// <item><b>Carried.</b> Read at the start before the checkpoint's load (the record is the character's, not the run's) and put in the session's pack memory (<see cref="PackRoomMemory.Carry"/>); a reconnect's new read model is given
/// it at its audit. Each checkpoint write keeps the session's own record when it has one, else the carried one.</item>
/// <item><b>Check before.</b> The kit check's counts (the counters just ran), each stock line's target and how it was read: <c>autopilot audit supplies: ...</c>.</item>
/// <item><b>Act.</b> A line under its target makes the audit's trip (<c>trigger=session-top-up</c>, forced: the counters read every line over its trip line). With a hostile on her it is deferred, and the counters call the trip at
/// the trip line as before.</item>
/// <item><b>Check after.</b> On the audit's pass after the trip, each short line is read again against its target; one still under it is a WARN.</item>
/// </list>
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>Her measured use as last known to the run: the checkpoint's at the start, then the session's own (<see cref="SupplyUseNow"/>).</summary>
    private SupplyUse? _supplyUse;

    /// <summary>Read at the start, before the checkpoint's load: the record is the character's (<see cref="AutopilotCheckpoint.ReadSupplyUse"/>).</summary>
    private void RecallSupplyUse()
    {
        var use = AutopilotCheckpoint.ReadSupplyUse(_checkpoints!, _context.Character, _characterGuid, out var why);
        _log.Info(LogCategory, use is null
            ? $"autopilot supplies: no measure of her use is carried: {why} ({SupplyTopUp.Tag})"
            : $"autopilot supplies: her use carried from {why}: {use.Line()} ({SupplyTopUp.Tag})");
        if (use is null)
        {
            return;
        }

        _supplyUse = use;
        if (_session is { } session)
        {
            PackRoomMemory.For(session.State).Carry(use);
        }
    }

    /// <summary>Her measured use to write: the session's own record when it has one, else the one carried (kept for a reconnect's new read model).</summary>
    private SupplyUse? SupplyUseNow()
    {
        if (_session is { } session && PackRoomMemory.For(session.State).UseRecord is { } record)
        {
            _supplyUse = record;
        }

        return _supplyUse;
    }

    /// <summary>
    /// The kit check's read of her supplies at the session's first audit (<see cref="SupplyTopUp.Read"/>), once an audit, logged (check before) with its source and every short line when the rule reads this audit; a later audit of the
    /// session gets a reading that does not apply, and logs nothing.
    /// </summary>
    private TopUpReading TopUpRead(GameState state, StartupAudit audit)
    {
        if (audit.TopUp is { } read)
        {
            return read;
        }

        var memory = PackRoomMemory.For(state);
        if (memory.UseRecord is null)
        {
            memory.Carry(_supplyUse); // a reconnect's new read model: the record the run carried
        }

        var reading = SupplyTopUp.Read(TripReader, memory, _ground.Key);
        audit.TopUp = reading;
        if (reading.Applies)
        {
            _log.Info(LogCategory, StartupAudit.Line("supplies", string.Create(CultureInfo.InvariantCulture, $"check before: the session's first audit ({SupplyTopUp.Tag}): {reading.Source}; {(reading.Short.Count == 0 ? "every restockable line at or over its target" : "under the target: " + string.Join(", ", reading.Short.Select(s => s.Text)))}"), reading.Short.Count == 0 ? "none" : "a trip first (below), unless the counters' own trip is due"));
        }

        return reading;
    }

    /// <summary>The top-up's trip (act), or null when none is due: no line short, a trip already tried this audit, or a hostile on her (then deferred, said once).</summary>
    private ScenarioStatus? TopUpTrip(StartupAudit audit, TopUpReading reading)
    {
        if (!reading.Applies || reading.Short.Count == 0 || audit.TripTried)
        {
            return null;
        }

        var what = string.Join(',', reading.Short.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Line.Name} {s.Held}<{s.Target}")));
        if (TopUpHeldInPlace(what))
        {
            return null;
        }

        if (audit.Attacker is not null)
        {
            _log.Info(LogCategory, StartupAudit.Line("supplies", $"the session's top-up is due ({what})", "deferred: a hostile is on it: the fight fights back first (D88); the counters call the trip at the trip line as before (" + SupplyTopUp.Tag + ")"));
            return null;
        }

        audit.TripTried = true;
        audit.TopUpTrip = true;
        audit.Kit = "trip";
        _log.Info(LogCategory, StartupAudit.Line("supplies", $"short of the session's start target: {what}", $"a trip to {_ground.Home.Town} first (trigger={JourneyPlans.TripTopUp}: forced, the counters read every line over its trip line; the session's first visit buys to the profile's keeps)"));
        HandOverKitLine($"stale: {what}: the session's top-up");
        Notice(audit, $"the supplies would not last ({what}): a trip to {_ground.Home.Town} first");
        audit.Note($"made a supply top-up trip to {_ground.Home.Town}");
        return BeginRun(AutopilotState.Trip, TopUpTripSpec, "audit: the session's top-up (" + what + ")");
    }

    /// <summary>Check after: on the audit's pass after the top-up's trip, each short line read again against its target; a line still under it is a WARN.</summary>
    private void TopUpCheckAfter(StartupAudit audit, LogisticsCounters counters)
    {
        if (!audit.TopUpTrip || audit.TopUpChecked || audit.TopUp is not { } reading)
        {
            return;
        }

        audit.TopUpChecked = true;
        var still = new List<string>();
        var met = new List<string>();
        foreach (var s in reading.Short)
        {
            var i = LineIndexOf(counters, s);
            var held = i < 0 ? -1 : counters.HeldOf(i);
            var (bought, target) = i >= 0 && s.Remedy is not null ? (counters.LineAt(i).Name, counters.LineAt(i).Keep) : (s.Line.Name, s.Target); // a kit's count is by the ware it is bought in now
            (held >= target ? met : still).Add(string.Create(CultureInfo.InvariantCulture, $"{s.Line.Name} {s.Held} -> {(bought == s.Line.Name ? string.Empty : bought + " ")}{(held < 0 ? "not counted" : held.ToString(CultureInfo.InvariantCulture))} (target {target})"));
        }

        if (still.Count == 0)
        {
            _log.Info(LogCategory, StartupAudit.Line("supplies", "check after the top-up's trip: " + string.Join(", ", met), "none (" + SupplyTopUp.Tag + ")"));
        }
        else
        {
            _log.Warn(LogCategory, StartupAudit.Line("supplies", "check after the top-up's trip: still under the target: " + string.Join(", ", still) + (met.Count == 0 ? string.Empty : "; met: " + string.Join(", ", met)), "none: the counters call the next trip at the trip line (" + SupplyTopUp.Tag + ")"));
        }
    }

    private static int LineIndexOf(LogisticsCounters counters, TopUpLine line) =>
        line.Remedy is { } kind ? Enumerable.Range(0, counters.LineCount).Where(i => counters.RemedyAt(i) == kind).FirstOrDefault(-1) : LineIndexOf(counters, line.Line.Wcid);

    private static int LineIndexOf(LogisticsCounters counters, uint wcid)
    {
        for (var i = 0; i < counters.LineCount; i++)
        {
            if (counters.LineAt(i).Wcid == wcid)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The top-up's logistics spec: forced, under its own trigger (<see cref="JourneyPlans.TripTopUp"/>).</summary>
    internal static StationSpec TopUpTripSpec { get; } = new(LogisticsStation.StationName, StationKinds.Logistics, null, 600, new Dictionary<string, string>(StringComparer.Ordinal) { [JourneyPlans.TripArgument] = JourneyPlans.TripTopUp });
}
