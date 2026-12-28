using System.Numerics;
using System.Globalization;
using Lifestone.Client.Avatars;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Scheduling;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// What a journey host's body offers a leg on foot (M4 P5b J5b): the headless host's own <see cref="HeadlessBody"/> or the Godot host's player. The leg
/// (<see cref="JourneyRunLeg"/>) and its planning (<see cref="JourneyLegPlanner"/>) are the same for both.
/// </summary>
public interface IJourneyLegBody
{
    /// <summary>The log category of the leg's lines.</summary>
    string LogCategory { get; }

    /// <summary>How long a leg waits for <see cref="WaitReason"/> to clear before it fails with <see cref="WaitFailure"/>.</summary>
    double WaitSeconds { get; }

    /// <summary>The seconds between the runner's route being fed to the collision streamer's corridor.</summary>
    double CorridorSeconds { get; }

    /// <summary>The nav map the outdoor planner reads (null before the body has one; the den needs none).</summary>
    NavMap? Map { get; }

    /// <summary>The body's position (read once <see cref="WaitReason"/> is null).</summary>
    CellFrame Position { get; }

    /// <summary>True while the body stands where the server has the player.</summary>
    bool Placed { get; }

    /// <summary>The server's moves of the player (teleports, recalls, places) seen so far; a change under a run fails the leg <c>travel:run:moved</c>.</summary>
    int Moves { get; }

    /// <summary>One frame of the body (the streamer's pump, the server's moves applied), first in every step of a leg.</summary>
    /// <param name="session">The session.</param>
    /// <param name="now">The frame time.</param>
    void Frame(IGameSessionView session, double now);

    /// <summary>Null once a leg may plan (the player present, the body placed where the server has it, the collision and the tiles round it built); else the named reason it waits.</summary>
    /// <param name="session">The session.</param>
    string? WaitReason(IGameSessionView session);

    /// <summary>The leg's named failure when <see cref="WaitReason"/> did not clear within <see cref="WaitSeconds"/>.</summary>
    /// <param name="session">The session.</param>
    /// <param name="reason">The last wait reason.</param>
    string WaitFailure(IGameSessionView session, string reason);

    /// <summary>A runner over the body through the player's keys.</summary>
    /// <param name="session">The session (its <see cref="IActionApi.Move"/>).</param>
    /// <param name="source">The path source.</param>
    /// <param name="name">The runner's name.</param>
    NavRunner NewRunner(IGameSessionView session, INavPathSource source, string name);

    /// <summary>Feeds the streamer the landblocks ahead on the runner's route.</summary>
    /// <param name="runner">The runner.</param>
    void FollowRoute(NavRunner runner);

    /// <summary>
    /// A door Setup's extent by its id (<see cref="DoorCrossings.SetupExtents"/> over the host's dats), the size of a door the leg's runner maps to its doorway; null for a host that gives none
    /// (every door then assumes <see cref="DoorCrossings.UnknownRadiusMetres"/>, logged once). The two hosts return <c>DoorCrossings.SetupExtents(dats)</c> here.
    /// </summary>
    Func<uint, float?>? SetupExtent => null;

    /// <summary>
    /// M6 14 hub plan: runs work on one of the host's workers and gives its task, or null for a host that plans on its own thread alone (the headless host: its steps are not frames anyone sees). The Godot host gives its
    /// worker pool, and a leg in the rooms of one landblock first works its rooms out there (<see cref="JourneyLegPlanner.RoomsWarmUp"/>), so its plans on the game's thread hold no frame (live 2026-11-16 16:54:52 UTC:
    /// the first walk in the Town Network held the game's frames 12 s).
    /// </summary>
    Func<Action, Task>? OffThread => null;

    /// <summary>
    /// The thinking thread (docs/thinking-thread.md section 3), or null: with it, the raised start's check plan (FC-a2) is worked out there with the walk map lent, as the runner's first plan is. Only a host that holds its decisions
    /// while the thread computes gives one (the autopilot's). Null: the check plans in the leg's step, as before.
    /// </summary>
    ThinkingThread? Thinking => null;

    /// <summary>
    /// M6 sprint (<c>m6-quest-person-reach</c>): the object the body's last physics step ran into (the player's <c>LastTransitionObstacle</c>, as <see cref="INavBody.ContactObject"/> reads it), or 0. A leg to a person
    /// (<see cref="TravelRequest.Person"/>) reads it for its contact rule; a host that gives none answers 0, and the rule never fires.
    /// </summary>
    uint TouchedObject => 0;

