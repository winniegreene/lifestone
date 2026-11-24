using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Scheduling;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>
/// What a runner needs to pilot its body by the ghost (<see cref="NavRunnerOptions.Pilot"/>): the live controller, the mirror of
/// its world, a frozen copy of what the ghosts ask her weenie, and a pilot over ghosts in the mirror (docs/wayfinding.md,
/// "The ghost pilot"). One a walker. <see cref="TakeLive"/> is the game thread's; between two of them the pilot may plan on
/// another thread.
/// </summary>
public sealed class GhostPilotHost
{
    /// <summary>A pilot for <paramref name="live"/>'s body.</summary>
    /// <exception cref="ArgumentException">The live player has no weenie.</exception>
    public GhostPilotHost(PlayerMovementController live)
    {
        ArgumentNullException.ThrowIfNull(live);
        Live = live;
        Weenie = new PilotWeenie(live.Player.Weenie ?? throw new ArgumentException("the live player has no weenie", nameof(live)));
        Mirror = new GhostWorld(live.Player.World.Compat);
        Pilot = new GhostPilot(() => new GhostBody(Mirror.World, live, Weenie));
    }

    /// <summary>The live controller.</summary>
    public PlayerMovementController Live { get; }

    /// <summary>The mirror of the live world the ghosts step in.</summary>
    public GhostWorld Mirror { get; }

    /// <summary>What the ghosts ask of her weenie, as the live one answered at the last <see cref="TakeLive"/>.</summary>
    public PilotWeenie Weenie { get; }

    /// <summary>The pilot.</summary>
    public GhostPilot Pilot { get; }

    /// <summary>
    /// The host's frame for the ghosts, in seconds: the live controller's steady physics step when it has one (<see cref="MovementOptions.SteadyStepSeconds"/>), else
    /// <paramref name="frameSeconds"/> (a rig's fixed frame); NaN when neither is known, and then there is no pilot.
    /// </summary>
    public double FrameSeconds(double frameSeconds) => Live.Options.SteadyStepSeconds > 0.0 ? Live.Options.SteadyStepSeconds : frameSeconds;

    /// <summary>The mirror brought up to the live world as it is now, her weenie read again, and the live body copied into the pilot's trunk (the game thread).</summary>
    public void TakeLive()
    {
        Weenie.Read(Live.Player.Weenie!);
        Mirror.Sync(Live.Player.World, Live.Player);
        Pilot.Trunk.CopyFrom(Live);
    }
}

/// <summary>The ghost pilot's side of the runner: a plan of keys made on the ghost, played back a physics step at a time and checked against the body (docs/wayfinding.md, "The ghost pilot").</summary>
public sealed partial class NavRunner
{
    /// <summary>How many physics steps of plan are kept ahead of the body, at least (a plan made again mid-walk; a route's first plan is made whole).</summary>
    public const int PilotAheadSteps = 45;

    /// <summary>How far the body may be from where the plan put it and still be on the plan, in metres (the ghost is exact: this covers only the host's own clock arithmetic).</summary>
    public const float PilotSameMetres = 1e-3f;

    /// <summary>How far the body's heading may be from the plan's and still be on the plan, in degrees.</summary>
    public const double PilotSameDegrees = 0.05;

    /// <summary>How near its end a truncated plan's line counts as reached, in metres (the stretch before a building's door, an object goal's route).</summary>
    public const float PilotLineEndMetres = 0.5f;

    /// <summary>The physics steps a pilot may spend in one runner step on a plan made again mid-walk, before it goes on in the next.</summary>
    public const long PilotStepBudget = 6000;

    /// <summary>The physics steps a pilot may spend on a route's whole first plan, made before its first key.</summary>
    public const long PilotWholeBudget = 400_000;

    /// <summary>How often on one route the body may be off its plan before the route is left to the other steerings (something there keeps moving it: a server's corrections, frames that will not hold their step).</summary>
    public const int PilotMaxDifferences = 3;

    /// <summary>How fast a body may be moving and still count as standing for a route's first plan on the thinking thread, in metres a second.</summary>
    public const float PilotStandingSpeed = 0.05f;

