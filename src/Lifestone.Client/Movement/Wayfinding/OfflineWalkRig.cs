using System.Diagnostics;
using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Physics;
using Lifestone.Client.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>A server object a walk has in its world: what the object is and where it stands.</summary>
/// <param name="Description">The object, as a server would describe it.</param>
/// <param name="Position">Where it stands.</param>
public sealed record OfflineObject(ServerObjectDescription Description, CellFrame Position);

/// <summary>One offline walk: where the body starts, where it goes, and the character it walks as.</summary>
/// <param name="Name">The walk's name, for the logs.</param>
/// <param name="Start">Where the body is placed.</param>
/// <param name="Goal">The goal.</param>
/// <param name="SimSecondsLimit">Simulated seconds after which the walk ends <c>over-time</c>.</param>
public sealed record OfflineWalkRequest(string Name, CellFrame Start, NavGoal Goal, double SimSecondsLimit)
{
    /// <summary>The Run skill the body walks with (<see cref="OfflinePlayerWeenie.PlaceholderRunSkill"/>: about 7.7 m/s; 15: about 4.8 m/s, a low-level character).</summary>
    public int RunSkill { get; init; } = OfflinePlayerWeenie.PlaceholderRunSkill;

    /// <summary>The Jump skill the body leaps with.</summary>
    public int JumpSkill { get; init; } = OfflinePlayerWeenie.PlaceholderJumpSkill;

    /// <summary>
    /// Her health, for a walk whose rooms have jump and drop legs (docs/wayfinding.md, "Jump and drop legs"): the ghost pilot, who alone takes them, then steers it as it steers a live walk. Null: no pilot.
    /// </summary>
    public int? PilotHealth { get; init; }

    /// <summary>The character's run-by-default option (<see cref="MovementOptions.RunByDefault"/>), on as in retail's default options: a run key held down walks.</summary>
    public bool RunByDefault { get; init; } = true;

    /// <summary>Called once with the map after the start's landblocks are attached and before the first plan: a planted fault for the checks of the checker itself (null: none).</summary>
    public Action<NavMap>? TamperAfterAttach { get; init; }

    /// <summary>Makes the path source over the walk's map (null: the outdoor planner).</summary>
    public Func<NavMap, INavPathSource>? PathSource { get; init; }

    /// <summary>Server objects standing in the walk's world, made through the live game's own host (null: none). One in a landblock the walk has not attached waits until it attaches.</summary>
    public IReadOnlyList<OfflineObject>? Objects { get; init; }

    /// <summary>
    /// The door-lever table (null: none). Without <see cref="Placed"/> its doors of the landblocks round the start and the goal stand shut in the walk's world; with it, a placed door the table holds is
    /// worked by its levers. The walk works the levers by the live rule (<see cref="OfflineDoors"/>; docs/wayfinding.md, "Lever doors").
    /// </summary>
    public DoorLevers? LeverDoors { get; init; }

    /// <summary>
    /// The objects the server places on a landblock that stand in a walk's world (<see cref="PlacedObjects"/>; the pinned world SQL's, <c>MapWorld.Placed</c>), or null for none. Those of the landblocks round
    /// the start, the goal and the body as it walks stand there; a door is worked as ACE works it (<see cref="OfflineDoors"/>). Creatures and portals are not among them.
    /// </summary>
    public Func<ushort, IReadOnlyList<PlacedObject>>? Placed { get; init; }

    /// <summary>The key she carries that fits a placed door's lock, by the door's id, or null for none (null: she carries no key).</summary>
    public Func<uint, uint?>? Keys { get; init; }

    /// <summary>The world's land as a whole, for far goals (null: the walk knows only the attached tiles).</summary>
    public WorldRoutes? Routes { get; init; }

    /// <summary>
    /// True to keep clear of portals as a journey's leg does (<c>JourneyRunLeg.LegKeepOffOf</c>): <see cref="KeepOff"/> and every portal the travel data and the world know near the walk's line, but those within the clearance of its end;
    /// the rig holds no portal object. False: no portal is kept off.
    /// </summary>
    public bool JourneyKeepOff { get; init; }

    /// <summary>The leg's own list of portals to keep clear of (a hop's: its own and the others), with <see cref="JourneyKeepOff"/>; null for none.</summary>
    public PortalKeepOff? KeepOff { get; init; }

    /// <summary>
    /// A portal the walk ends at as ACE's portal takes a body on touch: the walk stops, <see cref="OfflineWalkResult.Touched"/>, once the body comes within <see cref="PortalKeepOff.TouchMetres"/> of it across and
    /// <see cref="PortalKeepOff.StoreyMetres"/> in height (null: none). The rig's world holds no portal object, so the touch is judged by this distance.
    /// </summary>
    public NavPoint? TouchAt { get; init; }