    /// <summary>The object <paramref name="controller"/>'s last physics step ran into (its <c>LastTransitionObstacle</c> of the Object kind), or 0: what the hosts give as <see cref="TouchedObject"/>.</summary>
    /// <param name="controller">The player's movement controller.</param>
    static uint ObjectTouchedBy(PlayerMovementController? controller) =>
        controller?.Player.LastTransitionObstacle is { Kind: Lifestone.Data.Physics.Objects.TransitionObstacleKind.Object, Object: { } o } ? o.Id : 0;
}

/// <summary>
/// One leg on foot, the same in both hosts (M4 P5b J5b, from the headless host's leg of J4/F1): every step runs the body's frame; until the body may plan
/// (<see cref="IJourneyLegBody.WaitReason"/>) the leg waits, bounded by <see cref="IJourneyLegBody.WaitSeconds"/>; then it plans once with the shared
/// <see cref="JourneyLegPlanner"/> (goal and source from where the body stands), runs a <see cref="NavRunner"/>, feeds the route's corridor and ends with
/// <see cref="JourneyLegPlanner.Arrived"/> or a named failure (<see cref="JourneyLegPlanner.FailureOf"/>; <c>travel:run:moved</c> when the server moved the
/// player under the run; <c>travel:run:no-path-source</c> when no source could be built).
/// </summary>
/// <param name="planner">The planner.</param>
/// <param name="body">The body.</param>
/// <param name="request">The request.</param>
/// <param name="name">The leg's name.</param>
/// <param name="startedAt">The session clock when the leg was asked for.</param>
/// <param name="log">The log.</param>
public sealed class JourneyRunLeg(JourneyLegPlanner planner, IJourneyLegBody body, TravelRequest request, string name, double startedAt, ILogSink log) : ITravelLeg
{
    /// <summary>How far from the straight line to the goal a portal is carried on the run's list (M6 7 AI), in metres: a landblock; a route wanders less than that off its line. Not retail: Lifestone's own.</summary>
    internal const float KeepOffReachMetres = 192f; // the hub warm-up (JourneyLegPlanner.HubWarmUp) asks the same reach

    /// <summary>
    /// M6 item 14 (<c>m6-vendor-portal-keep-off</c>; live 2026-11-13: the first walk from Uziz's Network drop to its archmage ran into the Haven Residential Halls Portal, which stands outdoors on the way and is in no travel record;
    /// it took the body on touch and the stop, the rung change and the run ended): the portals a walk to a shopkeeper keeps clear of when its request names none: every portal object the client holds a place for
    /// (<see cref="WorldContentCensus.Classify"/>: the Portal bit of the object's description, what the client draws), read when the leg plans. A portal within the clearance of the walk's own end is left out, so an end beside a
    /// portal is never refused (as <c>RungPortal.KeepOffTheOthers</c> leaves the walk's own portal out). Null when no such portal is held. The rule itself is <see cref="PortalKeepOff"/>'s: a plan that cannot keep clear fails by name.
    /// Every walk now keeps these too (<see cref="LegKeepOff"/>, M6 14 m6-14-plaza).
    /// </summary>
    /// <param name="session">The session (its objects).</param>
    /// <param name="goal">The walk's end, global metres.</param>
    internal static PortalKeepOff? LivePortals(IGameSessionView session, Vector2 goal)
    {
        ArgumentNullException.ThrowIfNull(session);
        List<KeptPortal>? held = null;
        foreach (var o in session.State.Objects.All)
        {
            if (o.IsSelf || o.Position is not { } p || WorldContentCensus.Classify(o.Weenie) != WorldContentKind.Portal)
            {
                continue;
            }

            var at = new NavPoint(p.CellId & 0xFFFF0000u, p.Frame.Origin).Global;
            if (Vector2.Distance(at, goal) <= PortalKeepOff.ClearanceMetres)
            {
                continue;
            }

            (held ??= []).Add(new KeptPortal(o.Name, at, p.Frame.Origin.Z, (p.CellId & 0xFFFF) < 0x100));
        }

        return held is null ? null : new PortalKeepOff(held);
    }

    /// <summary>
    /// M6 14 (m6-14-plaza; live ladder62, 2026-11-17 16:29:41 UTC: the walk to the Yinar Portal's front kept off its own portal alone, the plaza's other eighteen being in no travel record, and Sand's Edge Portal took her): the list every walk keeps,
    /// whatever its purpose. The request's own list first (a hop's: its own portal and the others, <see cref="RungPortal.KeepOffForFront"/>), then every portal the travel data and the world know (<see cref="RungPortal.AllKnown"/>, the placed
    /// portals of <see cref="Lifestone.Client.Session.Travel.WorldPortals"/>) and every portal object the client holds (<see cref="LivePortals"/>: a portal no file places). A portal already on the request's list (within 0.5 m) is not added twice, and one the request did not
    /// name that stands within the clearance of the walk's end is left out, so an end beside a portal (a seek's own portal, a front 3 m off it) is never refused. Null when no portal is near (the runner's <see cref="PortalKeepOff.Near"/> trims the rest).
    /// </summary>
    /// <param name="session">The session (its objects).</param>
    /// <param name="request">The leg's request (its list, or none).</param>
    /// <param name="from">The walk's start, global metres.</param>
    /// <param name="goal">The walk's end, global metres.</param>
    internal static PortalKeepOff? LegKeepOff(IGameSessionView session, TravelRequest request, Vector2 from, Vector2 goal)
    {
        ArgumentNullException.ThrowIfNull(request);
        return LegKeepOffOf(request.KeepOff, LivePortals(session, goal)?.Portals ?? [], from, goal);
    }