    /// <summary>Routes whose whole plan the ghost ran to its end without meeting anything, before the first key.</summary>
    public int PilotConfirmed { get; private set; }

    /// <summary>Plans the pilot began in this run (each route's first, and one after each difference).</summary>
    public int PilotPlans { get; private set; }

    /// <summary>Times the body was not where the plan put it and the pilot planned again from where it was.</summary>
    public int PilotDifferences { get; private set; }

    /// <summary>Routes the pilot left to the other steerings (the ghost did not walk them clean, or the body left its plan too often).</summary>
    public int PilotHandOvers { get; private set; }

    /// <summary>Why the pilot last left a route to the other steerings, or null.</summary>
    public string? PilotHandOverWhy { get; private set; }

    /// <summary>Physics steps the pilot's plan held the keys.</summary>
    public int PilotFrames { get; private set; }

    /// <summary>Physics steps the pilot's ghosts ran in this run.</summary>
    public long PilotGhostSteps { get; private set; }

    /// <summary>The time the pilot's planning took in this run, in milliseconds (on the thinking thread, the thread's own).</summary>
    public double PilotPlanMilliseconds { get; private set; }

    /// <summary>
    /// The pilot's counters as fields, on every <c>run ended</c> line: <c>pilot_confirmed= pilot_plans= pilot_differences= pilot_handovers= pilot_steps= pilot_ghost_steps=
    /// pilot_ms= pilot_left=</c> (the last: why a route was left to the other steerings, or <c>none</c>), then the live player's echo counts.
    /// </summary>
    public string PilotFields() => string.Create(
        CultureInfo.InvariantCulture,
        $"pilot_confirmed={PilotConfirmed} pilot_plans={PilotPlans} pilot_differences={PilotDifferences} pilot_handovers={PilotHandOvers} pilot_steps={PilotFrames} pilot_ghost_steps={PilotGhostSteps} pilot_ms={PilotPlanMilliseconds:F1} pilot_left={(PilotHandOverWhy is { } why ? "\"" + why + "\"" : "none")}{PilotEchoFields()}");

    /// <summary>The live player's echo counts since it was made (<see cref="MovementStats.EchoesHeld"/> and the rest), when a pilot has one: how the hold of <see cref="MovementOptions.EchoDelaySteps"/> fares.</summary>
    private string PilotEchoFields() => Options.Pilot?.Live.Stats is { } stats
        ? string.Create(CultureInfo.InvariantCulture, $" echoes_held={stats.EchoesHeld} echoes_late={stats.EchoesLate} echoes_unmatched={stats.EchoesUnmatched} echo_steps_max={stats.EchoStepsMax}")
        : string.Empty;

    private void ResetPilotCounters()
    {
        PilotConfirmed = 0;
        PilotPlans = 0;
        PilotDifferences = 0;
        PilotHandOvers = 0;
        PilotHandOverWhy = null;
        PilotFrames = 0;
        PilotGhostSteps = 0;
        PilotPlanMilliseconds = 0.0;
    }

    private NavRoute? _pilotRoute;
    private NavRoute? _pilotGaveUpOn;
    private int _pilotIndex;
    private long _pilotSerial;
    private bool _pilotForward;
    private int _pilotTurn;
    private bool _pilotRunKey;
    private long _pilotStepsCounted;
    private int _pilotRouteDifferences;
    private CellFrame _pilotStart;
    private ThinkingJob<long>? _pilotJob;
    private readonly List<Vector3> _pilotLine = [];

    /// <summary>
    /// The pilot's keys for this step. A route new to it is first planned whole on the ghost (on the thinking thread where the runner has one, the body standing); a
    /// route the ghost walked clean is played back: after each physics step the body is compared with the plan's place for it, and the next step's keys are set. A
    /// body off its plan is planned again from where it is. False leaves the step to the other steerings (no pilot, the body in the air, a route the ghost did not
    /// walk clean).
    /// </summary>
    private bool PilotSteer(NavRoute route, in CellFrame position, int next)
    {
        if (Options.Pilot is not { } host || double.IsNaN(host.FrameSeconds(Options.FrameSeconds)))
        {
            return false;
        }

        var pilot = host.Pilot;
        if (_pilotJob is { } job)
        {
            if (!job.IsCompleted)
            {
                SetTurn(0);
                SetForward(false);
                _lastProgressTime = _lastTime;
                return true; // the route's plan is on the thinking thread: the body stands until it is back
            }

            _pilotJob = null;
            PilotPlanMilliseconds += job.ComputeMilliseconds;
            CountGhostSteps(pilot);
            if (job.Error is { } error)
            {
                var root = error.GetBaseException();
                _log.Error(LogCategory, "the pilot's plan failed on the thinking thread", new LogField("name", Options.Name), new LogField("error", root.GetType().Name), new LogField("message", root.Message), new LogField("stack", root.StackTrace ?? "none"));
                return PilotLeaves(route, position, "the plan failed on the thinking thread: " + root.GetType().Name);
            }

            if (!ReferenceEquals(route, _pilotRoute))
            {
                _pilotRoute = null; // the route changed while its plan was made: the new one is planned
            }
            else if (!PilotWalkedClean(route, position, pilot))
            {
                return false;
            }
            else if (!PilotSame(position, _pilotStart) || _forward || _turn != 0)
            {
                _pilotRoute = null; // she is not where the plan began (something moved her while it was made): planned again
            }
        }

        if (ReferenceEquals(route, _pilotGaveUpOn) || !_body.OnGround)
        {
            _pilotRoute = null;
            return false;
        }

        var serial = host.Live.PhysicsSteps;
        var planned = ReferenceEquals(route, _pilotRoute);
        if (planned && (_forward != _pilotForward || _turn != _pilotTurn || _runKey != _pilotRunKey))
        {
            planned = false; // another hand changed the keys (a door's stop, a rung, a pause): the plan is not what is held
            PilotNote("the keys are not the plan's", position, default);
        }

        if (planned && _pilotIndex > 0)
        {
            if (serial == _pilotSerial)
            {
                _pilotRests = PilotRests(pilot);
                return true; // no physics step since the keys were set: they stay
            }

            var expected = pilot.Frames[_pilotIndex - 1].After;
            if (serial != _pilotSerial + 1 || !PilotSame(position, expected))
            {
                planned = false;
                PilotDifferences++;
                PilotNote(serial != _pilotSerial + 1 ? "more than one physics step ran between two of the runner's" : "the body is not where the plan put it", position, expected);
                if (++_pilotRouteDifferences > PilotMaxDifferences)
                {
                    return PilotLeaves(route, position, string.Create(CultureInfo.InvariantCulture, $"the body left its plan {_pilotRouteDifferences} times on this route"));
                }
            }
        }

        if (!planned)
        {
            if (!ReferenceEquals(route, _sRoute))
            {
                SimplifyRoute(route);
            }

            if (PilotCut(route, next) < 0)
            {
                return PilotLeaves(route, position, PilotDoorTooNearWhy);
            }

            var first = !ReferenceEquals(route, _pilotRoute) && _pilotRouteDifferences == 0;
            try
            {
                if (first && Options.Thinking is { } thinking)
                {
                    if (_forward || _turn != 0)
                    {
                        // TODO(pilot-on-the-run): a plan that begins with the keys she holds for the steps its making takes would take these routes too.
                        return PilotLeaves(route, position, "the route began on the run (a plan made on the thinking thread begins standing)");
                    }

                    if (_speed > PilotStandingSpeed)
                    {
                        _lastProgressTime = _lastTime;
                        return true; // still coasting from the walk before, keys up: the plan begins once she stands
                    }

                    BeginPilot(host, route, next, position);
                    _pilotJob = thinking.Queue(string.Create(CultureInfo.InvariantCulture, $"pilot {Options.Name}"), () => WholePlan(pilot));
                    _lastProgressTime = _lastTime;
                    return true;
                }

                BeginPilot(host, route, next, position);
                if (first)
                {
                    var watch = Stopwatch.GetTimestamp();
                    WholePlan(pilot);
                    PilotPlanMilliseconds += Stopwatch.GetElapsedTime(watch).TotalMilliseconds;
                    CountGhostSteps(pilot);
                    if (!PilotWalkedClean(route, position, pilot))
                    {
                        return false;
                    }
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // A pilot that cannot plan never stops the walk: the fault is named and the route goes to the other steerings.
                var root = e.GetBaseException();
                _log.Error(LogCategory, "TODO(pilot-fault): the pilot's plan threw; the route goes to the other steerings", new LogField("name", Options.Name), new LogField("error", root.GetType().Name), new LogField("message", root.Message), new LogField("stack", root.StackTrace ?? "none"));
                return PilotLeaves(route, position, "the plan threw: " + root.GetType().Name);
            }
        }

        if (_pilotIndex >= pilot.Frames.Count && pilot.End == PilotEnd.Planning)
        {
            ExtendPilot(pilot);
        }

        if (_pilotIndex >= pilot.Frames.Count && pilot.End == PilotEnd.Planning)
        {
            return true; // the plan's next steps are not worked out yet (the step budget): the keys stay as they are this step
        }

        if (_pilotIndex >= pilot.Frames.Count)
        {
            // The plan has no more steps: it could not go on clean, or it reached its end with the run still going (an object goal out of reach yet, a door ahead).
            return PilotLeaves(route, position, pilot.End + ": " + pilot.Why);
        }

        var frame = pilot.Frames[_pilotIndex++];
        SetRunKey(frame.RunKey);
        SetForward(frame.Forward);
        SetTurn(frame.Turn);
        (_pilotForward, _pilotTurn, _pilotRunKey) = (_forward, _turn, _runKey);
        _pilotSerial = serial;
        _pilotRests = PilotRests(pilot);
        PilotFrames++;
        if (pilot.End == PilotEnd.Planning && pilot.Frames.Count - _pilotIndex < PilotAheadSteps / 2)
        {
            ExtendPilot(pilot);
        }

        return true;
    }

    /// <summary>
    /// Whether the plan being played is a stopping run's with steps still to come: it brings her to rest on the spot with the run key held, so the run does not
    /// end as she enters the arrival radius (<see cref="CheckArrival"/>) but after the plan's last step, when she stands.
    /// </summary>
    private bool PilotRests(GhostPilot pilot) =>
        Options.Stop && pilot.StopsAtRest && (pilot.End == PilotEnd.Planning || (pilot.End == PilotEnd.Arrived && _pilotIndex < pilot.Frames.Count));

    private bool _pilotRests;

    /// <summary>
    /// Whether the pilot holds steps of a plan for <paramref name="route"/> still to play, or is making one. Such a plan was run on the ghost through the real
    /// collision, so the body's distance from the route's line is no reason to plan the route again: only a body that is not where the plan put it is
    /// (<see cref="PilotDifferences"/>).
    /// </summary>
    private bool PilotOnPlan(NavRoute route) =>
        Options.Pilot is { } host && ReferenceEquals(route, _pilotRoute) && (_pilotJob is not null || _pilotIndex < host.Pilot.Frames.Count || host.Pilot.End == PilotEnd.Planning);

    /// <summary>The route's whole plan, on the calling thread (the thinking thread's job, or the runner's own step). Answers the physics steps it ran.</summary>
    private static long WholePlan(GhostPilot pilot)
    {
        pilot.Extend(int.MaxValue, PilotWholeBudget);
        return pilot.GhostSteps;
    }

    /// <summary>
    /// A route counts only once the ghost has run it to its end without meeting anything. True when the pilot's whole plan did; else the route is the other
    /// steerings' from its start, as it was before there was a pilot, and the reason is logged.
    /// </summary>
    private bool PilotWalkedClean(NavRoute route, in CellFrame position, GhostPilot pilot)
    {
        if (pilot.WalkedClean)
        {
            PilotConfirmed++;
            return true;
        }

        var why = pilot.End switch
        {
            PilotEnd.Arrived when pilot.MetFrames > 0 => string.Create(CultureInfo.InvariantCulture, $"its walk met something on {pilot.MetFrames} step(s)"),
            PilotEnd.Arrived => "the coast after its arrival met something",
            PilotEnd.Declined => pilot.Why,
            _ => "its plan was not finished within the step budget",
        };
        PilotLeaves(route, position, "not walked by the ghost: " + why);
        return false;
    }

    /// <summary>The route left to the other steerings, with why; always false (the step is theirs).</summary>
    private bool PilotLeaves(NavRoute route, in CellFrame position, string why)
    {
        _pilotGaveUpOn = route;
        _pilotRoute = null;
        PilotHandOvers++;
        PilotHandOverWhy = why;
        _log.Info(
            LogCategory,
            "the pilot leaves the route to the other steerings",
            new LogField("name", Options.Name),
            new LogField("why", why),
            new LogField("steps_played", _pilotIndex),
            new LogField("at", position.ToString()));
        return false;
    }

    /// <summary>A plan begun from the live body: the mirror synced, the body copied, the line and the goal given.</summary>
    private void BeginPilot(GhostPilotHost host, NavRoute route, int next, in CellFrame position)
    {
        var goal = _goal!;
        SetBack(false);
        SetSide(0);
        var watch = Stopwatch.GetTimestamp();
        host.TakeLive();
        if (!ReferenceEquals(route, _sRoute))
        {
            SimplifyRoute(route);
        }

        var vertices = route.Vertices;
        _pilotLine.Clear();
        var cut = PilotCut(route, next);
        var kept = next;
        _pilotLine.Add(new Vector3(vertices[next].Global, vertices[next].Z));
        for (var i = next + 1; i <= cut; i++)
        {
            if (_sKeep[i] || i == cut)
            {
                PilotHeights(route, kept, i);
                _pilotLine.Add(new Vector3(vertices[i].Global, vertices[i].Z));
                kept = i;
            }
        }

        // TODO(pilot-object-goals): an object goal's route, and outdoors the stretch before a building's door, are planned to the line's end only; the other
        // steerings take the rest (the hand-over's line in the log says so each time).
        var whole = cut == vertices.Count - 1 && !goal.IsObject;
        var end = new Vector2(_pilotLine[^1].X, _pilotLine[^1].Y);
        if (!ReferenceEquals(route, _pilotRoute))
        {
            _pilotRouteDifferences = 0;
        }

        host.Pilot.Begin(new PilotRequest
        {
            Line = _pilotLine.ToArray(),
            Arrive = whole ? goal.Point.Global : end,
            ArriveRadius = whole ? (Options.Stop ? goal.StopTolerance : goal.PassTolerance) : PilotLineEndMetres,
            ArriveHeight = whole && goal.CellId is { } indoor && !LandDefs.IsOutdoorCell(indoor) ? goal.Point.Z : float.NaN,
            Rest = whole ? goal.Point.Global : end,
            Stops = whole && Options.Stop,
            FrameSeconds = host.FrameSeconds(Options.FrameSeconds),
            SteadyStep = host.Live.Options.SteadyStepSeconds > 0.0,
            Band = _pOutdoors ? CrossTrackMetres : PredictBandMetres,
            Forward = _forward,
            Turn = _turn,
            RunKey = _runKey,
            RunKeyToRun = !_move.RunByDefault,
        });
        _pilotRoute = route;
        _pilotIndex = 0;
        _pilotStepsCounted = 0;
        _pilotStart = position;
        (_pilotForward, _pilotTurn, _pilotRunKey) = (_forward, _turn, _runKey);
        PilotPlans++;
        PilotPlanMilliseconds += Stopwatch.GetElapsedTime(watch).TotalMilliseconds;
    }

    private void ExtendPilot(GhostPilot pilot)
    {
        var watch = Stopwatch.GetTimestamp();
        pilot.Extend(_pilotIndex + PilotAheadSteps, Options.PilotStepsPerStep);
        CountGhostSteps(pilot);
        PilotPlanMilliseconds += Stopwatch.GetElapsedTime(watch).TotalMilliseconds;
    }

    private void CountGhostSteps(GhostPilot pilot)
    {
        PilotGhostSteps += pilot.GhostSteps - _pilotStepsCounted;
        _pilotStepsCounted = pilot.GhostSteps;
    }

    /// <summary>
    /// The vertices between two kept ones of the steering line whose height is more than <see cref="PilotHeightMetres"/> off the straight slope between them (a ramp
    /// begins or ends there), added to the pilot's line in order: the steering line is simplified seen from above, and the pilot measures heights along it.
    /// </summary>
    private void PilotHeights(NavRoute route, int first, int last)
    {
        if (last - first < 2)
        {
            return;
        }

        var vertices = route.Vertices;
        var (from, to) = (route.ArcLengthAt(first), route.ArcLengthAt(last));
        var worst = PilotHeightMetres;
        var at = -1;
        for (var i = first + 1; i < last; i++)
        {
            var t = to > from ? (route.ArcLengthAt(i) - from) / (to - from) : 0f;
            var off = MathF.Abs(vertices[i].Z - (vertices[first].Z + ((vertices[last].Z - vertices[first].Z) * t)));
            if (off > worst)
            {
                worst = off;
                at = i;
            }
        }

        if (at < 0)
        {
            return;
        }

        PilotHeights(route, first, at);
        _pilotLine.Add(new Vector3(vertices[at].Global, vertices[at].Z));
        PilotHeights(route, at, last);
    }

    /// <summary>How far a dropped vertex's height may be off the slope between its kept neighbours before the pilot's line keeps it, in metres.</summary>
    public const float PilotHeightMetres = 0.5f;

    /// <summary>
    /// The last vertex of the route the pilot plans to: the route's end, or outdoors the vertex <see cref="PredictDoorHandOverMetres"/> before a building's door or a door the
    /// route crosses on plain land (<see cref="BareCrossing"/>): the ordinary steering's doorway rules take the approach and the doorway. -1 when even the next vertex lies within
    /// that distance of the door: a plan to it would hand her over at a run inside the doorway rules' stretch, so there is nothing for the pilot to take.
    /// </summary>
    private int PilotCut(NavRoute route, int next)
    {
        var last = route.Vertices.Count - 1;
        if (!_pOutdoors)
        {
            return last;
        }

        var door = BareCrossingAhead(route, _steerProgress);
        for (var i = next; i <= last && route.ArcLengthAt(i) < door; i++)
        {
            if (i < _sDoor.Length && _sDoor[i])
            {
                door = route.ArcLengthAt(i);
                break;
            }
        }

        if (float.IsPositiveInfinity(door))
        {
            return last;
        }

        var cut = last;
        while (cut > next && door - route.ArcLengthAt(cut) < PredictDoorHandOverMetres)
        {
            cut--;
        }

        return door - route.ArcLengthAt(cut) < PredictDoorHandOverMetres ? -1 : cut;
    }

    /// <summary>Why the pilot leaves a route whose door is nearer than <see cref="PredictDoorHandOverMetres"/> to its next vertex (<see cref="PilotCut"/> answers -1).</summary>
    private const string PilotDoorTooNearWhy = "a door is within the doorway rules' stretch of the route's next vertex";

    private static bool PilotSame(in CellFrame live, in CellFrame planned) =>
        live.CellId == planned.CellId
        && Vector3.Distance(live.Frame.Origin, planned.Frame.Origin) <= PilotSameMetres
        && Math.Abs(Normalize(RetailFrames.GetHeading(live.Frame) - RetailFrames.GetHeading(planned.Frame))) <= PilotSameDegrees;

    private void PilotNote(string what, in CellFrame position, in CellFrame expected)
    {
        if (PilotDifferences + PilotHandOvers > ContactLogLimit)
        {
            return;
        }

        _log.Info(
            LogCategory,
            "the pilot plans again: " + what,
            new LogField("name", Options.Name),
            new LogField("step", _pilotIndex),
            new LogField("at", position.ToString()),
            new LogField("planned", expected.CellId == 0 ? "none" : expected.ToString()),
            new LogField("off_m", expected.CellId == 0 ? "none" : Vector3.Distance(position.Frame.Origin, expected.Frame.Origin).ToString("F4", CultureInfo.InvariantCulture)),
            new LogField("keys", string.Create(CultureInfo.InvariantCulture, $"turn={_turn} forward={_forward}")));
    }
}