    /// <summary>Walks with no route check, to see whether a refusal was right: the body is the judge. Only for the world walk's repeat of a refused walk.</summary>
    public bool NoRouteCheck { get; init; }

    /// <summary>Called with the body's position after each frame of the walk (null: none): a caller that judges the path itself, such as the way-in proof's creature discs.</summary>
    public Action<CellFrame>? Moved { get; init; }

    /// <summary>The walk's creature layer, given to the runner as a live walk's feed is (null: none): the way-in proof's closed discs as walls (<c>WayInWalls</c>).</summary>
    public INavCreatureFeed? Creatures { get; init; }
}

/// <summary>
/// What an offline walk did. Everything here repeats exactly for the same request on the same dats, except <see cref="WallMilliseconds"/>.
/// </summary>
public sealed record OfflineWalkResult
{
    /// <summary>The walk's name.</summary>
    public required string Name { get; init; }

    /// <summary>How the runner ended, or null when the walk never started or ran out of time.</summary>
    public NavRunState? State { get; init; }

    /// <summary>The named reason a walk did not arrive (the runner's, or the rig's: <see cref="OfflineWalkRig.StartRefused"/>, <see cref="OfflineWalkRig.OverTime"/>, <see cref="OfflineWalkRig.StreamerStalled"/>); null when it arrived.</summary>
    public string? Reason { get; init; }

    /// <summary>Recovery rungs the runner took.</summary>
    public int Rungs { get; init; }

    /// <summary>The route check's refusals at the end of the walk.</summary>
    public int ConfirmFailures { get; init; }

    /// <summary>Replans.</summary>
    public int Replans { get; init; }

    /// <summary>Metres of the last route.</summary>
    public float RouteMetres { get; init; }

    /// <summary>Metres the body moved over the ground.</summary>
    public double WalkedMetres { get; init; }

    /// <summary>Metres from the body to the goal at the end.</summary>
    public float LeftMetres { get; init; }

    /// <summary>Simulated seconds.</summary>
    public double SimSeconds { get; init; }

    /// <summary>Tile builds that threw.</summary>
    public int TileFailures { get; init; }

    /// <summary>Where each rung happened, in order: simulated time, cell and position.</summary>
    public IReadOnlyList<string> RungsAt { get; init; } = [];

    /// <summary>Why the route check refused each time, in order: the probe, where along the route, the cell and what it found.</summary>
    public IReadOnlyList<string> RefusedWhy { get; init; } = [];

    /// <summary>Wall-clock milliseconds; the one field that does not repeat.</summary>
    public double WallMilliseconds { get; init; }

    /// <summary>The cell the body ended in (0 when it never started): an arrival's point says where it stands, this says which cell the physics holds it in.</summary>
    public uint EndCellId { get; init; }

    /// <summary>True when the walk ended by touching <see cref="OfflineWalkRequest.TouchAt"/>: the portal took the body.</summary>
    public bool Touched { get; init; }

    /// <summary>Where the body stood at the end (default when it never started): the next leg of a journey starts there.</summary>
    public CellFrame End { get; init; }

    /// <summary>Doors placed in the walk's world that a lever of the table opens (<see cref="OfflineWalkRequest.LeverDoors"/>).</summary>
    public int LeverDoorsPlaced { get; init; }

    /// <summary>The server's objects placed in the walk's world, doors included (<see cref="OfflineWalkRequest.Placed"/>).</summary>
    public int ObjectsPlaced { get; init; }

    /// <summary>Doors placed in the walk's world.</summary>
    public int DoorsPlaced { get; init; }

    /// <summary>The doors the walk Used, in order.</summary>
    public IReadOnlyList<uint> DoorsUsed { get; init; } = [];

    /// <summary>The doors she unlocked with a key (<see cref="OfflineWalkRequest.Keys"/>), in order.</summary>
    public IReadOnlyList<uint> DoorsUnlocked { get; init; } = [];

    /// <summary>Doors the runner saw open after its Use.</summary>
    public int DoorsOpened { get; init; }

    /// <summary>Uses of a door from beyond its use radius (<see cref="OfflineDoors.UsesBeyondReach"/>).</summary>
    public int DoorUsesBeyondReach { get; init; }

    /// <summary>Walks the runner began to a lever.</summary>
    public int LeverTrips { get; init; }

    /// <summary>The levers Used, in order.</summary>
    public IReadOnlyList<uint> LeversUsed { get; init; } = [];