    /// <summary><see cref="LegKeepOff(IGameSessionView, TravelRequest, Vector2, Vector2)"/>'s rule over the request's own list <paramref name="own"/> and the portal objects held, <paramref name="live"/> (none on the offline walk rig).</summary>
    /// <param name="own">The request's list, or null.</param>
    /// <param name="live">The portal objects the client holds.</param>
    /// <param name="from">The walk's start, global metres.</param>
    /// <param name="goal">The walk's end, global metres.</param>
    internal static PortalKeepOff? LegKeepOffOf(PortalKeepOff? own, IReadOnlyList<KeptPortal> live, Vector2 from, Vector2 goal)
    {
        var kept = new List<KeptPortal>(own?.Near(from, goal, KeepOffReachMetres).Portals ?? []);
        foreach (var p in RungPortal.AllKnown.Concat(live))
        {
            if (SegmentMetres(p.Global, from, goal) > KeepOffReachMetres || Vector2.Distance(p.Global, goal) <= PortalKeepOff.ClearanceMetres || kept.Exists(q => Vector2.Distance(q.Global, p.Global) <= SamePortalMetres))
            {
                continue;
            }

            kept.Add(p);
        }

        return kept.Count == 0 ? null
            : own is not null ? new PortalKeepOff(kept, own.Clearance, own.OwnClearance)
            : new PortalKeepOff(kept);
    }

    private static float SegmentMetres(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var length2 = ab.LengthSquared();
        return Vector2.Distance(p, a + (ab * (length2 <= 1e-8f ? 0f : Math.Clamp(Vector2.Dot(p - a, ab) / length2, 0f, 1f))));
    }

    /// <summary>How near two records of a portal stand to be the same object (<c>RungPortal</c>'s rule), in metres. Not retail: Lifestone's own.</summary>
    private const float SamePortalMetres = 0.5f;

    private NavRunner? _runner;
    private TravelStatus _status = TravelStatus.Running;
    private double _nextCorridor;
    private int _moves;
    private uint _startCell;
    private HashSet<(string Name, Vector2 At)>? _unkeptNamed;
    private Vector2 _goalGlobal;

    /// <summary>
    /// M6 14 (m6-14-plaza): the list is made when the leg plans (<see cref="LegKeepOff"/>); a portal object the client comes to hold later on the way, which no file places (a summoned portal), is not on it: named once by a warning,
    /// <c>TODO(m6-live-portal-mid-run)</c>, never a silent miss (the runner has no replan for a changed list).
    /// </summary>
    private void NoteUnkeptLivePortal(IGameSessionView session)
    {
        if (_runner?.KeepOff is not { } keep || LivePortals(session, _goalGlobal) is not { } live)
        {
            return;
        }

        foreach (var p in live.Portals)
        {
            if (keep.Portals.Any(q => Vector2.Distance(q.Global, p.Global) <= SamePortalMetres) || Vector2.Distance(p.Global, NavMap.FromCellFrame(body.Position).Global) > KeepOffReachMetres || !(_unkeptNamed ??= []).Add((p.Name, p.Global)))
            {
                continue;
            }

            log.Warn(body.LogCategory, "TODO(m6-live-portal-mid-run): a portal the client came to hold on the way is not on the leg's list (it was made when the leg planned; no file places this portal)", new LogField("leg", name), new LogField("portal", p.Name), new LogField("at", p.Global));
        }
    }
    private RaisedStart? _stepOff;
    private WalkAwareness? _routeBoard; // where the runner's route is published (the session's, on its object table)
    private bool _stepOffTried;
    private ThinkingJob<NavPath>? _raisedJob; // the thinking thread: the raised start's check plan out there
    private (INavPathSource Source, CellFrame From, NavGoal Goal)? _raisedAsked; // what it was asked with
    private Task? _warm;
    private bool _warmTried;
    private bool _warmed;
    private double _warmStarted;

    /// <inheritdoc />
    public TravelMeans Means => TravelMeans.Run;

    /// <inheritdoc />
    public string? Failure { get; private set; }

