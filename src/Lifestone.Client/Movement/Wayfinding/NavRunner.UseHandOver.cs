using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>
/// The object a walk ends by Using (a portal hop's walk to the front and its seek; <see cref="NavRunner.UseTarget"/>): where the server's walk-to-use goes and how near it must bring her.
/// </summary>
/// <param name="Guid">The object's id (0 while the client has not found it yet: a hop's walk to the front).</param>
/// <param name="At">Where the server walks her: ACE's <c>MoveToPosition(target.Location)</c> for a portal (<c>Player_Move.cs</c> <c>CreateMoveToChain</c>).</param>
/// <param name="UseRadius">How near the object the server's chain must bring her before the Use acts, in metres.</param>
public sealed record NavUseTarget(uint Guid, CellFrame At, float UseRadius)
{
    /// <summary>
    /// The farthest the walk hands over from, in metres: the reach from which its caller sends the Use (a quest person's <c>QuestStepLeg.UseReachMetres</c>).
    /// A portal hop's has none.
    /// </summary>
    public float MaxMetres { get; init; } = float.PositiveInfinity;

    /// <summary>
    /// Why its caller sends no Use from where she stands, or null when it would: the caller's rule of the place, asked at each check before the line. A portal hop's is its front's side (<c>TravelLeg.HandOverSide</c>).
    /// None by default.
    /// </summary>
    public Func<NavPoint, string?>? NotFrom { get; init; }
}

/// <summary>
/// The hub walk's hand-over (the owner's go-ahead of 2026-11-18: hand a portal walk to the game's own walk once the way is clear): ACE answers a Use from beyond the use radius with its own walk (<c>CreateMoveToChain</c>,
/// <c>Player_Move.cs</c>: <c>MoveToPosition(target.Location)</c> for a portal, <c>MoveToObject</c> for anything else), which the client runs straight to the target, the server checking the use radius every
/// 0.1 s. As a player clicks, the walk hands over to it as soon as that straight line is one the body runs: <see cref="Refusal"/> names what stands in the way. Not retail: retail has no automation.
/// </summary>
public static class UseHandOver
{
    /// <summary>The spacing of the floor samples along the line, in metres (the creature layer's and the indoor line's sample). Not retail: Lifestone's own.</summary>
    public const float SampleMetres = NavCreatures.SampleMetres;

    /// <summary>How far the body moves between two checks of the line, in metres (a check sweeps the physics): a few a second at a run. Not retail: Lifestone's own.</summary>
    public const float CheckEveryMetres = 1f;

