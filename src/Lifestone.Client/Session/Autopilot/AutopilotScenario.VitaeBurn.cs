using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The autopilot's half of the vitae burn (<see cref="VitaeBurn"/>), which follows a failed try at her body (<see cref="BodyRecovery"/>).
/// <list type="number">
/// <item><b>Defer.</b> The death handler asks once, after the re-arm and the re-buff (<see cref="Scenarios.Journey.JourneyFacts.DeferCorpse"/>). The first try is never put off for the vitae (<see cref="DeferCorpseRule"/>); after a failed try the owed body is held for the burn, and the rung and the run's ground are held when a rung below hunts.</item>
/// <item><b>Burn.</b> The cycle's check reads the hold (<c>vitae-held:&lt;rung&gt;</c>), so the run stops <c>rung-moved:&lt;rung below&gt;</c> and the host's restart hunts there.</item>
/// <item><b>Over.</b> The fight ends in a lull once the vitae is gone or the rot is near (<see cref="VitaeBurnt"/>); the cycle's check releases the hold and takes her rung again (<c>rung-moved</c>).</item>
/// <item><b>Fetch.</b> A run on the corpse's ground takes the death's tally and enters the death station again (the cut station's way, 4-R2): the corpse trip by its usual rules (the gate, the approach, the coin and the drop rules).</item>
/// </list>
/// Every step logs one <c>vitae burn:</c> line.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The fight's stop when the vitae burn is over (<see cref="VitaeBurnOver"/>): the cycle ends at once and its check takes her rung again.</summary>
    public static FightStopReason VitaeBurnt { get; } = new("vitae-burnt");

    private bool _vitaeDeferred; // the handler deferred this death's corpse: the tally is handed to the burn when the station ends
    private bool _vitaeOverLogged;
    private bool _vitaeFetch; // this death station is an owed corpse's fetch: no death is counted at its end

    private VitaeBurn Burn => _options.ApproachHolds.Vitae;

    /// <summary>True on the ladder's own climb (the level up job's job, not a quest or a den run).</summary>
    private bool LadderClimb => _options.Job == AutopilotJob.LevelUp && _options.Task.Kind == AutopilotTaskKind.Job;

    private static int IndexOfRung(Ladder ladder, string key)
    {
        for (var i = 0; i < ladder.Rungs.Count; i++)
        {
            if (string.Equals(ladder.Rungs[i].Key, key, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>At the death station's end: a deferred corpse's tally goes to the burn (no longer listening), and the run keeps a new tally of its own.</summary>
    private void VitaeBurnAfterDeath()
    {
        if (!_vitaeDeferred)
        {
            return;
        }

        _vitaeDeferred = false;
        if (_bodyPendingQueue is { } queued && _session is { } queuing)
        {
            _bodyPendingQueue = null;
            _bodyQueue.Add(queued);
            queued.Tally.Dispose();
            _deathTally = new DeathTally();
            _deathTally.Start(queuing);
            _log.Info(LogCategory, $"death recovery: on: the newer body 0x{queued.Tally.LastCorpseGuid:X8} waits behind the older (bodies waiting: {_bodyQueue.Count})");
            return;
        }

        if (_session is not { } session || Burn.Owed is not { } owed)
        {
            return;
        }

        owed.Tally.Dispose(); // the corpse's facts stay; a later death is the new tally's
        _deathTally = new DeathTally();
        _deathTally.Start(session);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"vitae burn: the death station ended with the corpse owed (0x{owed.Tally.LastCorpseGuid:X8} on {owed.GroundKey}); the cycle's check holds {owed.RungKey} and takes the rung below"));
    }

    /// <summary>True in a lull when the burn is over (the vitae gone, or the rot near): the fight ends with <see cref="VitaeBurnt"/>. The wait for the lull is logged once.</summary>
    private bool VitaeBurnOver(IGameSessionView session)
    {
        if (!Burn.Burning || Burn.DueWhy(EffectRules.VitaeValue(session.State.Self.Qualities), _clock) is not { } why)
        {
            return false;
        }

        if (!_departureWait.Quiet(_hostiles, _clock))
        {
            if (!_vitaeOverLogged)
            {
                _vitaeOverLogged = true;
                _log.Info(LogCategory, $"vitae burn: over ({why}): the fight ends in the next lull ({_departureWait.Holding(_hostiles, _clock)})");
            }

            return false;
        }

        _log.Info(LogCategory, $"vitae burn: over ({why}) and the lull came ({LastHitNow()}): the fight ends and the cycle's check takes her rung again");
        return true;
    }

    /// <summary>
    /// At the cycle's check, before the rung is asked: an owed corpse past its rot is forgotten by name; a burn that is over is released (the check then takes her rung again); a released corpse on the run's ground is taken and the death
    /// station entered again for it. Null: the check goes on.
    /// </summary>
    private ScenarioStatus? VitaeBurnCheck(IGameSessionView session)
    {
        if (Burn.Owed is not { } owed)
        {
            return null;
        }

        if (!owed.Released && Burn.DueWhy(EffectRules.VitaeValue(session.State.Self.Qualities), _clock) is { } why)
        {
            Burn.Release();
            ReportBody(BodyEvent.BurnOver, BodyTryEnd.None, "fetch", why, owed.Tally.LastCorpseGuid, _tally.Deaths, "items");
            _log.Info(LogCategory, $"vitae burn: released ({why}): {owed.RungKey} and {owed.GroundKey} are held no more; the corpse is fetched by the run on {owed.GroundKey}");
        }

        return VitaeBurnTake("the cycle's check") ? ResumeDeath() : null;
    }

    /// <summary>A released corpse whose ground is the run's: the tally is taken and the death is pending again, so the known state enters the death station for it (the cut station's way). False when none is taken.</summary>
    private bool VitaeBurnTake(string where)
    {
        if (Burn.Owed is not { Released: true } owed || Burn.TakeFor(cell => string.Equals(owed.GroundKey, _ground.Key, StringComparison.Ordinal) || _ground.InLandblocks(cell)) is not { } tally)
        {
            return false;
        }

        _deathTally?.Dispose();
        _deathTally = tally;
        _deathPending = true;
        _vitaeFetch = true; // the death was counted when the corpse was deferred: the fetch's station end does not count it again
        _context.Facts.CorpseRotLevel = owed.LevelAtDeath; // the rot's level, and the mark that the station enters again from where the body stands
        _bodyTryFacts = DeathFacts.From(tally);
        _story.Add(_clock, AutopilotPlain.BodySecondTry(_ground.Name, EffectRules.VitaeValue(_session!.State.Self.Qualities) >= 1f)); // the clock's rot is no proof (ACE rots a body only while its landblock is loaded): the try looks

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"vitae burn: {where}: the run is on {_ground.Key}: the owed corpse 0x{tally.LastCorpseGuid:X8} in cell 0x{owed.CorpseCell:X8} is fetched now ({_clock - owed.DiedAt:0} s after the death; ACE's rot time {VitaeBurn.RotSeconds(owed.LevelAtDeath):0} s)"));
        return true;
    }
}