    /// <inheritdoc />
    public string Fields => _runner?.VerdictFields() ?? "route_m=0.0 run_s=0.0";

    /// <inheritdoc />
    public bool ArrivedWithoutSight { get; private set; }

    /// <inheritdoc/>
    public bool JumpCommitted => _runner?.JumpCommitted == true;

    /// <summary>The runner, once the leg planned.</summary>
    public NavRunner? Runner => _runner;

    /// <summary>The leg's name.</summary>
    public string Name => name;

    /// <summary>The last reason the leg waited before it planned, or null.</summary>
    public string? Waited { get; private set; }

    /// <inheritdoc />
    public TravelStatus Step(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_status != TravelStatus.Running)
        {
            return _status;
        }

        body.Frame(session, now);
        if (_runner is null && BeforeRun(session, now) is { } before)
        {
            return before;
        }

        if (_runner is null)
        {
            return Fail("travel:run:no-runner: the leg went on to its runner's step with no runner (BeforeRun)"); // unreachable: BeforeRun returns null only once the runner is made
        }

        if (body.Moves != _moves || !body.Placed)
        {
            return Fail("travel:run:moved: the server moved the player during the run");
        }

        if (session.Clock.Now >= _nextCorridor)
        {
            _nextCorridor = session.Clock.Now + body.CorridorSeconds;
            body.FollowRoute(_runner);
            NoteUnkeptLivePortal(session);
        }

        if (PersonStep(session, now) is { } met)
        {
            return met; // M6 sprint (m6-quest-person-reach): she touched the step's person: the walk is over
        }

        var state = _runner.Step(now);
        (_routeBoard ??= session.State.Objects.WalkAwareness).PublishRoute(this, _runner.IsDone ? null : _runner.Path); // the travel leg reads the runner's own route (TravelLegWakeReach.cs)
        if (!_runner.IsDone)
        {
            return TravelStatus.Running;
        }

        if (JourneyLegPlanner.Arrived(state, request))
        {
            log.Info(body.LogCategory, "the leg arrived", new LogField("leg", name), new LogField("fields", _runner.VerdictFields()));
            return _status = TravelStatus.Arrived;
        }