    /// <summary>
    /// Why the straight line from the body to the target is not one to hand over on, or null when it is. Cheapest first: the server's walk must end inside ACE's MoveTo timeout at her speed
    /// (<see cref="NavRunner.YieldLimitSeconds"/>); no hostile creature's awareness disc touches the line or her (<paramref name="creatureNear"/>); the line meets no other portal's keep-off disc at its storey
    /// (the own portal, <see cref="KeptPortal.Own"/>, is the line's end) and no plate's wall; no closed door stands on it; it stays on one floor, every <see cref="SampleMetres"/> a floor within a step
    /// (<see cref="CellRoutePlanner.StepUpMetres"/>) of the last and out of the statics (<paramref name="floorAt"/>), its ends within <see cref="NavRunner.ArrivalHeightMetres"/> of each other; and the body,
    /// swept at its width through the physics, meets no wall or door frame (<paramref name="bodyClear"/>, asked last: the dearest). No one else stands on the line
    /// (<paramref name="bystander"/>): the server's walk is straight and the sweep passes people, as a viewer's does.
    /// </summary>
    /// <param name="from">The body, global metres.</param>
    /// <param name="fromZ">Its height.</param>
    /// <param name="to">The target, global metres.</param>
    /// <param name="toZ">Its height.</param>
    /// <param name="runSpeed">Her run speed, metres a second (NaN: not known, no limit by time).</param>
    /// <param name="creatureNear">True when a hostile creature's awareness reaches her or the line.</param>
    /// <param name="keep">The portals the walk keeps off, or null.</param>
    /// <param name="plate">True when the line meets a plate's wall (null: none).</param>
    /// <param name="closedDoor">A closed door on the line, or null.</param>
    /// <param name="floorAt">The floor under a global point near a height, or null where no room holds it or a static stands there.</param>
    /// <param name="bodyClear">True when the body swept along the line meets nothing.</param>
    /// <param name="bystander">The name of a body that stands on the line and is not the target, or null (null: not asked).</param>
    public static string? Refusal(Vector2 from, float fromZ, Vector2 to, float toZ, float runSpeed, bool creatureNear, PortalKeepOff? keep, Func<bool>? plate, uint? closedDoor, Func<Vector2, float, float?> floorAt, Func<bool> bodyClear, Func<string?>? bystander = null)
    {
        ArgumentNullException.ThrowIfNull(floorAt);
        ArgumentNullException.ThrowIfNull(bodyClear);
        var length = Vector2.Distance(from, to);
        if (!float.IsNaN(runSpeed) && runSpeed > 0f && length / runSpeed >= NavRunner.YieldLimitSeconds)
        {
            return "too-far";
        }

        if (creatureNear)
        {
            return "creature";
        }

        if (keep is not null)
        {
            foreach (var portal in keep.Portals)
            {
                if (!portal.Own && MathF.Abs(portal.Z - fromZ) <= PortalKeepOff.StoreyMetres && SegmentDistance(portal.Global, from, to) < keep.ClearanceOf(portal))
                {
                    return "other-portal:" + portal.Name.Replace(' ', '_');
                }
            }
        }

        if (plate?.Invoke() == true)
        {
            return "plate";
        }

        if (closedDoor is { } door)
        {
            return string.Create(CultureInfo.InvariantCulture, $"closed-door:0x{door:X8}");
        }

        if (bystander?.Invoke() is { } who)
        {
            return "bystander:" + who.Replace(' ', '_');
        }

        if (MathF.Abs(toZ - fromZ) > NavRunner.ArrivalHeightMetres)
        {
            return "level-change";
        }

        var samples = Math.Max(1, (int)MathF.Ceiling(length / SampleMetres));
        var z = fromZ;
        for (var i = 1; i <= samples; i++)
        {
            if (floorAt(Vector2.Lerp(from, to, (float)i / samples), z) is not { } floor)
            {
                return "off-floor";
            }

            if (MathF.Abs(floor - z) > CellRoutePlanner.StepUpMetres)
            {
                return "level-change";
            }

            z = floor;
        }

        return bodyClear() ? null : "walls";
    }

    private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var len2 = ab.LengthSquared();
        var t = len2 <= 0f ? 0f : Math.Clamp(Vector2.Dot(p - a, ab) / len2, 0f, 1f);
        return Vector2.Distance(p, a + (ab * t));
    }
}

/// <summary>
/// ACE's test of whether its walk-to-use has brought her within reach of the object, for the hand-over's log. <c>Player_Move.cs</c> <c>CreateMoveToChain</c> takes the object's
/// UseRadius, or 0.6 m when it has none, and in Magic stance 0.2 m less, never below 0. Then every 0.1 s <c>WorldObject_Use.cs</c> <c>IsWithinUseRadiusOf</c> passes when
/// <c>Position.CylinderDistance</c> (<c>Physics/Common/Position.cs</c>) is within that radius. Each body's radius and height are its Setup's times its scale (<c>PartArray.GetRadius</c>, <c>GetHeight</c>).
/// </summary>
/// <param name="UseRadius">The radius the chain tests against, after the stance's cut, in metres.</param>
/// <param name="TargetRadius">The object's Setup radius times its scale.</param>
/// <param name="TargetHeight">The object's Setup height times its scale.</param>
/// <param name="BodyRadius">Her Setup radius times her scale.</param>
/// <param name="BodyHeight">Her Setup height times her scale.</param>
public readonly record struct UseReach(float UseRadius, float TargetRadius, float TargetHeight, float BodyRadius, float BodyHeight)
{
    /// <summary>The use radius of an object with none (<c>CreateMoveToChain</c>: <c>target.UseRadius ?? 0.6f</c>).</summary>
    public const float DefaultUseRadius = 0.6f;

    /// <summary>What Magic stance takes off the use radius (<c>CreateMoveToChain</c>: <c>Math.Max(0.0f, useRadius.Value - 0.2f)</c>).</summary>
    public const float MagicCutMetres = 0.2f;

    /// <summary>The reach as the chain sets it up for a Use sent in <paramref name="magic"/> stance or not.</summary>
    /// <param name="useRadius">The object's UseRadius (PropertyFloat 54), or null.</param>
    /// <param name="magic">True in Magic stance.</param>
    /// <param name="targetRadius">The object's Setup radius times its scale.</param>
    /// <param name="targetHeight">The object's Setup height times its scale.</param>
    /// <param name="bodyRadius">Her Setup radius times her scale.</param>
    /// <param name="bodyHeight">Her Setup height times her scale.</param>
    public static UseReach Of(float? useRadius, bool magic, float targetRadius, float targetHeight, float bodyRadius, float bodyHeight)
    {
        var radius = useRadius ?? DefaultUseRadius;
        return new UseReach(magic ? MathF.Max(0f, radius - MagicCutMetres) : radius, targetRadius, targetHeight, bodyRadius, bodyHeight);
    }

    /// <summary><c>Position.CylinderDistance</c> from her at <paramref name="body"/> to the object at <paramref name="target"/>, both global metres with their heights.</summary>
    public double CylinderDistance(Vector3 body, Vector3 target)
    {
        var reach = (double)Vector3.Distance(body, target) - (BodyRadius + TargetRadius);
        var diffZ = body.Z <= target.Z ? target.Z - (body.Z + BodyHeight) : body.Z - (target.Z + TargetHeight);
        return diffZ > 0 && reach > 0 ? Math.Sqrt((diffZ * diffZ) + (reach * reach))
            : diffZ < 0 && reach < 0 ? -Math.Sqrt((diffZ * diffZ) + (reach * reach))
            : reach;
    }

    /// <summary>True when ACE's chain would find her within reach (<c>IsWithinUseRadiusOf</c>).</summary>
    public bool Within(Vector3 body, Vector3 target) => CylinderDistance(body, target) <= UseRadius;
}

