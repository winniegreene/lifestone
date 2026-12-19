using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 8 L: the climb's half of the rule both fights share (<see cref="ShotLedger"/>). The pick's line test (<see cref="LineIsClear"/>) stays as the cheap sieve over many creatures; this is the one check of the one shot about to be paid for, on the server's own launch test.
/// The case that escaped: <see cref="WallHit"/> needs a bolt the tracker took for ours, and a target right under a ledge makes a bolt whose flat heading points back at the player, so the tracker reads "no projectile" and the wall rule never ran (and <see cref="WallStay"/> is outdoors only).
/// </summary>
public sealed partial class FightScenario
{
    private ShotLedger? _shotLedger;

    /// <summary>The <c>indoor_target_band</c> setting, read at each pick on a dungeon (<see cref="Autopilot.IndoorTargetBandMode"/>); null (a plain fight): off.</summary>
    public Func<Autopilot.IndoorTargetBandMode>? IndoorTargetBand { get; init; }

    /// <summary>The <c>shared_fight_answers</c> setting, read where the fight answers a blocked shot and reads the Harm Other level (<see cref="Autopilot.SharedFightAnswersMode"/>); null (a plain fight): off.</summary>
    public Func<Autopilot.SharedFightAnswersMode>? SharedFightAnswers { get; init; }

    /// <summary>The <c>pack_slots_kept_free</c> setting, read at each loot plan (<see cref="Mage.MageLootRules.WithSlotsKeptFree"/>); null keeps the loot thresholds' own.</summary>
    public Func<int?>? PackSlotsKeptFree { get; init; }

    private ShotLedger Shots => _shotLedger ??= new ShotLedger(line => _log.Info(LogCategory, line));

    /// <summary>The casts the shot rule counted and held back, for the tests.</summary>
    internal ShotLedger ShotTally => Shots;

    private string NameOfTarget(IGameSessionView session, uint guid) => session.State.Objects.TryGet(guid, out var o) && !string.IsNullOrEmpty(o.Name) ? o.Name : "unknown";

    /// <summary>
    /// M6 fight targeting (run 9): the least move, in metres, of her or the target that makes a new place for a shot drop (<see cref="ShotLedger.IsDropped(uint, double, in CellFrame, in CellFrame, double)"/>). It is the fight's
    /// own measure of two places that really differ, <see cref="LivePositionGapMetres"/> (above the sticky follow's 0.3 m gap and an interpolation's lag): no new number.
    /// </summary>
    public const double ShotDropMovedMetres = LivePositionGapMetres;

    /// <summary>
    /// True while the shot rule still leaves <paramref name="guid"/> alone from where she stands: the drop belongs to the place it was measured at (<see cref="ShotLedger.IsDropped(uint, double, in CellFrame, in CellFrame, double)"/>:
    /// she or it has moved, or one measured farther than 3 m has come close, and it is back). Reads her position and the target where the fight takes it to stand (<see cref="StandsAt"/>).
    /// </summary>
    private bool ShotDropHolds(IGameSessionView session, uint guid, double clock) =>
        session.State.Self.Position is { } here && session.State.Objects.TryGet(guid, out var o) && StandsAt(session, o) is { } at
            ? Shots.IsDropped(guid, clock, in here, in at, ShotDropMovedMetres)
            : Shots.IsDropped(guid, clock);

    /// <summary><see cref="ShotDropHolds"/> on positions the caller has read already.</summary>
    private bool ShotDropHoldsAt(uint guid, double clock, in CellFrame here, in CellFrame at) => Shots.IsDropped(guid, clock, in here, in at, ShotDropMovedMetres);

    /// <summary>Where she and <paramref name="guid"/> stand now, for a drop's place; null when either position is not known.</summary>
    private static ShotPlace? PlaceOf(IGameSessionView session, uint guid) =>
        session.State.Self.Position is { } here && session.State.Objects.TryGet(guid, out var o) && StandsAt(session, o) is { } at ? new ShotPlace(here, at) : null;

