using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

public sealed partial class FightScenario
{
    // Only the autopilot that actually left a losing fight can give the next fight this evidence.
    // A larger monster level or a crowded room on its own says nothing about this mage's odds.
    internal readonly record struct RoomEnemy(uint Id, uint Kind, CellFrame At);

    internal sealed record LostRoom(uint Player, int Level, HuntingGround Ground, uint Cell, List<RoomEnemy> Group, double Until)
    {
        internal bool Used { get; set; }

        internal bool Applies(uint player, int level, HuntingGround ground, double now) =>
            !Used && now < Until && Player == player && Level == level &&
            ground.Kind == GroundKind.Dungeon && ground.WalkKey == Ground.WalkKey;
    }

    internal LostRoom? RetryRoom { get; set; }

    private sealed record CornerPull(uint[] Enemies, double Started, CellFrame[] Trail, uint Room)
    {
        internal double? Arrived { get; set; }
        internal double? Peeking { get; set; }
    }

    private CornerPull? _cornerPull;

    private List<RoomEnemy> RoomGroup(IGameSessionView session, uint cell, LostRoom? prior = null)
    {
        List<RoomEnemy> group = [];
        foreach (var body in session.State.Objects.All)
        {
            var kind = body.Weenie.WeenieClassId;
            if (_ground.RoleOf(kind) is null || _killed.Contains(body.Guid) || body.Health is <= 0 ||
                body.Motion is { Forward: WorldObjectTable.DeadMotionLowWord } ||
                StandsAt(session, body) is not { } at)
            {
                continue;
            }

            // The first pursuer can cross the threshold between the server's position and this frame.
            // Only a recognized member of this group can count from an adjoining cell.
            if (at.CellId == cell || (prior is not null && _ground.StoreyOf(at.CellId) == _ground.StoreyOf(cell) &&
                prior.Group.Exists(c => c.Id == body.Guid && c.Kind == kind && Metres(c.At, at) <= 6)))
            {
                group.Add(new(body.Guid, kind, at));
            }
        }

        return group;
    }

    internal LostRoom? RecordLostRoom(IGameSessionView session)
    {
        var self = session.State.Self;
        if (PullRunning || _options.ArenaHere || _ground.Kind != GroundKind.Dungeon || _walk is null ||
            self.Qualities.Level <= 0 || self.Position is not { } here || !_ground.IsWalkable(here.CellId) ||
            OnlyACasterDoes(session, "the pull of a group to a corner, which a bolt begins and bolts end"))
        {
            return null;
        }

        var group = RoomGroup(session, here.CellId);
        if (group.Count < 2 || !group.Exists(c => IsTargetWcid(c.Kind)))
        {
            return null;
        }

        _log.Info(LogCategory, $"corner: lost the race in {_ground.Key} 0x{here.CellId:X8} against {group.Count} creatures. Check for cover on the next approach.");
        // GroundFailed holds the approach for one buff cycle. Leave fifteen minutes
        // for the next walk after that hold, without shortening or overriding it.
        return new(self.Guid, self.Qualities.Level, _ground, here.CellId, group, session.Clock.Now + SetAsides.CycleSeconds + 900);
    }