    /// <summary>Lever doors seen open after a Use of their lever.</summary>
    public int LeverDoorsOpened { get; init; }

    /// <summary>True when the walk arrived with no recovery rung and no route refusal: the only outcome that counts as OK.</summary>
    public bool Clean => State == NavRunState.Arrived && Rungs == 0 && ConfirmFailures == 0 && TileFailures == 0;
}

/// <summary>A <see cref="TimeProvider"/> that moves only when told to, so a walk's timing does not depend on how fast the machine ran it.</summary>
public sealed class SimulatedTime : TimeProvider
{
    private static readonly DateTimeOffset Epoch = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private long _ticks;

    /// <inheritdoc/>
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc/>
    public override long GetTimestamp() => _ticks;

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => Epoch.AddTicks(_ticks);

    /// <summary>Moves the clock on.</summary>
    /// <param name="seconds">Seconds to add.</param>
    public void Advance(double seconds) => _ticks += (long)(seconds * TimeSpan.TicksPerSecond);
}

/// <summary>
/// One walk at a time on the real dats with no server and no Godot (world walk W0): the headless streamer, the retail physics walker, the route check and the runner on an offline session, on
/// simulated time, as the island's walks run (<c>IslandRunDatTests</c>). Each walk gets a new world, map and session, so no walk depends on the one before.
/// </summary>
/// <remarks>
/// <para><b>Repeatability.</b> The clock is <see cref="SimulatedTime"/>. Simulated time stands still while the streamer has work, so how long a landblock took to build cannot change what the body meets.</para>
/// <para><b>Threads.</b> A rig is used by one thread. Many rigs may share <paramref name="dats"/>, <paramref name="geometry"/>, <paramref name="animations"/> and <paramref name="build"/>.</para>
/// </remarks>
/// <param name="dats">The dats.</param>
/// <param name="geometry">The shared geometry library.</param>
/// <param name="animations">The shared animation source.</param>
/// <param name="build">Builds or fetches a landblock's collision.</param>
/// <param name="log">Where the walks log.</param>
public sealed class OfflineWalkRig(DatSet dats, PhysicsGeometryLibrary geometry, DatAnimationSource animations, Func<LandblockCoord, CancellationToken, LandblockCollision> build, ILogSink log)
{
    /// <summary>The reason of a walk whose body could not be placed at its start.</summary>
    public const string StartRefused = "start-refused";

    /// <summary>The reason of a walk that ran out of simulated time.</summary>
    public const string OverTime = "over-time";

    /// <summary>The reason of a walk whose streamer did not settle in <see cref="StreamerStallSeconds"/>.</summary>
    public const string StreamerStalled = "streamer-stalled";

    /// <summary>Wall-clock seconds the streamer may take to settle before the walk stops by name. Not retail: Lifestone's own.</summary>
    public const double StreamerStallSeconds = 120;

    private WorldRouteSearch? _routeSearch;

    private const double Fps = 60.0;

    /// <summary>The most simulated seconds a start in the air is let fall before the walk plans. Not retail: Lifestone's own.</summary>
    private const double FallSeconds = 10.0;
    private const double FollowSeconds = 0.5;