    /// <summary>M6 fight targeting (run 9): the drop's real reason in words, for the life-through lines: what measured it.</summary>
    private string DropReasonOf(uint guid) =>
        Shots.DropKindOf(guid, out var kind) && kind == ShotDropKind.Blocked
            ? "the shot rule dropped it: the shot check before the cast found the bolt's path blocked from where she stood, and no bolt was sent"
            : "the shot rule dropped it: its bolts came to nothing";

    /// <summary>The check before the bolt: true when the shot is blocked and the frame is taken (outdoors a step toward a better line; else the target is dropped and the pick goes on). Nothing is cast and nothing is paid.</summary>
    private bool ShotRefused(IGameSessionView session, double clock, uint guid, uint spellId)
    {
        if (_options.IgnoreLine)
        {
            return false;
        }

        var name = NameOfTarget(session, guid);
        var shot = Shots.Before(session.Actions.Shots, session, spellId, guid, name);
        var mode = SharedFightAnswers?.Invoke() ?? Autopilot.SharedFightAnswersMode.Off;
        var move = Journey.Skirmish.AnswerShot(shot, Journey.Skirmish.ShotFight.GroundFight, mode);
        if (move == Journey.Skirmish.ShotMove.Cast)
        {
            _clearSpotTries.Remove(guid);
            return false;
        }

        if (mode == Autopilot.SharedFightAnswersMode.Report)
        {
            Journey.Skirmish.ReportShot(line => _log.Info(LogCategory, line), _shotSaid, Journey.Skirmish.ShotFight.GroundFight, guid, name, in shot, () => ClearSpotWords(session, guid));
        }

        if (move == Journey.Skirmish.ShotMove.StepToClearSpot)
        {
            if (ClearSpotLeg(session, clock, guid, name))
            {
                return true;
            }

            _clearSpotTries.Remove(guid); // the tries are spent or no spot is there: the drop below, and a new set of tries when it is let back
        }
        else if (WallStay(session, clock))
        {
            return true;
        }

        Shots.Drop(guid, name, clock, "the shot is blocked: " + shot.Why, ShotDropKind.Blocked, PlaceOf(session, guid));
        _missesInARow = 0;
        _phase = Phase.Choose;
        return true;
    }

    private readonly Dictionary<uint, int> _clearSpotTries = [];
    private readonly HashSet<(uint, Journey.Skirmish.ShotFight)> _shotSaid = [];

    /// <summary>The spot a step for a line would take from where she stands, or why none, in words (report only).</summary>
    private string ClearSpotWords(IGameSessionView session, uint guid)
    {
        var wcid = session.State.Objects.TryGet(guid, out var o) ? o.Weenie.WeenieClassId : 0;
        _ = Journey.Skirmish.SpotRound(session, session.State.Self.Position, guid, wcid, _range - Journey.JourneyTravel.ToleranceMetres, out var why);
        return why;
    }