    // Called only on the normal tour's first clear shot. Preserve its exact pick when there is no pull.
    private bool TryCornerPull(IGameSessionView session, double clock, CellFrame here, uint target)
    {
        var self = session.State.Self;
        if (PullRunning || RetryRoom is not { } room || !room.Applies(self.Guid, self.Qualities.Level, _ground, clock) ||
            _walk is null || (_walk.LegGoalCell != room.Cell && here.CellId != room.Cell))
        {
            return false;
        }

        if (_options.IgnoreLine || _legAsk != LegAsk.None || _walk.JumpInFlight || session.Actions.ActionBusyReason is not null)
        {
            _log.Info(LogCategory, $"corner: no free walk with a checked line into 0x{room.Cell:X8}");
            return false;
        }

        var group = RoomGroup(session, room.Cell, room);
        if (!group.Exists(c => c.Id == target && Metres(here, c.At) <= 16))
        {
            _log.Info(LogCategory, $"corner: sight target 0x{target:X8} outside the close group in 0x{room.Cell:X8}");
            return false;
        }

        // Respawns get new GUIDs. Require the same mix, including avoided creatures that can still hit us.
        room.Used = true;
        if (!group.Select(c => c.Kind).Order().SequenceEqual(room.Group.Select(c => c.Kind).Order()))
        {
            _log.Info(LogCategory, $"corner: group changed in 0x{room.Cell:X8} ({room.Group.Count} then, {group.Count} now), taking the shot");
            return false;
        }

        var previous = here;
        var distance = 0.0;
        var floor = _ground.StoreyOf(here.CellId);
        for (var i = _breadcrumbs.Count - 1; i >= 0; i--)
        {
            var back = _breadcrumbs[i];
            distance += Metres(previous, back);
            previous = back;
            if (distance > 21 || floor < 0 || _ground.StoreyOf(back.CellId) != floor)
            {
                break;
            }

            if (distance < 12 || Metres(here, back) < 8 || Math.Abs(back.Origin.Z - here.Origin.Z) > 1 ||
                back.CellId == room.Cell || !_ground.IsWalkable(back.CellId) || _ground.IsNoGo(back.CellId) ||
                group.Exists(c => _walk.HasClearLine(back, c.At)))
            {
                continue;
            }

            _walk.Abandon();
            _walkSight = false;
            _sightSaw = 0;
            if (!_walk.BeginLegTo(session, clock, back, out var leg))
            {
                _log.Info(LogCategory, $"corner: no route back ({leg}), picking again");
                _phase = Phase.Choose;
                return true;
            }

            _walks++;
            NoteLegFrom(session);
            (_legPurpose, _legNote, _legGuid) = (TourPurpose.None, "corner", 0);
            _target = 0;
            // Walking back appends to the breadcrumb list. Keep the approach as it was.
            _cornerPull = new(group.Select(c => c.Id).ToArray(), clock, [.. _breadcrumbs.Skip(i), here], room.Cell);
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"corner: draw 0x{target:X8} out of 0x{room.Cell:X8} to cover {distance:0.#} m back. {leg}"));
            return true;
        }

        _log.Info(LogCategory, $"corner: no cover on the way into 0x{room.Cell:X8}, taking the shot");
        return false;
    }

    // A quiet attacker can still be one cast from death. Continue only a confirmed hit from
    // this cover, without extending the threat timer or following a creature back into the room.
    private sealed class CoveredFight(uint[] enemies, CellFrame spot, double until)
    {
        internal readonly uint[] Enemies = enemies;
        internal readonly CellFrame Spot = spot;
        internal readonly double Until = until;
        internal double LastHit = double.NegativeInfinity;
        internal int Remaining = 2;
        internal CornerPull? Trail;
    }

    private CoveredFight? _covered;

    internal void ReachedCover(uint[] enemies, CellFrame spot, double clock) =>
        _covered = new(enemies, spot, clock + 35);

    private bool FinishFromCover(IGameSessionView session, double clock, CellFrame here)
    {
        var guid = _lifeGuid;
        var objects = session.State.Objects;
        if (_covered is not { } cover || clock >= cover.Until || clock - cover.LastHit > 1.5 ||
            cover.Remaining == 0 || _lifeTook <= 0 || !cover.Enemies.Contains(guid) ||
            Metres(here, cover.Spot) > 2 || _killed.Contains(guid) || TargetGone(objects, guid) ||
            !objects.TryGet(guid, out var enemy) || !IsTargetWcid(enemy.Weenie.WeenieClassId) ||
            LineIsClear(session, here, guid) || !LifeThroughPlans(session, clock, here, guid) ||
            _lifePlan is not { Kind: LifePlanKind.Cast, HealthKnown: true, TargetHealth: > 0 } ||
            _lifePlan.TargetHealth > cover.Remaining * _lifeTook)
        {
            return false;
        }

        cover.Remaining--;
        _log.Info(LogCategory, $"corner: finishing 0x{guid:X8} from cover, estimated {_lifePlan.TargetHealth} health after a hit of {_lifeTook}");
        return true;
    }

    // A swing before we withdrew does not prove a bolt can pass the corner now.
    private bool AtCover(IGameSessionView session, in CellFrame here, uint id) =>
        _covered is { } cover && session.Clock.Now < cover.Until && cover.Enemies.Contains(id) && Metres(here, cover.Spot) <= 2;

    private bool CoverLine(IGameSessionView session, in CellFrame from, uint id, in CellFrame at, uint kind)
    {
        if (session.Actions.Shots is not { } shots)
        {
            return _walk!.HasClearLine(in from, in at);
        }

        var shot = shots.CheckFrom(session, SpellId, id, in from);
        return shot.Answer switch
        {
            ShotAnswer.Clear => true,
            ShotAnswer.Blocked => false,
            _ => shot.Touching ? _walk!.HasClearLine(from, at) : shots.ReachWorld(session)?.Clear(in from, in at, kind) == true,
        };
    }

    private int FiringLines(IGameSessionView session, CornerPull pull, CellFrame from, out uint target)
    {
        target = 0;
        var visible = 0;
        foreach (var id in pull.Enemies)
        {
            if (_killed.Contains(id) || TargetGone(session.State.Objects, id) ||
                !session.State.Objects.TryGet(id, out var body) || StandsAt(session, body) is not { } at ||
                !CoverLine(session, from, id, at, body.Weenie.WeenieClassId))
            {
                continue;
            }

            visible++;
            if (target == 0 && IsTargetWcid(body.Weenie.WeenieClassId) && Metres(from, at) <= _range)
            {
                target = id;
            }
        }

        return visible;
    }

    private bool StepOut(IGameSessionView session, double clock, CornerPull pull, CellFrame here)
    {
        if (_walk is null || _walk.JumpInFlight || session.Actions.ActionBusyReason is not null)
        {
            return false;
        }

        // Only retrace the safe side of the approach. Prefer exposing one enemy, then the shortest step.
        var floor = _ground.StoreyOf(here.CellId);
        var best = (Exposure: int.MaxValue, Distance: double.MaxValue);
        CellFrame? goal = null;
        var trail = session.Actions.Shots?.FiringSpots(session, pull.Trail) ?? pull.Trail;
        foreach (var spot in trail)
        {
            if (spot.CellId == pull.Room || floor < 0 || _ground.StoreyOf(spot.CellId) != floor ||
                Math.Abs(spot.Origin.Z - here.Origin.Z) > 1 || !_ground.IsWalkable(spot.CellId) || _ground.IsNoGo(spot.CellId))
            {
                break;
            }

            var distance = Metres(here, spot);
            if (distance is < 1 or > 16)
            {
                continue;
            }

            var exposure = FiringLines(session, pull, spot, out var target);
            if (target != 0 && (exposure, distance).CompareTo(best) < 0)
            {
                best = (exposure, distance);
                goal = spot;
            }
            else if (goal is { } current && target != 0 && distance > best.Distance &&
                distance <= best.Distance + _ground.Walk.StopWithinMetres && Metres(spot, current) < 0.6)
            {
                // The walker stops within a radius. Aim just beyond the edge and release on
                // the first actual clear frame, still on the safe side of the threshold.
                goal = spot;
            }
        }

        if (goal is not { } edge || !_walk.BeginLegTo(session, clock, edge, out var leg))
        {
            return false;
        }

        _walks++;
        NoteLegFrom(session);
        _walkSight = false;
        (_legPurpose, _legNote, _legGuid) = (TourPurpose.None, "corner edge", 0);
        pull.Peeking = clock;
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"corner: step out {best.Distance:0.0} m for a checked bolt line to {best.Exposure}/{pull.Enemies.Length}. {leg}"));
        return true;
    }

    // When a pursuer came to us the step is still available. Use it once before the tour
    // sends us back into the same pack after killing that first pursuer.
    private bool ContinueFromCover(IGameSessionView session, double clock, CellFrame here)
    {
        if (_covered is not { Trail: { } pull } cover || clock >= cover.Until || PullRunning ||
            Metres(cover.Spot, here) > 2 || !pull.Enemies.Any(TargetDeadOrGone))
        {
            return false;
        }

        cover.Trail = null;
        if (!StepOut(session, clock, pull, here))
        {
            return false;
        }

        _cornerPull = pull;
        _phase = Phase.Walk;
        return true;
    }

    // A sighting during the return must not cancel it. At cover give the pursuers a short
    // chance to round the corner, then let the normal picker read their new positions.
    private void StepCornerPull(IGameSessionView session, double clock, FightWalkStatus status, CornerPull pull)
    {
        if (pull.Arrived is null)
        {
            if (status == FightWalkStatus.Walking && clock - pull.Started < 5)
            {
                WalkCheckAfter(session, clock);
                return;
            }

            _walk!.Abandon();
            if (status != FightWalkStatus.Arrived)
            {
                _log.Info(LogCategory, "corner: return interrupted, picking again");
                _cornerPull = null;
                _phase = Phase.Choose;
                return;
            }

            pull.Arrived = clock;
            if (session.State.Self.Position is { } at)
            {
                ReachedCover(pull.Enemies, at, clock);
            }

            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"corner: return {status} after {clock - pull.Started:0.00}s"));
        }

        if (session.State.Self.Position is { } here && !EmergencyWanted(session, clock, out _, out _))
        {
            var lines = FiringLines(session, pull, here, out var target);
            if (target != 0)
            {
                if (pull.Peeking is null && _covered is { } cover)
                {
                    cover.Trail = pull;
                }

                _log.Info(LogCategory, $"corner: bolt line clear to 0x{target:X8} in 0x{here.CellId:X8}, {lines}/{pull.Enemies.Length} visible");
            }
            else if (pull.Peeking is { } began)
            {
                if (status == FightWalkStatus.Walking && clock - began < 3 && here.CellId != pull.Room)
                {
                    WalkCheckAfter(session, clock);
                    return;
                }
            }
            else if (clock - pull.Arrived < 0.75 || StepOut(session, clock, pull, here))
            {
                return;
            }
        }

        if (pull.Peeking is not null)
        {
            _walk!.Abandon();
            // A door can close or the victim can move during the step. Even then an old swing
            // cannot override the geometry at the position where we actually stopped.
            if (session.State.Self.Position is { } stopped)
            {
                ReachedCover(pull.Enemies, stopped, clock);
            }
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"corner: picking again after {clock - pull.Arrived:0.00}s at cover"));
        _cornerPull = null;
        _phase = Phase.Choose;
    }
}