    /// <summary>Walks one request to its end.</summary>
    /// <param name="request">The walk.</param>
    /// <returns>What happened.</returns>
    public OfflineWalkResult Walk(OfflineWalkRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var wall = Stopwatch.StartNew();
        var time = new SimulatedTime();
        using var session = GameSession.Offline(_ => { }, time, log);
        var world = new PhysicsWorld();
        var map = new NavMap();
        using var streamer = new HeadlessStreamer(dats, geometry, world, map, log, workers: 1, build: build);
        streamer.EnsureNow(request.Start.CellId);
        request.TamperAfterAttach?.Invoke(map);
        var source = request.PathSource?.Invoke(map) ?? new OutdoorPathSource(new PathPlanner(map));
        var dungeonLegs = source is IndoorOutdoorPathSource { Rooms.LegSource: not null };

        var now = 0.0;
        using var audit = new MovementAudit(new NullMovementSink(), session.Events, () => now, request.Name);
        var walker = OfflineWalker.Create(dats, world, log, new OfflinePlayerWeenie(request.RunSkill, request.JumpSkill), geometry, animations, sink: audit,
            options: new MovementOptions { RunByDefault = request.RunByDefault, SteadyStepSeconds = dungeonLegs || request.PilotHealth is not null ? MovementOptions.SteadyStep : 0.0 });
        session.Actions.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        world.UseTime(0.0);
        if (!walker.Place(request.Start))
        {
            return new OfflineWalkResult { Name = request.Name, Reason = StartRefused, WallMilliseconds = wall.Elapsed.TotalMilliseconds };
        }

        ServerObjectPhysicsHost? host = null;
        if (request.Objects is { Count: > 0 } objects)
        {
            host = new ServerObjectPhysicsHost(world, dats, geometry, log);
            foreach (var o in objects)
            {
                host.Create(o.Description, o.Position);
            }
        }

        OfflineDoors? doors = null;
        var placedIn = new HashSet<ushort>();
        var placed = 0;
        void PlaceAround(uint cell)
        {
            foreach (var landblock in Around(cell))
            {
                if (request.Placed is not { } source || !placedIn.Add(landblock))
                {
                    continue;
                }

                foreach (var o in source(landblock))
                {
                    placed++;
                    if (o.Door is not null)
                    {
                        doors!.Place(o);
                    }
                    else
                    {
                        host!.Create(o.Description, o.At);
                    }
                }
            }
        }

        if (request.LeverDoors is not null || request.Placed is not null)
        {
            host ??= new ServerObjectPhysicsHost(world, dats, geometry, log);
            doors = new OfflineDoors(request.LeverDoors ?? DoorLevers.None, host, dats, walker.Physics, () => walker.Position) { Keys = request.Keys };
            if (request.Placed is null)
            {
                doors.PlaceLevered(Around(request.Start.CellId).Concat(Around(request.Goal.CellId ?? request.Goal.Point.LandblockId)));
            }

            PlaceAround(request.Start.CellId);
            PlaceAround(request.Goal.CellId ?? request.Goal.Point.LandblockId);
        }

        // A start in the air falls before the walk plans, as the body does once the server places it: the Aerlinthe Reservoir Portal's destination 0x02EE03D2 (80, -110, 6) lies in the floorless shaft cell 0x02EE04D5, 24 m over the
        // floor of 0x02EE03D2, and a plan from the air finds no room to start in. Bounded by FallSeconds; a body still in the air then plans from there and fails by the runner's own name.
        for (var fall = 0.0; !walker.Physics.OnWalkable && fall < FallSeconds; fall += 1.0 / Fps)
        {
            now += 1.0 / Fps;
            time.Advance(1.0 / Fps);
            streamer.Pump();
            walker.Controller.Tick(now);
            session.Tick(now);
        }

        using var confirmer = new RouteConfirmer(world, walker.Physics.Setup!);
        if (request.Routes is { } routes && ((source as OutdoorPathSource)?.Planner ?? (source as IndoorOutdoorPathSource)?.Planner) is { } planner)
        {
            planner.WorldRoutes = _routeSearch ??= new WorldRouteSearch(routes);
        }

        // A dungeon approach can require a drop between floors. Plan its inputs on a ghost at the body's fixed frame rate.
        var options = new NavRunnerOptions
        {
            Name = request.Name,
            ScarClock = time,
            FrameSeconds = 1.0 / Fps,
            Pilot = dungeonLegs ? new GhostPilotHost(walker.Controller) : null,
            PilotLeadDeadline = !dungeonLegs,
        };
        if (request.PilotHealth is { } health)
        {
            options = options with { PredictiveSteering = true, PredictiveOutdoors = true, Pilot = new GhostPilotHost(walker.Controller), PilotLeadDeadline = false, Health = () => (health, health) };
        }

        using var runner = new NavRunner(session.Actions.Move, new ControllerNavBody(walker.Controller), source, request.NoRouteCheck ? null : confirmer, audit, options, log, request.Creatures);
        if (request.JourneyKeepOff && Session.Scenarios.Journey.JourneyRunLeg.LegKeepOffOf(request.KeepOff, [], NavMap.FromCellFrame(request.Start).Global, request.Goal.Point.Global) is { } keep)
        {
            runner.KeepOff = keep.Near(NavMap.FromCellFrame(request.Start).Global, request.Goal.Point.Global, Session.Scenarios.Journey.JourneyRunLeg.KeepOffReachMetres); // as JourneyRunLeg sets it
        }

        runner.Doors = doors;
        runner.Start(request.Goal, now);

        var rungsAt = new List<string>();
        var rungs = 0;
        var refusedWhy = new List<string>();
        var refusals = 0;
        var walked = 0.0;
        var last = NavMap.FromCellFrame(walker.Position).Global;
        var nextFollow = 0.0;
        var stalled = false;
        var touched = false;
        while (!runner.IsDone && now < request.SimSecondsLimit && !stalled && !touched)
        {
            now += 1.0 / Fps;
            time.Advance(1.0 / Fps);
            if (now >= nextFollow)
            {
                nextFollow = now + FollowSeconds;
                PlaceAround(walker.Position.CellId);
                streamer.FollowRoute(runner, walker.Position);
                stalled = !Settle(streamer);
            }

            streamer.Pump();
            walker.Controller.Tick(now);
            if (host is not null)
            {
                // The objects of a landblock attached since the last frame enter the world, and a door's reset acts (the live game's host does both each frame).
                if (doors is not null)
                {
                    doors.Now = now;
                    doors.Tick();
                }

                host.Tick();
                walker.ReplaceAfterObjectsEntered(host.Stats);
            }

            runner.Step(now);
            session.Tick(now);

            if (runner.ConfirmFailures != refusals)
            {
                refusals = runner.ConfirmFailures;
                refusedWhy.Add(runner.LastConfirmFailure?.ToString() ?? "unknown");
            }

            request.Moved?.Invoke(walker.Position);
            var here = NavMap.FromCellFrame(walker.Position).Global;
            walked += System.Numerics.Vector2.Distance(here, last);
            last = here;
            touched = request.TouchAt is { } touch && System.Numerics.Vector2.Distance(here, touch.Global) <= PortalKeepOff.TouchMetres
                && MathF.Abs(NavMap.FromCellFrame(walker.Position).Local.Z - touch.Local.Z) <= PortalKeepOff.StoreyMetres;
            if (runner.Rungs != rungs)
            {
                rungs = runner.Rungs;
                var p = walker.Position;
                rungsAt.Add(string.Create(CultureInfo.InvariantCulture, $"t={now:F1} 0x{p.CellId:X8} ({p.Origin.X:F1},{p.Origin.Y:F1},{p.Origin.Z:F2})"));
            }
        }

        var done = runner.IsDone;
        var left = System.Numerics.Vector2.Distance(NavMap.FromCellFrame(walker.Position).Global, request.Goal.Point.Global);
        var reason = touched ? null : stalled ? StreamerStalled : !done ? OverTime : runner.State == NavRunState.Arrived ? null : runner.FailureReason ?? runner.State.ToString();
        return new OfflineWalkResult
        {
            Name = request.Name,
            State = done ? runner.State : null,
            Reason = reason,
            Rungs = runner.Rungs,
            ConfirmFailures = runner.ConfirmFailures,
            Replans = runner.Replans,
            RouteMetres = runner.RouteMetres,
            WalkedMetres = walked,
            LeftMetres = left,
            SimSeconds = now,
            TileFailures = streamer.TileFailures,
            RungsAt = rungsAt,
            RefusedWhy = refusedWhy,
            WallMilliseconds = wall.Elapsed.TotalMilliseconds,
            EndCellId = walker.Position.CellId,
            End = walker.Position,
            Touched = touched,
            LeverDoorsPlaced = doors?.LeverDoorsPlaced ?? 0,
            LeverTrips = runner.LeverTrips,
            LeversUsed = doors is null ? [] : [.. doors.Used],
            LeverDoorsOpened = runner.LeverDoorsOpened,
            ObjectsPlaced = placed,
            DoorsPlaced = doors?.Placed ?? 0,
            DoorsUsed = doors is null ? [] : [.. doors.DoorsUsed],
            DoorsUnlocked = doors is null ? [] : [.. doors.Unlocked],
            DoorsOpened = runner.DoorsOpened,
            DoorUsesBeyondReach = doors?.UsesBeyondReach ?? 0,
        };
    }

    /// <summary>The landblock of <paramref name="cell"/> and the eight round it.</summary>
    private static IEnumerable<ushort> Around(uint cell)
    {
        var (x, y) = ((int)(cell >> 24), (int)((cell >> 16) & 0xFF));
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                if (x + dx is >= 0 and <= 0xFF && y + dy is >= 0 and <= 0xFF)
                {
                    yield return (ushort)(((x + dx) << 8) | (y + dy));
                }
            }
        }
    }

    /// <summary>Pumps until the streamer has nothing in hand, bounded by <see cref="StreamerStallSeconds"/> (wall clock: the streamer's workers run on it). Simulated time does not move meanwhile.</summary>
    private static bool Settle(HeadlessStreamer streamer)
    {
        var start = Stopwatch.GetTimestamp();
        streamer.Pump();
        while (streamer.Busy)
        {
            if (Stopwatch.GetElapsedTime(start).TotalSeconds > StreamerStallSeconds)
            {
                return false;
            }

            Thread.Sleep(1);
            streamer.Pump();
        }

        return true;
    }
}