/// <summary>
/// The position events the client sends while ACE's walk-to-use runs, for the log only: ACE moves her for a Use from what it is told (<see cref="UseReach"/>), so the line says
/// what it was told. It hears <see cref="PlayerMovementController.PositionEventSent"/> from <see cref="Attach"/> to <see cref="IDisposable.Dispose"/>, keeps the events of one
/// controller (<paramref name="ours"/>), and is drained on the reader's thread. It changes nothing the client sends.
/// </summary>
/// <param name="target">The object's centre, global metres with its height.</param>
/// <param name="reach">ACE's reach for this Use, or null when it is not known.</param>
/// <param name="ours">Whether a controller is the one that moves her.</param>
public sealed class UseHandOverPositions(Vector3 target, UseReach? reach, Func<PlayerMovementController, bool> ours) : IDisposable
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<CellFrame> _sent = new();
    private bool _attached;

    /// <summary>The events drained so far.</summary>
    public int Count { get; private set; }

    /// <summary>The nearest drained event's centre distance to the object's centre, in metres (3D, as ACE's offset), or NaN with none.</summary>
    public float ClosestCentreMetres { get; private set; } = float.NaN;

    /// <summary>The nearest drained event's cylinder distance, or NaN with none or no reach.</summary>
    public double ClosestCylinderMetres { get; private set; } = double.NaN;

    /// <summary>The drained events ACE's test would pass, or 0 with no reach.</summary>
    public int Inside { get; private set; }

    /// <summary>Starts hearing the controllers' position events.</summary>
    public UseHandOverPositions Attach()
    {
        if (!_attached)
        {
            PlayerMovementController.PositionEventSent += OnSent;
            _attached = true;
        }

        return this;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_attached)
        {
            PlayerMovementController.PositionEventSent -= OnSent;
            _attached = false;
        }
    }

    /// <summary>Takes one sent position from <paramref name="controller"/> (the event's handler).</summary>
    internal void OnSent(PlayerMovementController controller, CellFrame at)
    {
        if (ours(controller))
        {
            Enqueue(at);
        }
    }

    /// <summary>Takes one sent position as if heard from her controller.</summary>
    internal void Enqueue(CellFrame at) => _sent.Enqueue(at);

    /// <summary>Counts each event heard since the last drain and hands each to <paramref name="line"/> with its centre distance, its cylinder distance (NaN with no reach) and whether ACE's test passes (null with no reach).</summary>
    public void Drain(Action<CellFrame, float, double, bool?> line)
    {
        ArgumentNullException.ThrowIfNull(line);
        while (_sent.TryDequeue(out var at))
        {
            var p = NavMap.FromCellFrame(at);
            var body = new Vector3(p.Global, p.Z);
            var centre = Vector3.Distance(body, target);
            var cylinder = reach is { } r ? r.CylinderDistance(body, target) : double.NaN;
            bool? inside = reach is { } rr ? cylinder <= rr.UseRadius : null;
            Count++;
            if (float.IsNaN(ClosestCentreMetres) || centre < ClosestCentreMetres)
            {
                ClosestCentreMetres = centre;
                ClosestCylinderMetres = cylinder;
            }

            if (inside == true)
            {
                Inside++;
            }

            line(at, centre, cylinder, inside);
        }
    }

    /// <summary>
    /// The summary's fields after the last drain: the count, the nearest event and whether any fell inside the reach (<c>none</c> with no event sent). The reach is the walk-to-use chain's, so an event inside it is one ACE's
    /// <c>MoveToChain</c> would pass; a portal can still take her outside it, when the server's sweep between two of her positions touches its sphere (<see cref="PortalKeepOff"/>).
    /// </summary>
    public string Summary() => reach is not { } r
        ? string.Create(CultureInfo.InvariantCulture, $"sent={Count} closest_centre_m={ClosestCentreMetres:0.00} inside_reach=not-known (TODO(hop-use-reach): the reach is not known)")
        : string.Create(CultureInfo.InvariantCulture, $"sent={Count} closest_centre_m={ClosestCentreMetres:0.00} closest_cylinder_m={ClosestCylinderMetres:0.00} use_radius_m={r.UseRadius:0.00} inside_reach={(Count == 0 ? "none" : Inside > 0 ? "yes" : "no")} inside_count={Inside}");
}