    /// <summary>
    /// <c>shared_fight_answers = on</c>: the step to a clear spot (<see cref="Journey.Skirmish.SpotRound"/>, the fight-back's own spot search) as a leg of the walk, the way <see cref="WallStay"/> walks one; the pick shoots again from there. True when the leg began;
    /// false when the target has had <see cref="Journey.Skirmish.ClearSpotTries"/> steps, or no leg or spot is there: the fight's own drop follows.
    /// </summary>
    private bool ClearSpotLeg(IGameSessionView session, double clock, uint guid, string name)
    {
        var tries = _clearSpotTries.GetValueOrDefault(guid);
        if (tries >= Journey.Skirmish.ClearSpotTries)
        {
            _log.Info(LogCategory, $"clear spot: 0x{guid:X8} ({name}) has had {tries} step(s) for a line and is still blocked: it is dropped");
            return false;
        }

        if (_walk is null || session.State.Self.Position is not { } here || !session.State.Objects.TryGet(guid, out var target))
        {
            return false;
        }

        if (Journey.Skirmish.SpotRound(session, here, guid, target.Weenie.WeenieClassId, _range - Journey.JourneyTravel.ToleranceMetres, out var why) is not { } spot)
        {
            _log.Info(LogCategory, $"clear spot: no spot round her has a line to 0x{guid:X8} ({name}): {why}; it is dropped");
            return false;
        }

        if (!_walk.BeginLegTo(session, clock, in spot, out var leg))
        {
            _log.Warn(LogCategory, $"clear spot: the walk plans no leg to the spot ({leg}); it is dropped");
            return false;
        }

        _clearSpotTries[guid] = tries + 1;
        _walks++;
        NoteLegFrom(session);
        _missesInARow = 0;
        _holdingLogged = false;
        (_legPurpose, _legNote, _legGuid) = (TourPurpose.None, $"a clear line to 0x{guid:X8} ({name})", 0);
        _walkBackCorpse = 0;
        _lootWalkCorpse = 0;
        _walkSight = false;
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"clear spot: the shot at 0x{guid:X8} ({name}) is blocked: step {tries + 1} of {Journey.Skirmish.ClearSpotTries} to 0x{spot.CellId:X8} [{spot.Frame.Origin.X:0.#} {spot.Frame.Origin.Y:0.#}], {why}; the pick shoots again from there; {leg}"));
        _phase = Phase.Walk;
        return true;
    }

    // A delayed impact belongs to its original target. Recording it must not interrupt a newer cast.
    private bool RecordWastedShot(IGameSessionView session, uint guid, double clock, string why) =>
        guid != 0 && Shots.NoteWasted(guid, NameOfTarget(session, guid), clock, why, PlaceOf(session, guid));

    /// <summary>A cast of the current target came to nothing: counted; true when it dropped the target and the pick goes on.</summary>
    private bool WastedDrops(IGameSessionView session, double clock, string why)
    {
        if (!RecordWastedShot(session, _target, clock, why))
        {
            return false;
        }

        _phase = Phase.Choose; // the misses in a row stand: they say this spot is bad, whichever target they were on
        return true;
    }

    /// <summary>
    /// A cast that ended with no bolt taken for hers (<see cref="ShotLedger.EndedWithNoBolt"/>) after her own line came since its send: her kill notice or damage line, or "it resists your spell" naming the target
    /// (<see cref="NoteEarlyResist"/>). ACE sends those lines only to the caster of a projectile that reached its target (<c>SpellProjectile.DamageTarget</c>, SpellProjectile.cs 687-862; the resist, WorldObject_Magic.cs 192
    /// @95ef426d), so her bolt flew, whether or not the tracker took its create for hers (docs/session.md section 150.2). The cast is read as the bolt it was: a kill or a hit through the hit wait, a resist as a resisted bolt.
    /// Null when none came: the cast is one with no bolt (<see cref="NoBoltDrops"/>).
    /// </summary>
    private ScenarioStatus? AnsweredBeforeItsEnd(IGameSessionView session, double clock, double sentAt)
    {
        var resisted = _earlyResistTarget == _target && _earlyResistAt >= sentAt;
        var line = _tally.Kills > _killMark ? "her kill notice" : _tally.DamageLinesDealt > _damageMark ? "her damage line" : resisted ? "its resist of her spell" : null;
        if (line is null)
        {
            return null;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"no-bolt end answered: the server ended the cast at 0x{_target:X8} with no projectile taken for hers, but {line} came {clock - sentAt:0.00} s after the send: her bolt flew, so it is read as the bolt it was, not as a cast with no bolt"));
        if (_tally.Kills > _killMark || _tally.DamageLinesDealt > _damageMark)
        {
            return HitWait(session, clock);
        }

        _earlyResistAt = double.NaN;
        return ResistEndsWait(session, clock);
    }

    /// <summary>
    /// A cast that ended with no bolt and no line of hers (<see cref="AnsweredBeforeItsEnd"/>), booked once on the shot ledger (<see cref="ShotLedger.NoteNoBolt"/>); true when its count dropped the target and the pick goes on.
    /// </summary>
    private bool NoBoltDrops(IGameSessionView session, double clock, in ActionOutcome last)
    {
        if (_target == 0)
        {
            return false;
        }

        var name = NameOfTarget(session, _target);
        var booked = Shots.NoteNoBolt(_target, name, Describe(last));
        if (!booked.CountReached)
        {
            return false;
        }

        Shots.DropWasted(_target, name, clock, booked.Why, PlaceOf(session, _target));
        _phase = Phase.Choose; // as WastedDrops: the misses in a row stand
        return true;
    }
}