        ArrivedWithoutSight = state == NavRunState.ArrivedWithoutSight; // the request needed the line (else Arrived above): the typed end (P5b-R5)
        return Fail(JourneyLegPlanner.FailureOf(state, _runner.FailureReason, _startCell));
    }

    /// <summary>
    /// The leg before its runner: the wait for the focus round the body to settle, the step off a raised start, the rooms' warm-up, the path source, the raised start's check (FC-a2; with the thinking thread worked out there,
    /// <see cref="IJourneyLegBody.Thinking"/>), then the runner made and started (<see cref="BeginRun"/>). A status to return now, or null when the step goes on to the runner's own step.
    /// </summary>
    private TravelStatus? BeforeRun(IGameSessionView session, double now)
    {
        if (body.WaitReason(session) is { } reason)
        {
            Waited = reason;
            return session.Clock.Now - startedAt > body.WaitSeconds ? Fail(body.WaitFailure(session, reason)) : TravelStatus.Running;
        }

        if (_stepOff is { } off)
        {
            if (body.Moves != _moves || !body.Placed)
            {
                off.Release();
                return Fail("travel:run:moved: the server moved the player during the step off a raised start");
            }

            switch (off.Step(now))
            {
                case RaisedStartState.Running:
                    return TravelStatus.Running;
                case RaisedStartState.Failed:
                    // Loud, not fatal: the leg plans from where the body stands, and a run the counter still holds fails by the runner's own name (a false raised start on a stair must not fail a leg that runs).
                    log.Warn(body.LogCategory, "the leg " + name + " plans from the raised start: " + off.Failure);
                    break;
            }

            _stepOff = null;
        }

        if (_raisedJob is { } check)
        {
            // The thinking thread: the raised start's check plan back from there (the autopilot's host steps no leg while it computes); the leg goes on with the source and goal it was asked with.
            if (!check.IsSettled)
            {
                return TravelStatus.Running;
            }

            var asked = _raisedAsked!.Value;
            _raisedJob = null;
            _raisedAsked = null;
            log.Info(body.LogCategory, "the raised start's check plan came back from the thinking thread", new LogField("leg", name), new LogField("compute_ms", check.ComputeMilliseconds), new LogField("waited_ms", check.TotalMilliseconds));
            if (check.Error is { } error)
            {
                return Fail($"travel:run:raised-start-check: the check's plan failed on the thinking thread: {error.GetBaseException().GetType().Name}: {error.GetBaseException().Message}");
            }

            if (body.Moves != _moves || !body.Placed)
            {
                return Fail("travel:run:moved: the server moved the player while the raised start's check was worked out");
            }

            return BeginRun(session, now, asked.Source, asked.From, asked.Goal, check.Result);
        }

        var goal = planner.GoalOf(session, request);
        var from = body.Position;
        if (WarmUp(session, from, goal) is { } warming)
        {
            return warming;
        }

        _startCell = from.CellId;
        INavPathSource source;
        try
        {
            var why = "the authored way of " + request.Way?.Count + " points (M6 8 B1)";
            if (request.AuthoredCrossing is { } crossing)
            {
                why = crossing.Name;
                source = new AuthoredCrossingSource(crossing);
            }
            else
                source = request.Way is { Count: > 0 } way ? new AuthoredWaySource(way) : planner.SourceFor(from.CellId, JourneyLegPlanner.GoalCellOf(goal), body.Map, out why);
            JourneyLegPlanner.CrossBesideFurniture(source, session.State.Policy.Role);
            var legs = planner.GiveDungeonLegs(source, from.CellId, JourneyLegPlanner.GoalCellOf(goal), session, log, body.LogCategory, request.SupplementalLegs)
                ?? planner.GiveBuildingLegs(source, from.CellId, JourneyLegPlanner.GoalCellOf(goal), session, log, body.LogCategory);
            LogField[] doors = planner.ShutLockedDoors(source, session) is { } shut ? [new LogField("doors", shut)] : [];
            log.Info(body.LogCategory, "the leg's path source", [new LogField("leg", name), new LogField("from", $"0x{from.CellId:X8}"),
                new LogField("to", $"0x{JourneyLegPlanner.GoalCellOf(goal):X8}"), new LogField("rooms", source is INavRoomSource r ? $"0x{r.Rooms.LandblockId >> 16:X4}" : null), new LogField("why", why), new LogField("legs", legs), .. doors]);
        }
        catch (Exception e) when (e is InvalidOperationException or AggregateException)
        {
            return Fail($"travel:run:no-path-source: {e.GetBaseException().Message}");
        }

        // FC-a2: a body raised on a counter in a building (ACE's walk-to-use carried it up) steps down to the room's floor first, once per leg; the plan is made again from the floor. Not in the den
        // (its room source): a dungeon's ramps are not counters. The check is a bare plan over the source: with the thinking thread it is worked out there, the walk map lent (sprint 16: 909 ms on the game thread, the walk to Renald).
        // An outdoor start is never raised on a counter (RaisedStart.FloorBelow answers null for it first), so its check is no plan at all (sprint 16: 554 ms for the walk to Shoichi from Lin's street, 0xDC3C0011).
        var checks = !_stepOffTried && source is IndoorOutdoorPathSource && !LandDefs.IsOutdoorCell(from.CellId);
        if (checks && body.Thinking is { } thinking)
        {
            var indoors = (IndoorOutdoorPathSource)source;
            var at = from;
            var to = goal;
            var loan = body.Map?.Lend();
            _moves = body.Moves;
            _raisedAsked = (source, from, goal);
            _raisedJob = thinking.Queue($"raised-start check {name}", () => indoors.Plan(at, to, new NavScars()), afterOnMain: () => loan?.Return());
            return TravelStatus.Running;
        }

        return BeginRun(session, now, source, from, goal, checks ? ((IndoorOutdoorPathSource)source).Plan(from, goal, new NavScars()) : null);
    }

    /// <summary>
    /// The raised start's step-off (FC-a2) when <paramref name="check"/>, the bare plan over <paramref name="source"/>, starts from a raised place; else the leg's runner made and started. A status to return now, or null when the step
    /// goes on to the runner's own step.
    /// </summary>
    private TravelStatus? BeginRun(IGameSessionView session, double now, INavPathSource source, CellFrame from, NavGoal goal, NavPath? check)
    {
        if (check is not null && source is IndoorOutdoorPathSource indoors && RaisedStart.FloorBelow(check, from, out var next, indoors.Rooms.RoomFloorUnder(from.CellId, from.Origin + new Vector3(0f, 0f, RaisedStart.FloorToleranceMetres))) is { } floor)
        {
            _stepOffTried = true;
            _moves = body.Moves;
            _stepOff = new RaisedStart(session.Actions.Move, () => body.Position, floor, next, log, body.LogCategory);
            return TravelStatus.Running;
        }

        _runner = body.NewRunner(session, source, "journey-" + name);
        _runner.WalkIndoors = request.WalkIndoors;
        _runner.SkipNpcLaneWait = request.SkipNpcLaneWait;
        _runner.WalkOnly = request.WalkOnly;
        _runner.Doors ??= new SessionDoorFeed(session, log, body.SetupExtent); // M5 item 5, d1: a closed door on the route is opened (purpose=door), not walked through
        if (request.InteractionTarget is { } target)
        {
            // A placed door wins over another copy of its class. For a point walk
            // (the door may not be streamed yet), require the authored location too.
            _runner.IsDoorTarget = door =>
                session.State.Objects.TryGet(door.Guid, out var seen) && seen.Weenie.WeenieClassId == target.Wcid &&
                (target.Guid is { } guid ? door.Guid == guid :
                    door.At.CellId >> 16 == goal.Point.LandblockId >> 16 &&
                    Vector3.Distance(door.At.Origin, goal.Point.Local) <= 0.5f);
        }
        // The hub walk: hand over to the server's walk-to-use once the line is clear. A walk to someone its caller Uses from a reach does the same inside that reach.
        _runner.UseTarget = request.Use
            ?? (request.UseReach > 0 && request.ObjectGuid != 0 && session.State.Objects.TryGet(request.ObjectGuid, out var used) && used.Position is { } usedAt
                ? new NavUseTarget(request.ObjectGuid, usedAt, (float)request.Range) { MaxMetres = (float)request.UseReach }
                : null);
        // M6 14 (m6-14-plaza): every walk keeps clear of every portal near its line: the request's list, the known and placed portals, and the ones the client holds (LegKeepOff)
        _goalGlobal = goal.Point.Global;
        if (LegKeepOff(session, request, NavMap.FromCellFrame(from).Global, goal.Point.Global) is { } keep)
        {
            _runner.KeepOff = keep.Near(NavMap.FromCellFrame(from).Global, goal.Point.Global, KeepOffReachMetres); // M6 7 AI
            log.Info(body.LogCategory, "the leg keeps clear of portals", new LogField("leg", name), new LogField("portals", _runner.KeepOff.Portals.Count), new LogField("of", keep.Portals.Count), new LogField("clearance_m", keep.Clearance), new LogField("near", string.Join(", ", _runner.KeepOff.Portals.Select(p => p.Name))));
        }

        _moves = body.Moves;
        _runner.Start(goal, now);
        log.Info(body.LogCategory, "a leg on foot begins", JourneyLegPlanner.BeginFields(name, request, goal, from.CellId));
        return _warmed ? TravelStatus.Running : null; // M6 14 hub plan: the runner's first plan in the next frame, not in this one with the source's
    }

    /// <summary>The least the body must move between two steps of the leg for a contact to count as this step's (<see cref="PersonStep"/>), in metres: NavRunner's own bar for its goal's contact. Not retail: Lifestone's own.</summary>
    private const float PersonContactMoveMetres = 0.001f;

    private uint _personGoal;
    private bool _personDeferred;
    private CellFrame? _personLastAt;

    /// <summary>M6 sprint (<c>m6-quest-person-reach</c>): the step's person's guid once the leg made him its goal, else 0.</summary>
    public uint PersonGoal => _personGoal;

    /// <summary>
    /// M6 sprint (<c>m6-quest-person-reach</c>; run 11 2026-11-21 14:45:08 to 14:45:44 UTC: the walk to Shoichi, a point walk since he was not in view at 0xDC3C0011, touched his body 0x80003F2C at 14:45:08.350, 1.0 m from his point,
    /// then ran 15 stuck rungs and ended Blocked). Each step of a leg to a person (<see cref="TravelRequest.Person"/>), before the runner's own:
    /// <list type="number">
    /// <item><b>The contact.</b> Check before: the object her last physics step ran into (<see cref="IJourneyLegBody.TouchedObject"/>) is one of his weenie class, and the body moved since the leg's last step (a contact left from an
    /// older step does not count, the runner's own rule for its goal). Act: the keys up (<see cref="NavRunner.Pause"/>), the leg ends Arrived. The check after is the station's own reach check, as for every arrival.</item>
    /// <item><b>The goal.</b> Check before: the runner still walks to the point (no object goal, no authored way), it runs (not paused, not yielding to the server's MoveTo, no jump committed), and he is in view
    /// (<see cref="TravelPerson.Find"/> names an object the client holds with a place). Act: the runner's goal becomes him (<see cref="NavRunner.Start"/> with the object goal <see cref="JourneyLegPlanner.GoalOf"/> makes of the
    /// request with his guid and range: his live point, the request's room), so section 122's arrival applies. Check after: the runner's goal names him; else a warning, and the point walk goes on.</item>
    /// </list>
    /// Null: the leg goes on to the runner's step.
    /// </summary>
    private TravelStatus? PersonStep(IGameSessionView session, double now)
    {
        if (request.Person is not { } person || _runner is null)
        {
            return null;
        }

        var at = body.Position;
        var moved = _personLastAt is { } last && (last.CellId != at.CellId || Vector3.DistanceSquared(last.Origin, at.Origin) > PersonContactMoveMetres * PersonContactMoveMetres);
        _personLastAt = at;
        var touched = body.TouchedObject;
        if (moved && touched != 0 && session.State.Objects.TryGet(touched, out var met) && met.Weenie.WeenieClassId == person.Wcid)
        {
            _runner.Pause(); // the keys up; Dispose releases the rest
            var metres = met.Position is { } there ? NavMap.FromCellFrame(at).HorizontalDistance(NavMap.FromCellFrame(there)) : float.NaN;
            log.Info(
                body.LogCategory,
                "the leg arrived: she touched the step's person (contact; m6-quest-person-reach)",
                new LogField("leg", name),
                new LogField("person", person.Name),
                new LogField("object", $"0x{touched:X8}"),
                new LogField("wcid", person.Wcid),
                new LogField("metres", metres),
                new LogField("cell", $"0x{at.CellId:X8}"),
                new LogField("goal", _personGoal != 0 ? "him" : "the point"),
                new LogField("fields", _runner.VerdictFields()));
            return _status = TravelStatus.Arrived;
        }

        if (_personGoal != 0 || request.ObjectGuid != 0 || request.Way is { Count: > 0 })
        {
            return null; // the goal is a person already, or the leg follows an authored way (planned to its own points)
        }

        var guid = person.Find();
        if (guid == 0 || !session.State.Objects.TryGet(guid, out var him) || him.Position is not { } his)
        {
            return null;
        }

        if (_runner.State != NavRunState.Running || _runner.JumpCommitted || _runner.HandedToUse)
        {
            if (!_personDeferred)
            {
                _personDeferred = true;
                log.Info(body.LogCategory, "the step's person is in view; the leg's goal becomes him once the run runs again (m6-quest-person-reach)", new LogField("leg", name), new LogField("person", person.Name), new LogField("object", $"0x{guid:X8}"),
                    new LogField("state", _runner.State.ToString()), new LogField("jump", _runner.JumpCommitted), new LogField("use", _runner.HandedToUse));
            }

            return null;
        }

        var goal = planner.GoalOf(session, request with { ObjectGuid = guid, Range = person.Range });
        _runner.Start(goal, now);
        _personGoal = guid;
        _goalGlobal = goal.Point.Global;
        var fields = new[]
        {
            new LogField("leg", name), new LogField("person", person.Name), new LogField("object", $"0x{guid:X8}"), new LogField("wcid", person.Wcid),
            new LogField("goal", goal.Point.ToString()), new LogField("cell", goal.CellId is { } c ? $"0x{c:X8}" : "outdoor"),
            new LogField("range_m", person.Range.ToString("0.0#", CultureInfo.InvariantCulture)),
            new LogField("metres", NavMap.FromCellFrame(at).HorizontalDistance(NavMap.FromCellFrame(his))), new LogField("from", $"0x{at.CellId:X8}"),
        };
        if (_runner.Goal is { Guid: { } named } && named == guid)
        {
            log.Info(body.LogCategory, "the leg's goal becomes the step's person: he is in view (an object goal: it arrives at reach or on contact, docs/session.md section 122; m6-quest-person-reach)", fields);
        }
        else
        {
            log.Warn(body.LogCategory, "the leg's goal did not become the step's person: the point walk goes on (m6-quest-person-reach)", fields);
        }

        return null;
    }

    /// <inheritdoc />
    public void Pause()
    {
        _stepOff?.Release();
        _runner?.Pause();
    }

    /// <inheritdoc />
    public void Resume(double now) => _runner?.Resume(now);

    /// <inheritdoc />
    public void Dispose()
    {
        if (_status == TravelStatus.Running)
        {
            _status = TravelStatus.Failed;
            Failure ??= "travel:run:abandoned";
        }

        _routeBoard?.PublishRoute(this, null); // the route ends with the walk
        _stepOff?.Release();
        _runner?.Dispose(); // no key stays held
    }

    /// <summary>
    /// M6 14 hub plan, before the leg plans: with a host that has workers (<see cref="IJourneyLegBody.OffThread"/>) and a leg in the rooms of one landblock (<see cref="JourneyLegPlanner.RoomsWarmUp"/>), the rooms are worked out
    /// on a worker first, once a leg, while the game's frames go on; the leg plans when the work is done (Running until then). Check after: a server move of the player while the worker ran fails the leg
    /// <c>travel:run:moved</c>, as under a run; a worker that failed is logged loudly and the leg plans on the game's thread as before. Null: plan now.
    /// </summary>
    private TravelStatus? WarmUp(IGameSessionView session, in CellFrame from, NavGoal goal)
    {
        if (_warm is { } warm)
        {
            if (!warm.IsCompleted)
            {
                return TravelStatus.Running;
            }

            _warm = null;
            var ms = new LogField("ms", (session.Clock.Now - _warmStarted) * 1000.0); // the session's clock
            if (warm.Exception?.GetBaseException() is { } error)
            {
                log.Warn(body.LogCategory, "the leg's rooms could not be worked out on a worker: the leg plans them on the game's thread", new LogField("leg", name), ms, new LogField("error", error.Message));
            }
            else
            {
                log.Info(body.LogCategory, "the leg's rooms were worked out on a worker", new LogField("leg", name), ms);
            }

            return body.Moves != _moves || !body.Placed ? Fail("travel:run:moved: the server moved the player while the leg's rooms were worked out") : null;
        }

        if (_warmTried || request.Way is { Count: > 0 } || request.AuthoredCrossing is not null || body.OffThread is not { } offThread)
        {
            return null;
        }

        _warmTried = true;
        var keep = LegKeepOff(session, request, NavMap.FromCellFrame(from).Global, goal.Point.Global)?
            .Near(NavMap.FromCellFrame(from).Global, goal.Point.Global, KeepOffReachMetres).WithOwnClearance(PortalKeepOff.OwnReach(NavRunner.StopMetres(goal.StopTolerance))); // the list the runner will keep (ResolveKeepOff)
        if (planner.RoomsWarmUp(from, goal, keep, session.State.Policy.Role) is not { } work)
        {
            return null;
        }

        _moves = body.Moves;
        _warmed = true;
        _warmStarted = session.Clock.Now;
        _warm = offThread(work);
        log.Info(body.LogCategory, "the leg's rooms are worked out on a worker before it plans", new LogField("leg", name), new LogField("from", $"0x{from.CellId:X8}"),
            new LogField("to", $"0x{JourneyLegPlanner.GoalCellOf(goal):X8}"), new LogField("rooms", $"0x{from.CellId >> 16:X4}"), new LogField("kept_portals", keep?.Portals.Count ?? 0));
        return TravelStatus.Running;
    }

    private TravelStatus Fail(string why)
    {
        _routeBoard?.PublishRoute(this, null); // the route ends with the walk
        _stepOff?.Release();
        _runner?.Dispose();
        Failure = why;
        log.Warn(body.LogCategory, $"the leg {name} failed: {why}");
        return _status = TravelStatus.Failed;
    }
}

