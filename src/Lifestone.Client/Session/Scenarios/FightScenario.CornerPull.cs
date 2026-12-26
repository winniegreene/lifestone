using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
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

    private sealed record CornerPull(uint[] Enemies, double Started)
    {
        internal double? Arrived { get; set; }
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
            self.Qualities.Level <= 0 || self.Position is not { } here || !_ground.IsWalkable(here.CellId))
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
            _cornerPull = new(group.Select(c => c.Id).ToArray(), clock);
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

    private bool PursuerVisible(IGameSessionView session, CellFrame here, CornerPull pull)
    {
        foreach (var id in pull.Enemies)
        {
            if (LineIsClear(session, here, id))
            {
                return true;
            }
        }

        return false;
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

        if (clock - pull.Arrived < 3 && session.State.Self.Position is { } here &&
            !EmergencyWanted(session, clock, out _, out _) && !PursuerVisible(session, here, pull))
        {
            return;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"corner: picking again after {clock - pull.Arrived:0.00}s at cover"));
        _cornerPull = null;
        _phase = Phase.Choose;
    }
}
