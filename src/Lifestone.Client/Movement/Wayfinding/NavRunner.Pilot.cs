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
/// another thread, and <see cref="Planning"/> names that plan's job so no other runner of the walker touches the pilot meanwhile.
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

    /// <summary>The job of the plan last handed to the thinking thread, or null. While it has not ended, the mirror and the pilot are that thread's. The game thread's.</summary>
    public ThinkingJob? Planning { get; set; }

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

    /// <summary>Runs that ended where the pilot's plan rested short of a spot that stands against a wall (<see cref="PilotShortArriveMetres"/>).</summary>
    public int PilotShortArrivals { get; private set; }

    /// <summary>
    /// How much further from the spot than the goal's stop tolerance a plan that stopped short may rest and the run still end there, in metres. A plan stops
    /// short only when no clean step from rest reaches the spot (<see cref="PilotEnd.StoppedShort"/>): on the walk to the Town Network room 0x00070110, whose
    /// spot stands 0.45 m from a wall, the plans rested 0.47 to 0.81 m from it against a tolerance of 0.5 m (<c>GhostPilotLiveDatTests</c>, 14 stall times).
    /// </summary>
    public const float PilotShortArriveMetres = 0.35f;

    /// <summary>Whether she stands within the goal's stop tolerance and <see cref="PilotShortArriveMetres"/> of its spot, on its floor.</summary>
    private bool PilotRestsBySpot(in CellFrame position, NavGoal goal)
    {
        var here = NavMap.FromCellFrame(position);
        return here.HorizontalDistance(goal.Point) <= goal.StopTolerance + PilotShortArriveMetres
            && !(goal.CellId is { } indoor && !LandDefs.IsOutdoorCell(indoor) && MathF.Abs(here.Z - goal.Point.Z) > ArrivalHeightMetres);
    }

    private bool _pilotWhole;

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

    /// <summary>
    /// The live player's echo counts in this run (<see cref="MovementStats.EchoesHeld"/> and the rest, since <see cref="Start"/>), for a body that is the
    /// player's controller: how the hold of <see cref="MovementOptions.EchoDelaySteps"/> fares.
    /// </summary>
    private string PilotEchoFields() => EchoStats is { } stats
        ? string.Create(
            CultureInfo.InvariantCulture,
            $" echoes_held={stats.EchoesHeld - _echoesHeldAtStart} echoes_late={stats.EchoesLate - _echoesLateAtStart} echoes_unmatched={stats.EchoesUnmatched - _echoesUnmatchedAtStart} echo_steps_max={stats.EchoStepsMax}")
        : string.Empty;

    private MovementStats? EchoStats => Options.Pilot?.Live.Stats ?? (_body as ControllerNavBody)?.Controller.Stats;

    private long _echoesHeldAtStart;
    private long _echoesLateAtStart;
    private long _echoesUnmatchedAtStart;

    /// <summary>
    /// A pause or a cancel with the pilot's plan still on the thinking thread: the plan was for keys now let go, so the thread is told to drop it
    /// (<see cref="GhostPilot.GiveUp"/>) and the walk that comes next is planned anew. Without this the thread would finish a plan nobody plays before the next.
    /// </summary>
    private void DropPilotPlanOutThere()
    {
        if (_pilotJob is { IsCompleted: false } && Options.Pilot is { } host)
        {
            host.Pilot.GiveUp();
            _pilotRoute = null;
        }
    }

    private bool _pilotWaitNamed;

    private void ResetPilotCounters()
    {
        _pilotWaitNamed = false;
        PilotConfirmed = 0;
        PilotShortArrivals = 0;
        PilotPlans = 0;
        PilotDifferences = 0;
        PilotHandOvers = 0;
        PilotHandOverWhy = null;
        PilotFrames = 0;
        PilotGhostSteps = 0;
        PilotPlanMilliseconds = 0.0;
        if (EchoStats is { } stats)
        {
            _echoesHeldAtStart = stats.EchoesHeld;
            _echoesLateAtStart = stats.EchoesLate;
            _echoesUnmatchedAtStart = stats.EchoesUnmatched;
            stats.EchoStepsMax = 0;
        }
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
    private long _pilotStartStep;
    private bool _pilotOnTheRun;
    private int _pilotLead = PilotStandLeadSteps;
    private int _pilotStaleStarts;

    /// <summary>
    /// The lead of a plan made on the run, in physics steps (0.41 s on the steady step): she holds her keys that long, and the plan begins from the state she
    /// is in then. A plan that comes back later leaves the route to the other steerings.
    /// </summary>
    public const int PilotLeadSteps = 12;

    /// <summary>
    /// The first lead of a plan made standing, in physics steps (0.14 s on the steady step): she stands that long at least. A plan that comes back later is
    /// made again with a longer lead, to <see cref="PilotLeadMost"/>, and the runner keeps the longer lead for the rest of its run. Measured on the fresh
    /// character's run of 2026-11-24 (pilot_ms over pilot_plans of its 378 piloted <c>run ended</c> lines): a plan took 36 ms at the median, 77 ms at the third
    /// quartile and 220 ms at the 95th percentile, so four steps cover three plans in four.
    /// </summary>
    public const int PilotStandLeadSteps = 4;

    /// <summary>The longest lead of a plan made standing, in physics steps (3.3 s).</summary>
    public const int PilotLeadMost = 96;

    // Only retry a standing plan if a longer lead could cover the delay just observed.
    // A fixed maximum with unbounded retries stranded a walker outside Holtburg.
    internal static int? LongerStandingLead(int current, long elapsed) =>
        current >= PilotLeadMost || elapsed > PilotLeadMost ? null
            : Math.Min(Math.Max(current * 2, (int)elapsed + PilotStandLeadSteps), PilotLeadMost);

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
        if (host.Planning is { IsCompleted: false } other && !ReferenceEquals(other, _pilotJob))
        {
            // Another runner of this walker has its plan on the thinking thread, in this pilot's mirror: nothing of the pilot is touched. Standing, she stands on
            // until it is back; with a key held the step is the other steerings'.
            _pilotRoute = null;
            if (!_pilotWaitNamed)
            {
                _pilotWaitNamed = true;
                _log.Info(LogCategory, "the pilot is planning another walk on the thinking thread: this one waits for it", new LogField("name", Options.Name), new LogField("job", other.Name));
            }

            if (_forward || _turn != 0)
            {
                return false;
            }

            _lastProgressTime = _lastTime;
            return true;
        }

        if (_pilotJob is { } job)
        {
            if (!job.IsCompleted)
            {
                _lastProgressTime = _lastTime;
                return true; // the route's plan is on the thinking thread: the keys stay as they are (up, or held on the plan's lead) until it is back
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
            else
            {
                // The plan is joined at the step she has reached: its lead is the steps she took, the keys as they were, while it was made.
                var behind = host.Live.PhysicsSteps - _pilotStartStep;
                var held = _forward == _pilotForward && _turn == _pilotTurn && _runKey == _pilotRunKey;
                if (behind > pilot.LeadFrames)
                {
                    if (_pilotOnTheRun)
                    {
                        return PilotLeaves(route, position, string.Create(CultureInfo.InvariantCulture, $"the plan came back {behind} steps on, after its lead of {pilot.LeadFrames} (she ran on meanwhile)"));
                    }

                    if (LongerStandingLead(_pilotLead, behind) is not { } longer)
                    {
                        return PilotLeaves(route, position, string.Create(CultureInfo.InvariantCulture, $"the standing plan took {behind} steps, beyond the usable lead of {PilotLeadMost}"));
                    }

                    _pilotLead = longer;
                    _pilotRoute = null; // she stood longer than the lead: the plan is made again with a longer one
                    PilotNote(string.Create(CultureInfo.InvariantCulture, $"the plan came back {behind} steps on, after its lead: made again with a lead of {_pilotLead}"), position, default);
                }
                else if (!held || !PilotSame(position, behind == 0 ? _pilotStart : pilot.Frames[(int)behind - 1].After))
                {
                    if (_pilotOnTheRun || ++_pilotStaleStarts > PilotMaxDifferences)
                    {
                        return PilotLeaves(route, position, held ? "she is not where the plan's lead put her" : "the keys changed while the plan was made");
                    }

                    _pilotRoute = null; // something moved her while it was made: planned again
                }
                else
                {
                    _pilotIndex = (int)behind;
                    _pilotSerial = host.Live.PhysicsSteps - 1;
                    _pilotStaleStarts = 0;
                }
            }
        }

        if ((ReferenceEquals(route, _pilotGaveUpOn) && (!Options.PilotDoors || _pilotGaveUpDoor == _doorIndex)) || !_body.OnGround)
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

        if (planned && _pilotPlanDoor != 0 && _pilotIndex >= pilot.Frames.Count && pilot.End != PilotEnd.Planning && serial > _pilotSerial + 1)
        {
            planned = false; // the plan to a door's stop was played to its end and the door step took the wait: the walk beyond is a new plan
            _pilotRoute = null;
            _pilotPlanDoor = 0;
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

            var cutArc = PilotCut(route, next, out var doorStep);
            if (cutArc < 0)
            {
                return PilotLeaves(route, position, PilotDoorTooNearWhy);
            }

            if (doorStep >= 0 && (cutArc - _steerProgress <= PilotDoorStopMetres || PilotInDoorReach(position, _doorSteps[doorStep].Guid)))
            {
                if (_forward || _speed > PilotStandingSpeed)
                {
                    return false; // in the door's reach and still moving under another hand: the door step stops her
                }

                // She stands at the stop before a shut door: the door step Uses it from here, and the walk beyond it is planned once it is open.
                _pilotRoute = null;
                _pilotDoorStop = _doorSteps[doorStep].Guid;
                SetTurn(0);
                _lastProgressTime = _lastTime;
                return true;
            }

            var first = !ReferenceEquals(route, _pilotRoute) && _pilotRouteDifferences == 0;
            try
            {
                if (Options.Thinking is { } thinking)
                {
                    // The plan is made on the thinking thread. Standing, she stands on; with a key held (a route first met on the run, or a body knocked off
                    // its plan in mid-run) she holds her keys for the plan's lead, which the ghost runs first, here, in the step: a lead that meets
                    // something leaves the route to the other steerings, as does a plan not back before the lead is spent.
                    if (!_forward && _turn != 0)
                    {
                        SetTurn(0); // turning in place: the turn key goes up and the plan is made standing
                        _pilotTurn = 0;
                    }

                    _pilotOnTheRun = _forward;
                    if (_pilotOnTheRun && _pOutdoors && !Options.PilotDoors)
                    {
                        return PilotLeaves(route, position, "the route began on the run on the land (the other steerings turn onto it without a stop)");
                    }

                    if (!_pilotOnTheRun && _speed > PilotStandingSpeed)
                    {
                        // A recovery released the keys. Retire the old plan once
                        // instead of retrying it every frame while coasting.
                        _pilotRoute = null;
                        _lastProgressTime = _lastTime;
                        return true; // still coasting from the walk before, keys up: the plan begins once she stands
                    }

                    BeginPilot(host, route, next, position, _pilotOnTheRun ? Options.PilotRunLeadSteps : _pilotLead);
                    if (_pilotOnTheRun && (pilot.MetFrames > 0 || pilot.End != PilotEnd.Planning))
                    {
                        return PilotLeaves(route, position, "on the run, and the keys she holds meet something within the plan's lead");
                    }

                    var budget = _pilotOnTheRun ? Math.Max(1, Options.PilotRunLeadSteps - 2) : PilotLeadMost;
                    pilot.Deadline = Options.PilotLeadDeadline
                        ? Stopwatch.GetTimestamp() + (long)(budget * host.Live.Options.SteadyStepSeconds * Stopwatch.Frequency)
                        : 0;
                    host.Planning = _pilotJob = thinking.Queue(string.Create(CultureInfo.InvariantCulture, $"pilot {Options.Name}"), () => WholePlan(pilot), holdsDecisions: Options.PilotPlanHoldsDecisions);
                    _lastProgressTime = _lastTime;
                    return true;
                }

                BeginPilot(host, route, next, position, strict: first);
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
            if (_pilotPlanDoor != 0 && pilot.WalkedClean && PilotInDoorReach(position, _pilotPlanDoor))
            {
                // The plan brought her to rest before a shut door: the door step Uses it from here, and the walk beyond it is planned once it is open.
                _pilotDoorStop = _pilotPlanDoor;
                _pilotPlanDoor = 0;
                _pilotRoute = null;
                _lastProgressTime = _lastTime;
                return true;
            }

            if (pilot.End == PilotEnd.StoppedShort && _pilotWhole && Options.Stop && _goal is { IsObject: false } goal && PilotRestsBySpot(position, goal))
            {
                // The plan rests as near the spot as she can stand clean: the spot is nearer a wall than her body is wide. The run ends here. Left to the
                // other steerings, they pressed her into that wall for the last decimetres.
                _log.Info(
                    LogCategory,
                    "arrived where the pilot's plan rests, short of a spot that stands against a wall",
                    new LogField("name", Options.Name),
                    new LogField("short_m", NavMap.FromCellFrame(position).HorizontalDistance(goal.Point)),
                    new LogField("why", pilot.Why),
                    new LogField("at", position.ToString()));
                PilotShortArrivals++;
                _pilotRoute = null;
                End(NavRunState.Arrived, null, _lastTime);
                return true;
            }

            // A short stop ends at rest, within 1.5 m. A second running approach
            // here can hit the very wall the simulated coast stopped short of.
            // Let the ordinary walk-in finish the last metres of a point goal.
            if (pilot.End == PilotEnd.StoppedShort && _pilotWhole && Options.Stop && _goal is { IsObject: false })
            {
                _pGaveUpOn = route;
            }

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
        if (!pilot.WalkedClean && pilot.GhostSteps < PilotWholeBudget && pilot.BeginAgainLoose())
        {
            pilot.Extend(int.MaxValue, PilotWholeBudget - pilot.GhostSteps); // the plainer rules, as before the strict ones: what they piloted is still piloted
        }

        while (pilot.GhostSteps < PilotWholeBudget && pilot.RetryConfinedTurn())
        {
            pilot.Extend(int.MaxValue, PilotWholeBudget - pilot.GhostSteps);
        }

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
        _pilotGaveUpDoor = _doorIndex;
        _pilotPlanDoor = 0;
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
    private void BeginPilot(GhostPilotHost host, NavRoute route, int next, in CellFrame position, int lead = 0, bool strict = true)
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
        var cutArc = PilotCut(route, next, out var doorStep);
        _pilotPlanDoor = doorStep >= 0 ? _doorSteps[doorStep].Guid : 0;
        var objectStop = false;
        if (float.IsPositiveInfinity(cutArc) && PilotObjectStop(route, goal) is { } inReach)
        {
            (cutArc, objectStop) = (inReach, true);
        }

        var exact = doorStep >= 0 || objectStop; // the line ends at a stop she must rest at to the decimetre
        var cut = vertices.Count - 1;
        while (cut >= next && route.ArcLengthAt(cut) > cutArc)
        {
            cut--; // the last vertex before the line's end
        }

        var kept = next;
        if (cut >= next)
        {
            _pilotLine.Add(new Vector3(vertices[next].Global, PilotLineHeight(route, next)));
            for (var i = next + 1; i <= cut; i++)
            {
                if (_sKeep[i] || i == cut)
                {
                    PilotHeights(route, kept, i);
                    _pilotLine.Add(new Vector3(vertices[i].Global, PilotLineHeight(route, i)));
                    kept = i;
                }
            }
        }

        // A door's stop, or an object goal's, is the line's end to the decimetre: her rest there must be in reach. Another hand-over's point may be the vertex before it.
        if (!float.IsPositiveInfinity(cutArc) && (cut < next || cutArc - route.ArcLengthAt(cut) > (exact ? 0.05f : 0.5f)))
        {
            var handOver = route.PointAt(cutArc); // the hand-over's point before a door, on the leg it lies on
            _pilotLine.Add(new Vector3(handOver.Global, float.IsNaN(PilotLineHeight(route, Math.Max(cut, next))) ? float.NaN : handOver.Z));
        }

        // TODO(pilot-object-goals): a plan to a portal still meets it (its touch is wider than a rest in a seek's range), and without the pilot at doors the
        // stretch before a building's door is planned to the line's end only; the other steerings take the rest (the hand-over's line in the log says so).
        var whole = float.IsPositiveInfinity(cutArc) && !goal.IsObject;
        _pilotWhole = whole;
        var end = new Vector2(_pilotLine[^1].X, _pilotLine[^1].Y);
        if (!ReferenceEquals(route, _pilotRoute))
        {
            _pilotRouteDifferences = 0;
        }

        host.Pilot.Begin(new PilotRequest
        {
            Line = _pilotLine.ToArray(),
            Arrive = whole ? goal.Point.Global : end,
            ArriveRadius = whole ? (Options.Stop ? goal.StopTolerance : goal.PassTolerance) : exact ? PilotDoorStopMetres : PilotLineEndMetres,
            ArriveHeight = whole ? (goal.CellId is { } indoor && !LandDefs.IsOutdoorCell(indoor) ? goal.Point.Z : float.NaN) : _pilotLine[^1].Z,
            Rest = whole ? goal.Point.Global : end,
            Stops = (whole && Options.Stop) || doorStep >= 0 || (objectStop && Options.Stop),
            AllowShortStop = whole && Options.Stop,
            FrameSeconds = host.FrameSeconds(Options.FrameSeconds),
            SteadyStep = host.Live.Options.SteadyStepSeconds > 0.0,
            Band = _pOutdoors ? CrossTrackMetres : PredictBandMetres,
            Forward = _forward,
            Turn = _turn,
            RunKey = _runKey,
            RunKeyToRun = !_move.RunByDefault,
            LeadSteps = lead,
            OpenDoors = PilotOpenDoors(),
            Strict = strict,
        });
        _pilotRoute = route;
        _pilotIndex = 0;
        _pilotStepsCounted = 0;
        _pilotStart = position;
        _pilotStartStep = host.Live.PhysicsSteps;
        (_pilotForward, _pilotTurn, _pilotRunKey) = (_forward, _turn, _runKey);
        PilotPlans++;
        PilotPlanMilliseconds += Stopwatch.GetElapsedTime(watch).TotalMilliseconds;
    }

    private readonly List<NavDoor> _pilotDoors = [];

    /// <summary>The doors the feed reads open now (the game thread's read, before the plan goes to its thread), or null with none.</summary>
    private HashSet<uint>? PilotOpenDoors()
    {
        if (Doors is not { } feed || !Options.PilotDoors)
        {
            return null;
        }

        feed.Fill(_pilotDoors);
        HashSet<uint>? open = null;
        foreach (var door in _pilotDoors)
        {
            if (door.Open)
            {
                (open ??= []).Add(door.Guid);
            }
        }

        return open;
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
        _pilotLine.Add(new Vector3(vertices[at].Global, PilotLineHeight(route, at)));
        PilotHeights(route, at, last);
    }

    /// <summary>
    /// The height the pilot's line carries at a vertex of the route: the floor's, for a vertex in a room, in a doorway or on a floor over the land
    /// (<see cref="PilotOverTheLand"/>); none (NaN) for one on the land (<see cref="PilotRequest.Line"/>).
    /// </summary>
    private float PilotLineHeight(NavRoute route, int i)
    {
        var waypoints = _path!.Waypoints;
        var vertex = route.Vertices[i];
        return i < waypoints.Count && !waypoints[i].Indoor && !waypoints[i].Doorway && !PilotOverTheLand(vertex) ? float.NaN : vertex.Z;
    }

    /// <summary>
    /// True for an outdoor vertex that stands on a floor over the land: a raised door's stairs or its deck (<see cref="LaneStairs"/>), more than
    /// <see cref="ArrivalHeightMetres"/> over the tile's ground under it. Seen from above, the ground beside or under such a floor is on the line too, so there
    /// the line keeps its height. Nearer the ground than that, a body on the ground is at the line's height by the same measure, and the height tells nothing.
    /// </summary>
    private bool PilotOverTheLand(in NavPoint vertex)
    {
        if (_paths.Map is not { } map || !map.TryGetTile(vertex.LandblockId, out var tile))
        {
            return false;
        }

        var (x, y) = NavTile.NodeAt(new Vector2(vertex.Local.X, vertex.Local.Y));
        return vertex.Z - tile.Z[NavTile.Index(x, y)] > ArrivalHeightMetres;
    }

    /// <summary>
    /// Where the pilot's line ends on a route to an object goal: the first point of the route's last stretch from which the object is within the goal's range less
    /// <see cref="PilotDoorStopMetres"/>, so her rest there is in range and the run's own arrival ends the walk (<see cref="ObjectInReach"/>). The route itself ends at
    /// the object, and a plan to its end walks into the body it is going to. Null when the goal is no object, the route does not end in its range, or she is
    /// already at that point.
    /// </summary>
    private float? PilotObjectStop(NavRoute route, NavGoal goal)
    {
        if (goal.Guid is not { } guid)
        {
            return null;
        }

        var place = BodyFeed is { } feed && feed.TryPlace(guid, out var live) ? NavMap.FromCellFrame(live).Global : goal.Point.Global;
        var reach = goal.Range - PilotDoorStopMetres;
        var stop = route.ArcLength;
        if (reach <= 0f || Vector2.Distance(route.PointAt(stop).Global, place) > reach)
        {
            return null;
        }

        while (stop - 0.1f > _steerProgress && Vector2.Distance(route.PointAt(stop - 0.1f).Global, place) <= reach)
        {
            stop -= 0.1f;
        }

        return stop - _steerProgress > PilotDoorStopMetres ? stop : null;
    }

    /// <summary>How far a dropped vertex's height may be off the slope between its kept neighbours before the pilot's line keeps it, in metres.</summary>
    public const float PilotHeightMetres = 0.5f;

    /// <summary>
    /// How far along the route the pilot plans: to its end (positive infinity), or outdoors to the last vertex <see cref="PredictDoorHandOverMetres"/> before a building's door
    /// or a door the route crosses on plain land (<see cref="BareCrossing"/>): the ordinary steering's doorway rules take the approach and the doorway. Negative when even the
    /// next vertex lies within that distance of the door: there is nothing for the pilot to take.
    ///
    /// <para>With <see cref="NavRunnerOptions.PilotDoors"/> the doorways are the pilot's too, indoors and out: the line ends only at the stop before the next door that
    /// is shut (<see cref="DoorStep.StopArc"/>; <paramref name="doorStep"/> is its index, else -1), where the plan brings her to rest and the door step Uses the door
    /// (<see cref="StepDoors"/>). A door that stands open is run through.</para>
    /// </summary>
    private float PilotCut(NavRoute route, int next, out int doorStep)
    {
        doorStep = -1;
        var last = route.Vertices.Count - 1;
        if (Options.PilotDoors)
        {
            if (Doors is not { } feed)
            {
                return float.PositiveInfinity;
            }

            for (var i = _doorIndex; i < _doorSteps.Count; i++)
            {
                var step = _doorSteps[i];
                if (_steerProgress <= step.CrossArc + DoorClearMetres && feed.TryGet(step.Guid, out var door) && !door.Open)
                {
                    // The first point of the route from which the door is in reach, however the route bends between it and the doorway: she must stop for
                    // the door once, and a stop there saves the turn in place a bend before the doorway would cost. A door whose reach is shorter than the
                    // stand-off is stopped at nearer, as near as the route comes before the doorway's own clearance.
                    doorStep = i;
                    var at = NavMap.FromCellFrame(door.At).Global;
                    var reach = PilotDoorReach(door) - PilotDoorStopMetres;
                    var stop = MathF.Max(step.StopArc, 0f);
                    while (stop - 0.1f > _steerProgress && Vector2.Distance(route.PointAt(stop - 0.1f).Global, at) <= reach)
                    {
                        stop -= 0.1f;
                    }

                    while (stop + 0.1f < step.CrossArc - DoorClearMetres && Vector2.Distance(route.PointAt(stop).Global, at) > reach)
                    {
                        stop += 0.1f;
                    }

                    return stop;
                }
            }

            return float.PositiveInfinity;
        }

        if (!_pOutdoors)
        {
            return float.PositiveInfinity;
        }

        var doorArc = BareCrossingAhead(route, _steerProgress);
        for (var i = next; i <= last && route.ArcLengthAt(i) < doorArc; i++)
        {
            if (i < _sDoor.Length && _sDoor[i])
            {
                doorArc = route.ArcLengthAt(i);
                break;
            }
        }

        if (float.IsPositiveInfinity(doorArc))
        {
            return float.PositiveInfinity;
        }

        var cut = last;
        while (cut > next && doorArc - route.ArcLengthAt(cut) < PredictDoorHandOverMetres)
        {
            cut--;
        }

        return doorArc - route.ArcLengthAt(cut) < PredictDoorHandOverMetres ? -1f : route.ArcLengthAt(cut);
    }

    /// <summary>How near the stop before a shut door a plan must bring her to rest, in metres (<see cref="DoorStep.StopArc"/>).</summary>
    public const float PilotDoorStopMetres = 0.3f;

    /// <summary>
    /// How far from a door's own place her centre may stand for the server to take her Use at once, in metres: the door's use radius
    /// (<see cref="NavDoor.UseRadius"/>, else <see cref="NavRunnerOptions.DoorUseReachMetres"/>) and her own body's radius. ACE measures between the two bodies'
    /// cylinders (<c>WorldObject_Use.cs</c> IsWithinUseRadiusOf: the distance between the centres less both radii), so this is inside its rule by the door's
    /// radius. A Use from further off is not refused: the server walks her to the door first (<c>Player_Move.cs</c> CreateMoveToChain), as it did for every
    /// door before the pilot had them.
    /// </summary>
    private float PilotDoorReach(in NavDoor door) => (door.UseRadius ?? Options.DoorUseReachMetres) + (Options.Pilot?.Live.Player.Radius ?? 0f);

    /// <summary>
    /// Whether she stands where the server takes a Use of the shut door <paramref name="guid"/> at once: within <see cref="PilotDoorReach"/> of the door's place,
    /// on the storey of the doorway (the route's height where it crosses it: a door's own origin may lie off its floor).
    /// </summary>
    private bool PilotInDoorReach(in CellFrame position, uint guid)
    {
        if (Doors is not { } feed || !feed.TryGet(guid, out var door) || _route is not { } route)
        {
            return false;
        }

        var here = NavMap.FromCellFrame(position);
        if (Vector2.Distance(here.Global, NavMap.FromCellFrame(door.At).Global) > PilotDoorReach(door))
        {
            return false;
        }

        foreach (var step in _doorSteps)
        {
            if (step.Guid == guid)
            {
                return MathF.Abs(here.Z - route.PointAt(step.CrossArc).Z) <= ArrivalHeightMetres;
            }
        }

        return false;
    }

    /// <summary>Whether the pilot is making or playing a plan that ends at its own stop before the shut door <paramref name="guid"/>: the door step waits for it.</summary>
    private bool PilotHeadsFor(uint guid) => _pilotPlanDoor == guid && _pilotRoute is not null && ReferenceEquals(_pilotRoute, _route);

    private uint _pilotPlanDoor;
    private uint _pilotDoorStop;
    private int _pilotGaveUpDoor = -1;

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