/// <summary>
/// The rule a body that belongs to the play (the Godot host's player) waits on before a leg plans (M4 P5b J5b, the headless body's
/// <see cref="HeadlessStreamer.IsFocusSettled"/> rule): the player present, the body placed within <see cref="HeadlessJourneyRunnerHost.MovedMetres"/> of where
/// the server has it, and the focus round the body's cell settled (the collision and the nav tiles built). Never a plan over missing tiles (live: <c>no-tile</c>,
/// <c>start-not-attached</c>); a wait past <see cref="Seconds"/> fails by the name <c>travel:run:not-settled:&lt;cell&gt;</c>.
/// </summary>
public static class JourneySettleGate
{
    /// <summary>How long a leg waits (the headless body's wait, <see cref="WayfindScenario.SettleSeconds"/>; Lifestone's own).</summary>
    public const double Seconds = WayfindScenario.SettleSeconds;

    /// <summary>The failure's name.</summary>
    public const string NotSettled = "travel:run:not-settled";

    /// <summary>Null once a leg may plan; else the named reason (<c>not-present</c>, <c>not-placed:&lt;cell&gt;</c>, <c>focus-not-settled:&lt;cell&gt;</c>).</summary>
    /// <param name="session">The session (where the server has the player).</param>
    /// <param name="body">The body's position when it is placed, else null.</param>
    /// <param name="focusSettled">True once the focus round a cell has settled (the host's streamer; called only for a placed body).</param>
    public static string? Reason(IGameSessionView session, CellFrame? body, Func<uint, bool> focusSettled)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(focusSettled);
        var self = session.State.Self;
        if (self.Travel != SelfTravel.Present || self.Position is not { } server)
        {
            return "not-present: the player is not present in the world (portal space or a login)";
        }

        if (body is not { } at || JourneyLegPlanner.Moved(server, at, HeadlessJourneyRunnerHost.MovedMetres))
        {
            return $"not-placed:0x{server.CellId:X8}: the player's body is not placed where the server has the player yet";
        }

        return focusSettled(at.CellId) ? null : $"focus-not-settled:0x{at.CellId:X8}: the collision and the nav tiles round the player's cell are not built yet";
    }

    /// <summary>The failure after the wait: <c>travel:run:not-settled:&lt;cell&gt;</c> with the last reason.</summary>
    /// <param name="cell">The body's cell, else the server's.</param>
    /// <param name="reason">The last reason.</param>
    public static string Failure(uint cell, string reason) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{NotSettled}:0x{cell:X8}: not ready within {Seconds:0} s ({reason})");
}