/// <summary>The hub walk's hand-over to the server's walk-to-use (<see cref="UseHandOver"/>).</summary>
public sealed partial class NavRunner
{
    private Vector2 _handOverCheckedAt = new(float.NaN, float.NaN);
    private bool _handOverPlaceNoted;
    private readonly List<NavBody> _handOverBodies = [];

    /// <summary>
    /// The first body the feed holds, other than <paramref name="target"/>, that stands on the straight line to it at her height: nearer the line than her
    /// radius and its own. Null with none, or with no feed.
    /// </summary>
    private string? BystanderOn(NavPoint here, NavPoint target, uint targetGuid)
    {
        if (BodyFeed is not { } feed)
        {
            return null;
        }

        feed.Fill(here.Global, here.HorizontalDistance(target) + NavCreatures.PlayerRadiusMetres + NpcBodyFeed.PersonRadiusMetres, _handOverBodies);
        foreach (var body in _handOverBodies)
        {
            if (body.Guid != targetGuid && MathF.Abs(body.Z - here.Z) <= ArrivalHeightMetres && NpcBodies.SegmentDistance(body.Centre, here.Global, target.Global) < NavCreatures.PlayerRadiusMetres + body.Radius)
            {
                return body.Name;
            }
        }

        return null;
    }

    /// <summary>The object this walk ends by Using, or null: with one, the run ends <see cref="NavRunState.Arrived"/> with <see cref="HandedToUse"/> as soon as the straight line to it is clear (<see cref="UseHandOver"/>), for the caller to send the Use.</summary>
    public NavUseTarget? UseTarget { get; set; }

    /// <summary>True when the run ended by handing over to the server's walk-to-use: the caller sends the Use now.</summary>
    public bool HandedToUse { get; private set; }

    /// <summary>The last check's refusal (<see cref="UseHandOver.Refusal"/>, or the caller's <see cref="NavUseTarget.NotFrom"/>), or null: report-only.</summary>
    public string? HandOverRefusal { get; private set; }

    /// <summary>
    /// Ends the run handing over to the server's walk when the line to <see cref="UseTarget"/> is clear, checked each <see cref="UseHandOver.CheckEveryMetres"/> the body moves. Indoors over the rooms with the physics
    /// to sweep: outdoors, with no rooms or no confirmer, the walk goes on as before. Not during a rung, a jump or a door's step.
    /// </summary>
    private bool TryHandOver(double now, in CellFrame position, NavPoint here)
    {
        if (UseTarget is not { } use || _lever is { Phase: not LeverPhase.Through } || _rung != Rung.None || _jumpRun is not null || _confirmer is null || _rooms is not { } rooms || LandDefs.IsOutdoorCell(position.CellId) || LandDefs.IsOutdoorCell(use.At.CellId)
            || (position.CellId >> 16) != (use.At.CellId >> 16) || (!float.IsNaN(_handOverCheckedAt.X) && Vector2.Distance(_handOverCheckedAt, here.Global) < UseHandOver.CheckEveryMetres))
        {
            return false;
        }

        _handOverCheckedAt = here.Global;
        return HandOverNow(now, position, here, use, rooms);
    }

    /// <summary><see cref="TryHandOver"/>'s check of the line, apart from its gate: its closures are made only when a check is due (a warm step allocates nothing).</summary>
    private bool HandOverNow(double now, in CellFrame position, NavPoint here, NavUseTarget use, RoomGraph rooms)
    {
        var target = NavMap.FromCellFrame(use.At);
        var distance = here.HorizontalDistance(target);
        if (distance <= use.UseRadius || distance > use.MaxMetres)
        {
            return false; // within reach already (the walk's own end), or further than its caller sends the Use from
        }

        if (use.NotFrom?.Invoke(here) is { } notHere)
        {
            HandOverRefusal = notHere;
            if (!_handOverPlaceNoted)
            {
                _handOverPlaceNoted = true; // once a run: the check runs every metre
                _log.Info(
                    LogCategory,
                    "not handing over to the game's walk from here: its caller sends no Use from this place",
                    new LogField("name", Options.Name),
                    new LogField("target", string.Create(CultureInfo.InvariantCulture, $"0x{use.Guid:X8}")),
                    new LogField("distance_m", distance.ToString("F1", CultureInfo.InvariantCulture)),
                    new LogField("why", notHere),
                    new LogField("at", position.ToString()));
            }

            return false;
        }

        var origin = NavPoint.BlockOrigin(position.CellId & 0xFFFF0000u);
        var world = _confirmer!.World;
        var lift = new Vector3(0f, 0f, IndoorLineLiftMetres);
        var from = new CellFrame(position.CellId, new AcFrame(position.Origin + lift, Quaternion.Identity));
        var to = new CellFrame(use.At.CellId, new AcFrame(use.At.Origin + lift, Quaternion.Identity));
        var hint = position.CellId;
        float? FloorAt(Vector2 global, float z)
        {
            var at = new Vector3(global.X - origin.X, global.Y - origin.Y, z);
            if (rooms.Cells.FindCell(at with { Z = z + CurveCellLiftMetres }, hint) is not { } cell || rooms.RoomFloorUnder(cell.Id, at with { Z = z + CellRoutePlanner.StepUpMetres }) is not { } floor
                || rooms.Planner.InStatic(cell, at with { Z = floor }))
            {
                return null;
            }

            hint = cell.Id;
            return floor;
        }

        var a = new Vector3(position.Origin.X, position.Origin.Y, position.Origin.Z);
        var b = use.At.Origin;
        var why = UseHandOver.Refusal(
            here.Global,
            here.Z,
            target.Global,
            target.Z,
            _body.RunSpeed,
            Creatures.Count > 0 && Creatures.ExposureAlong(here.Global, here.Z, target.Global, target.Z, use.Guid) > 0f,
            _keep ?? KeepOff,
            () => rooms.MeetsPlate(a, b),
            ClosedDoorBetween(position, use.At),
            FloorAt,
            () => !world.SweepViewer(from, to, NavCreatures.PlayerRadiusMetres).Blocked,
            () => BystanderOn(here, target, use.Guid));
        HandOverRefusal = why;
        if (why is not null)
        {
            return false;
        }

        // The line's clearance for the log: the widest of the body, a quarter metre and a half metre more that the sweep still passes.
        var clear = NavCreatures.PlayerRadiusMetres;
        foreach (var more in (ReadOnlySpan<float>)[0.25f, 0.5f])
        {
            if (world.SweepViewer(from, to, NavCreatures.PlayerRadiusMetres + more).Blocked)
            {
                break;
            }

            clear = NavCreatures.PlayerRadiusMetres + more;
        }

        HandedToUse = true;
        _log.Info(
            LogCategory,
            "handing over to the game's walk: the line to the target is clear",
            new LogField("name", Options.Name),
            new LogField("target", string.Create(CultureInfo.InvariantCulture, $"0x{use.Guid:X8}")),
            new LogField("distance_m", distance.ToString("F1", CultureInfo.InvariantCulture)),
            new LogField("clear_m", clear.ToString("F2", CultureInfo.InvariantCulture)),
            new LogField("why", "a straight line on one floor, the body's width clear of walls and door frames, no other portal's disc, no plate, no closed door, no hostile creature near, no one standing on it"),
            new LogField("at", position.ToString()));
        End(NavRunState.Arrived, null, now);
        return true;
    }
}
