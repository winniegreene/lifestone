using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>One physics step of a pilot's plan: the keys held for it (set after the step before it), and where the body is after it.</summary>
/// <param name="Forward">Forward held.</param>
/// <param name="Turn">The turn key held: -1 left, 1 right, 0 none.</param>
/// <param name="RunKey">The run key down.</param>
/// <param name="After">The body's position after the step, as the ghost ran it.</param>
/// <param name="Stepped">Always true: a plan holds physics steps only (the host's frames between two steps move nothing).</param>
/// <param name="Met">Whether the step met a wall, an object or an edge.</param>
public readonly record struct PilotFrame(bool Forward, sbyte Turn, bool RunKey, CellFrame After, bool Stepped, bool Met = false);

/// <summary>Where a pilot's plan stands.</summary>
public enum PilotEnd : byte
{
    /// <summary>More frames can be planned.</summary>
    Planning,

    /// <summary>The ghost reached the goal: a stopping run's steps end with the body at rest inside the arrival radius, another's run into it.</summary>
    Arrived,

    /// <summary>No clean plan from where the frames end: the rest is the ordinary steering's.</summary>
    Declined,

    /// <summary>
    /// The frames end with the body at rest within <see cref="GhostPilot.ShortOfSpotMetres"/> of the spot, and no step from there reaches it without meeting
    /// something (a spot that stands against a wall): the plan is good to there, and the last step is the ordinary steering's.
    /// </summary>
    StoppedShort,
}

/// <summary>What a pilot plans for: the steering line ahead of the body, the goal and the host's frame.</summary>
public sealed record PilotRequest
{
    /// <summary>
    /// The steering line from the first vertex ahead of the body to the route's end: global metres east and north, and the floor's height (the body's own frame
    /// of heights). A vertex on the land carries NaN for its height: the ground between two of them is not the straight slope between their heights (a hill's
    /// flank was 1.5 m and more off it, and a body on the line read as far from it). A vertex on a floor over the land (a raised door's stairs, its deck)
    /// carries that floor's height: the ground beside and under it is the same place seen from above.
    /// </summary>
    public required IReadOnlyList<Vector3> Line { get; init; }

    /// <summary>The centre the runner measures arrival from.</summary>
    public required Vector2 Arrive { get; init; }

    /// <summary>The distance from <see cref="Arrive"/> within which the run has arrived.</summary>
    public required float ArriveRadius { get; init; }

    /// <summary>
    /// The floor's height at <see cref="Arrive"/> when arrival asks for it too, within <see cref="NavRunner.ArrivalHeightMetres"/>: an indoor goal's, or the
    /// height the line's end carries when the line ends before the goal. Else NaN.
    /// </summary>
    public float ArriveHeight { get; init; } = float.NaN;

    /// <summary>Where the body should come to rest (a stopping run).</summary>
    public required Vector2 Rest { get; init; }

    /// <summary>The run stops at its goal: the plan ends with the body at rest inside the arrival radius, as near <see cref="Rest"/> as a coast brings it, and the runner ends the run after the plan's last step. False runs into the arrival radius and ends there.</summary>
    public required bool Stops { get; init; }

    /// <summary>Only a complete point goal can use the runner's short stop. Door and object approaches must reach their own radius.</summary>
    public bool AllowShortStop { get; init; }

    /// <summary>
    /// How many physics steps the plan begins with that only hold the keys she holds (<see cref="Forward"/>, <see cref="Turn"/>, <see cref="RunKey"/>): the steps
    /// she takes while the plan is made on another thread. The runner joins the plan at the step she has reached when it comes back.
    /// </summary>
    public int LeadSteps { get; init; }

    /// <summary>The host's frame, in seconds: the ghost is ticked at these steps of time (with <see cref="SteadyStep"/>, the steady physics step).</summary>
    public required double FrameSeconds { get; init; }

    /// <summary>The live controller steps physics on a steady step (<see cref="MovementOptions.SteadyStepSeconds"/>): every tick of the ghost is a physics step of <see cref="FrameSeconds"/>.</summary>
    public bool SteadyStep { get; init; }

    /// <summary>How far off the line a straight run may be, in metres: past it a turn is due.</summary>
    public float Band { get; init; } = NavRunner.PredictBandMetres;

    /// <summary>
    /// The plan is made by the strict rules of a turn in place (the stop with the most room, a run she can stop, the wide search): for a whole plan, which
    /// is made again by the plainer rules when it does not end clean (<see cref="GhostPilot.BeginAgainLoose"/>). False: the plainer rules from the start (a plan
    /// played while it is still being made).
    /// </summary>
    public bool Strict { get; init; } = true;

    /// <summary>The doors that stood open as the plan was asked for, by guid: their leaves are passed through, not met (null: none).</summary>
    public IReadOnlySet<uint>? OpenDoors { get; init; }

    /// <summary>Forward held as the plan begins (the runner's own word: a key it has sent may not have reached the live controller yet).</summary>
    public bool Forward { get; init; }

    /// <summary>The turn key held as the plan begins.</summary>
    public int Turn { get; init; }

    /// <summary>The run key down as the plan begins.</summary>
    public bool RunKey { get; init; }

    /// <summary>The run key's state that runs: down, unless the character runs by default. The plan sets it with the first key it presses.</summary>
    public bool RunKeyToRun { get; init; } = true;
}

/// <summary>
/// The ghost pilot: it plans a walk's keys by running them on the ghost of her body (docs/wayfinding.md, "The ghost pilot").
/// Every candidate is her real body's own motion through the real collision, so the plan it keeps is the walk she will make:
/// straight runs, each turn pressed on the update and held for the updates after which the ghost's run stayed on the line the
/// longest, forward let go where the ghost's coast ends on the goal. A plan is a list of physics steps, each with the keys and
/// the place the body is after it; the runner presses the keys and checks the place. Not retail: Lifestone's own.
/// </summary>
/// <remarks>
/// <para><b>Use.</b> Copy the live body into <see cref="Trunk"/>, <see cref="Begin"/>, then <see cref="Extend"/> as frames are
/// needed; <see cref="Frames"/> grows until <see cref="End"/> says the goal is reached or no clean plan goes on. One thread at a
/// time; the ghosts step in their own world (<see cref="Lifestone.Data.Physics.World.GhostWorld"/>).</para>
/// <para><b>Clean.</b> A plan's frames never meet a wall, an object or an edge, and never leave the ground for more than an
/// update (a stair's lip): <see cref="PhysicsObj.LastTransitionObstacle"/> of every physics step it keeps says nothing was met.
/// The one exception is a turn in place, which may stand against what the body already touches.</para>
/// <para><b>The rule.</b> A straight run is good while it keeps within <see cref="PilotRequest.Band"/> of the line (near a bend
/// of the line within <see cref="OffLineMetres"/>: a run's turn cuts the corner) and meets nothing. Of running on and every turn
/// that may begin in the next <see cref="DecideSeconds"/>, the pilot keeps the one whose run, on the ghost, gets furthest along
/// the line while it is good; a turn must get <see cref="TurnGainMetres"/> further than running on.</para>
/// </remarks>
public sealed class GhostPilot
{
    /// <summary>How far ahead a candidate's run is followed, in seconds.</summary>
    public const double HorizonSeconds = 3.0;

    /// <summary>How far ahead a turn may begin and still be decided now, in seconds; a later one is decided when the body is nearer.</summary>
    public const double DecideSeconds = 1.2;

    /// <summary>A turn that begins later than this is not pressed yet: the straight run before it is kept and the turn decided again from nearer, in seconds.</summary>
    public const double CommitSeconds = 0.4;

    /// <summary>How far off the line a run may be near a bend of the line, in metres.</summary>
    public const float OffLineMetres = 1.5f;

    /// <summary>How much further along the line a turn's run must get than running on, in metres (a press and a release are not spent for less).</summary>
    public const float TurnGainMetres = 1.0f;

    /// <summary>How far along the line ahead a turn looks for the bearing it may turn to, in metres (a short jog's leg is turned through to the leg after it).</summary>
    public const float UsefulTurnMetres = 4f;

    /// <summary>The least bend of the line, in degrees, that a run's turn cuts (the wide band round it).</summary>
    public const double BendDegrees = 15.0;

    /// <summary>A standing body more than this off its aim turns in place before it runs, in degrees.</summary>
    public const double StandTurnDegrees = 20.0;

    /// <summary>How far short of what stands in its way a stop before a turn in place comes to rest, in metres (room to turn and to start the run).</summary>
    public const float StopShortMetres = 1.0f;

    /// <summary>A turn whose run meets something sooner than this after it is kept only if a stop from the turn's end, run on the ghost, meets nothing, in seconds.</summary>
    public const double StopRoomSeconds = 1.0;

    /// <summary>A running body whose heading is more than this off the line ahead stops and turns in place, in degrees.</summary>
    public const double FacingAwayDegrees = 75.0;

    /// <summary>The speed below which the body is standing, in metres a second.</summary>
    public const float StandingSpeed = 0.5f;

    /// <summary>What reaching the goal is worth over any run that does not, in metres.</summary>
    private const float GoalBonusMetres = 5f;

    /// <summary>A plan that cannot go on clean with the body at rest this near the spot ends <see cref="PilotEnd.StoppedShort"/>, in metres.</summary>
    public const float ShortOfSpotMetres = 1.5f;

    /// <summary>The longest walk in, in updates.</summary>
    private const int WalkInUpdates = 80;

    /// <summary>A body standing within this of the spot walks in: a run from rest, however short, carries her further than the arrival radius is wide. In metres.</summary>
    public const float WalkInNearMetres = 1.5f;

    /// <summary>After a stop short of the spot, a body standing within this of it walks in, in metres.</summary>
    public const float WalkInMetres = 3f;

    /// <summary>How far off the bearing to the spot a walk in may begin, in degrees.</summary>
    public const double WalkInAimDegrees = 6.0;

    private const int MaxFramesPerUpdate = 8;
    private const int TopCandidates = 24;

    private readonly Func<GhostBody> _make;
    private readonly List<GhostBody> _snaps = [];
    private readonly GhostBody _work;
    private readonly GhostBody _check;
    private readonly GhostBody _keep;
    private readonly GhostBody _spare;
    private readonly GhostBody _stand;
    private readonly GhostBody _origin;
    private bool _strict = true;
    private readonly GhostBody _walker;
    private readonly List<PilotFrame> _walkFrames = [];
    private readonly List<PilotFrame> _frames = [];
    private readonly List<PilotFrame> _probeFrames = [];
    private readonly List<PilotFrame> _scratchFrames = [];
    private readonly List<Update> _probe = [];
    private readonly Candidate[] _top = new Candidate[TopCandidates];
    private Vector2[] _a = [];
    private Vector2[] _d = [];
    private float[] _l = [];
    private float[] _s = [];
    private double[] _b = [];
    private float[] _z0 = [];
    private float[] _z1 = [];
    private float[] _zone = [];
    private int _segments;
    private PilotRequest? _request;
    private bool _forward;
    private int _turn;
    private int _segment;
    private double _update;
    private double _turnPerUpdate;
    private float _topSpeed;
    private float _startZone;
    private int _standTurns;
    private int _stalls;
    private int _ticks;
    private int _shortStops;
    private bool _walking;
    private Vector3? _walkCorner;
    private float _walkArc;
    private float _brakeAt;
    private int _pass;
    private float _stallArc;

    /// <summary>A pilot whose ghosts come from <paramref name="make"/> (all in one world).</summary>
    public GhostPilot(Func<GhostBody> make)
    {
        ArgumentNullException.ThrowIfNull(make);
        _make = make;
        Trunk = make();
        _work = make();
        _check = make();
        _keep = make();
        _spare = make();
        _stand = make();
        _origin = make();
        _walker = make();
    }

    /// <summary>The ghost the plan grows from: the live body's copy at <see cref="Begin"/>, then the body at the end of <see cref="Frames"/>.</summary>
    public GhostBody Trunk { get; }

    /// <summary>The plan so far, a physics step each.</summary>
    public IReadOnlyList<PilotFrame> Frames => _frames;

    /// <summary>Where the plan stands.</summary>
    public PilotEnd End { get; private set; }

    /// <summary>Why the plan ended <see cref="PilotEnd.Declined"/>, or what ended it <see cref="PilotEnd.Arrived"/>.</summary>
    public string Why { get; private set; } = string.Empty;

    /// <summary>The physics steps the plan's ghosts have run (its cost).</summary>
    public long GhostSteps { get; private set; }

    /// <summary>Frames of the plan whose physics step met a wall, an object or an edge (a clean plan has none).</summary>
    public int MetFrames { get; private set; }

    /// <summary>Whether the coast after the runner's arrival, run on the ghost, met nothing (set when the plan ends <see cref="PilotEnd.Arrived"/>).</summary>
    public bool ArrivalClean { get; private set; }

    /// <summary>The plan reached its goal and neither a frame of it nor the coast after its arrival met anything: the ghost walked the route clean.</summary>
    public bool WalkedClean => MetFrames == 0 && ((End == PilotEnd.Arrived && ArrivalClean) || End == PilotEnd.StoppedShort);

    /// <summary>Whether the plan is a stopping run's: it ends with the body at rest inside the arrival radius, and the runner ends the run after its last step.</summary>
    public bool StopsAtRest => _request?.Stops == true;

    /// <summary>The turns on the run the plan presses.</summary>
    public int Turns { get; private set; }

    /// <summary>The walks in the plan ends with (0 or 1): the last metres at a walk, to rest on the spot.</summary>
    public int WalkIns { get; private set; }

    /// <summary>The turns in place the plan makes (forward let go for them).</summary>
    public int StandTurns => _standTurns;

    /// <summary>A trace of each decision, for the pilot's own tests and the bench's trace (null: none).</summary>
    public Action<string>? Trace { get; set; }

    /// <summary>Begins a plan from <see cref="Trunk"/>'s state (copy the live body into it first).</summary>
    public void Begin(PilotRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _givenUp = false;
        _origin.CopyFrom(Trunk);
        _strict = request.Strict;
        _walkCorner = null;
        _brakeAt = 0f;
        Loose = false;
        GhostSteps = 0;
        Start(request);
    }

    /// <summary>
    /// The plan made again from where <see cref="Begin"/> found the body, by the rules before the strict ones (<see cref="PilotRequest.Strict"/>): for a whole
    /// plan that did not end clean, before any of its frames is played. A walk the plainer rules pilot is then never lost to the stricter ones.
    /// </summary>
    public bool BeginAgainLoose()
    {
        if (_request is not { } request || !_strict)
        {
            return false;
        }

        Trace?.Invoke("  the strict plan did not end clean (" + End + (Why.Length > 0 ? ": " + Why : string.Empty) + "): planned again by the plainer rules");
        Trunk.CopyFrom(_origin);
        _strict = false;
        Loose = true;
        Start(request);
        return true;
    }

    /// <summary>The plan is the second one, made by the plainer rules after the strict plan did not end clean (<see cref="BeginAgainLoose"/>).</summary>
    public bool Loose { get; private set; }

    // After a failed run try following the bend more closely at full speed.
    // Only if that also fails, try braking for that same bend.
    internal bool RetryConfinedTurn()
    {
        if (_request is not { } request || _brakeAt > 0 || _givenUp || WalkedClean
            || (Deadline != 0 && Stopwatch.GetTimestamp() >= Deadline))
        {
            return false;
        }

        if (!_walkCorner.HasValue)
        {
            if (End != PilotEnd.Declined || LandDefs.IsOutdoorCell(Trunk.Position.CellId))
            {
                return false;
            }

            var at = new Vector3(GlobalOf(Trunk.Position), Trunk.Position.Origin.Z);
            _walkCorner = ConfinedTurn(request.Line, at);
            if (!_walkCorner.HasValue)
            {
                return false;
            }
        }
        else
        {
            _brakeAt = CornerBrakeDistance(_topSpeed, _update);
        }

        Trunk.CopyFrom(_origin);
        _strict = true;
        Loose = false;
        Start(request);
        return true;
    }

    internal static Vector3? ConfinedTurn(IReadOnlyList<Vector3> line, Vector3 at)
    {
        var closest = NavRunner.LeadMinMetres * NavRunner.LeadMinMetres;
        Vector3? result = null;
        for (var i = 1; i + 1 < line.Count; i++)
        {
            var distance = Vector3.DistanceSquared(line[i], at);
            if (!(distance <= closest))
            {
                continue;
            }

            var a = line[i] - line[i - 1];
            var b = line[i + 1] - line[i];
            var incoming = new Vector2(a.X, a.Y);
            var outgoing = new Vector2(b.X, b.Y);
            var first = incoming.Length();
            var second = outgoing.Length();
            // Ignore duplicate points, open bends and long approaches on both sides.
            if (MathF.Min(first, second) is < 0.05f or > NavRunner.LeadMinMetres
                || Vector2.Dot(incoming, outgoing) > MathF.Cos(MathF.PI / 4) * first * second)
            {
                continue;
            }

            closest = distance;
            result = line[i];
        }

        return result;
    }

    // Leave one physics update for the key change and one coast for deceleration.
    internal static float CornerBrakeDistance(float speed, double update) =>
        Math.Clamp(speed * (NavRunner.CornerBrakeSeconds + (float)update), NavRunner.DoorwayPassMetres, NavRunner.LeadMinMetres);

    internal static bool WalkAtCorner(Vector3 turn, Vector3 at, float brakeAt, bool walking)
    {
        var reach = walking ? brakeAt + NavRunner.DoorwayPassMetres : brakeAt;
        return Vector3.DistanceSquared(turn, at) <= reach * reach;
    }

    private void Start(PilotRequest request)
    {
        _request = request;
        _frames.Clear();
        End = request.Line.Count == 0 ? PilotEnd.Declined : PilotEnd.Planning;
        Why = request.Line.Count == 0 ? "no line" : string.Empty;
        MetFrames = 0;
        ArrivalClean = false;
        Turns = 0;
        _standTurns = 0;
        _stalls = 0;
        _shortStops = 0;
        _walking = false;
        WalkIns = 0;
        WideTurns = 0;
        OpeningCoastMet = 0;
        _stallArc = float.NegativeInfinity;
        HoldAsSent(request);
        _forward = request.Forward;
        _turn = request.Turn;

        // The host's physics update, measured on a fork: so many frames each (the 30 Hz gate against the host's frame).
        _work.CopyFrom(Trunk);
        var (f, t) = (_forward, _turn);
        for (var i = 0; i < 2; i++)
        {
            AdvanceUpdate(_work, ref f, ref t, f, t, null, allowContact: true);
        }

        _update = Math.Max(1, _ticks) * request.FrameSeconds;
        _turnPerUpdate = NavRunner.PredictTurnDegreesPerSecond * _update;
        _topSpeed = MathF.Max(Trunk.Controller.Motion.GetMaxSpeed(), 1f);
        BuildLine(GlobalOf(Trunk.Position), HeightOf(Trunk), request.Line);
        _segment = 0;
        _startZone = 3f; // a plan may begin off its line and off its bearing: its first metres are a bend's

        // The lead: the keys she holds, held on. Nothing is decided in it, and the run key is left as it is.
        LeadFrames = 0;
        for (var i = 0; i < request.LeadSteps && End == PilotEnd.Planning; i++)
        {
            _scratchFrames.Clear();
            _work.CopyFrom(Trunk);
            TickUpdate(_work, _forward, _turn, _scratchFrames);
            Commit(_work, _scratchFrames, 0, _scratchFrames.Count);
            LeadFrames = _frames.Count;
        }
    }

    /// <summary>The frames of the plan's lead (<see cref="PilotRequest.LeadSteps"/>): the runner may join the plan at any of them, or at the first after them.</summary>
    public int LeadFrames { get; private set; }

    /// <summary>
    /// A time (<see cref="Stopwatch.GetTimestamp"/>) after which <see cref="Extend"/> gives the plan up, or 0 for none: a plan made while she runs on her
    /// lead is of no use once the lead is spent.
    /// </summary>
    public long Deadline { get; set; }

    /// <summary>
    /// The plan being made is of no use any more (the walk it was for was paused or cancelled): <see cref="Extend"/> ends it Declined at its next decision.
    /// Any thread; the next <see cref="Begin"/> clears it.
    /// </summary>
    public void GiveUp() => _givenUp = true;

    private volatile bool _givenUp;

    /// <summary>
    /// Plans on until <see cref="Frames"/> holds <paramref name="frames"/> frames, the plan ends, or <paramref name="maxGhostSteps"/> more
    /// physics steps have been spent.
    /// </summary>
    /// <returns>True while the plan can go on.</returns>
    public bool Extend(int frames, long maxGhostSteps = long.MaxValue)
    {
        if (_request is null)
        {
            throw new InvalidOperationException("Begin a plan before extending it");
        }

        var budget = maxGhostSteps == long.MaxValue ? long.MaxValue : GhostSteps + maxGhostSteps;
        var guard = 0;
        while (End == PilotEnd.Planning && _frames.Count < frames && GhostSteps < budget)
        {
            if (++guard > 10_000)
            {
                Decline("the plan did not end (10,000 decisions)");
                break;
            }

            if (Deadline != 0 && Stopwatch.GetTimestamp() > Deadline)
            {
                End = PilotEnd.Declined;
                Why = "the plan was not made within its lead";
                break;
            }

            if (_givenUp)
            {
                End = PilotEnd.Declined;
                Why = "the walk it was made for was paused or cancelled";
                break;
            }

            Decide();
        }

        return End == PilotEnd.Planning;
    }

    /// <summary>
    /// The trunk's keys made what the runner has sent: a host that hands the keys to the controller at its frame's end has not done so when the body is copied, so the
    /// copy holds the keys of the frame before. Back and the sidesteps up, the run key, forward and the turn keys, in the runner's order.
    /// </summary>
    private void HoldAsSent(PilotRequest request)
    {
        var controller = Trunk.Controller;
        if (controller.IsHeld(MotionCommands.WalkBackwards) == true)
        {
            Trunk.Press(MotionCommands.WalkBackwards, false);
        }

        foreach (var side in (ReadOnlySpan<uint>)[MotionCommands.SideStepRight, MotionCommands.SideStepLeft])
        {
            if (controller.IsHeld(side) == true)
            {
                Trunk.Press(side, false);
            }
        }

        if (controller.HoldRun != request.RunKey)
        {
            Trunk.SetHoldRun(request.RunKey);
        }

        if ((controller.IsHeld(MotionCommands.WalkForward) == true) != request.Forward)
        {
            Trunk.Press(MotionCommands.WalkForward, request.Forward);
        }

        foreach (var (command, side) in (ReadOnlySpan<(uint, int)>)[(MotionCommands.TurnRight, 1), (MotionCommands.TurnLeft, -1)])
        {
            if ((controller.IsHeld(command) == true) != (request.Turn == side))
            {
                Trunk.Press(command, request.Turn == side);
            }
        }
    }

    /// <summary>One decision: the straight run ahead probed, the turn (or none) whose run gets furthest kept, its frames added.</summary>
    private void Decide()
    {
        var request = _request!;
        var here = GlobalOf(Trunk.Position);
        var speed = SpeedOf(Trunk);
        if (Arrived(Trunk))
        {
            if (request.Stops && (_forward || _turn != 0 || speed >= StandingSpeed))
            {
                RestHere();
                return;
            }

            Arrive("already within the arrival radius");
            return;
        }

        if (!_forward && _turn == 0)
        {
            StandAndTurn(coast: speed >= StandingSpeed); // the keys are up (a start, or a body still coasting from its last run): it turns to its line in place, then runs
            return;
        }

        if (_forward && _turn == 0 && Math.Abs(OffAim(here)) > FacingAwayDegrees)
        {
            StandAndTurn(coast: true); // running away from its line (a plan begun mid-run on another line): a turn on the run would swing wide of it
            return;
        }

        if (!_forward || _turn != 0)
        {
            // A turn just made (its key goes up), or a plan begun with other keys: the straight run's keys, for one update.
            _probeFrames.Clear();
            _work.CopyFrom(Trunk);
            var (f, t) = (_forward, _turn);
            AdvanceUpdate(_work, ref f, ref t, true, 0, _probeFrames, allowContact: true);
            (_forward, _turn) = (f, t);
            Commit(_work, _probeFrames, 0, _probeFrames.Count);
            return;
        }

        var horizon = Math.Clamp((int)Math.Ceiling(HorizonSeconds / _update), 12, 160);
        var window = Math.Clamp((int)Math.Round(DecideSeconds / _update), 4, horizon);
        var arrival = Probe(horizon, window, out var clean, out var good);
        if (arrival > window)
        {
            arrival = -1; // past the states kept: it is met again from nearer
        }

        var startArc = _probe[0].Arc;
        var passes = arrival < 0 && _pass >= 0 && _pass <= window;
        var straight = arrival >= 0 ? GoalReach() - ProbePass(arrival) : MathF.Min(_probe[good].Arc, MissReach);
        var count = Candidates(Math.Min(Math.Min(clean, window), good + 1), horizon); // a turn begins while the straight run before it is still good
        if (Trace is not null)
        {
            Trace(FormattableString.Invariant($"decide at ({here.X:F2},{here.Y:F2}) hd={HeadingOf(Trunk):F1} v={speed:F2} seg={_segment}/{_segments} arc={startArc:F1} clean={clean} good={good}/{horizon} arrival={arrival} straight=+{straight - startArc:F1} leash={(Trunk.Physics.Positions?.Constraint is { IsConstrained: true } leash ? leash.Offset : -1f):F1}")
                + (count > 0 ? FormattableString.Invariant($" candidates={count} best k={_top[0].K} s={_top[0].Side} n={_top[0].N} line=+{_top[0].Reach - startArc:F1}") : " candidates=0"));
        }

        // The candidates run on the ghost, furthest line first. A run gets no further than its line (the ghost may meet what the line cannot see), so the search
        // ends at the first line that cannot beat the best run found.
        var blocked = arrival < 0 && clean < horizon && clean <= window;
        var best = -1;
        var bestReach = straight + TurnGainMetres;
        for (var i = 0; i < count; i++)
        {
            var candidate = _top[i];
            if (candidate.Reach <= bestReach)
            {
                break;
            }

            if (arrival >= 0 && arrival <= candidate.K)
            {
                continue; // the goal comes before the turn
            }

            var reach = RunReach(candidate, horizon);
            if (reach > bestReach)
            {
                best = i;
                bestReach = reach;
            }
        }

        var commitAt = Math.Max(1, (int)Math.Round(CommitSeconds / _update));
        if (best >= 0)
        {
            var candidate = _top[best];
            if (candidate.K > commitAt)
            {
                CommitProbe(candidate.K - commitAt); // the straight run before it is kept; the turn is decided again from nearer
                return;
            }

            if (CommitTurn(candidate))
            {
                return;
            }
        }

        if (arrival >= 0)
        {
            Stop(arrival);
            return;
        }

        if (passes)
        {
            // The straight run passes the goal without arriving and no turn on the run arrives: she never runs past it. Forward goes up on the update whose
            // coast, run on the ghost, meets nothing and rests nearest the goal; from rest she turns to it and walks or runs in.
            var nearest = 0;
            var nearestMiss = float.MaxValue;
            for (var j = Math.Min(_pass, Math.Min(clean, window)); j >= 0; j--)
            {
                if (CoastsClean(j, out var rest) && Vector2.Distance(rest, request.Arrive) < nearestMiss)
                {
                    nearestMiss = Vector2.Distance(rest, request.Arrive);
                    nearest = j;
                }
            }

            CommitProbe(nearest);
            if (++_shortStops > 3)
            {
                Decline("the goal is not reached by a clean coast after three stops short of it");
                return;
            }

            StandAndTurn(coast: true);
            return;
        }

        if (blocked)
        {
            // Something stands in the straight run's way inside the window and no turn on the run gets past it: the run goes on to the last update from which
            // the coast, run on the ghost, meets nothing and comes to rest StopShortMetres short of it (room to turn), and she turns in place there.
            var last = Math.Min(Math.Min(clean, window), Math.Max(good, 1)); // and no further than the run is good: past that it only leaves its line
            var block = _probe[clean].At;
            var from = last;
            var roomiest = -1;
            var room = float.NegativeInfinity;
            for (; from >= 0; from--)
            {
                if (!CoastsClean(from, out var rest))
                {
                    continue;
                }

                var left = Vector2.Distance(rest, block);
                if (left >= StopShortMetres)
                {
                    break;
                }

                if (left > room)
                {
                    (roomiest, room) = (from, left);
                }
            }

            // No stop leaves that much room: the clean stop that leaves the most (the turn in place then looks wide for its run). With no clean stop at all
            // the plan is not clean, and the run ends where it stands.
            CommitProbe(from >= 0 ? from : _strict ? Math.Max(roomiest, 0) : 0);
            StandAndTurn(coast: true);
            return;
        }

        if (clean > commitAt)
        {
            // Running on: to where a turn may be due (the straight run leaves the band, or meets something), and no further than half the window.
            var due = Math.Max(good, 1);
            CommitProbe(Math.Clamp(Math.Min(due, clean - commitAt), 1, Math.Max(1, window / 2)));
            if (!Progressed())
            {
                Decline("no way on: the straight run gains no ground and no turn's run gets further");
            }

            return;
        }

        StandAndTurn(coast: true);
    }

    /// <summary>How near <see cref="PilotRequest.Rest"/> the probe's straight run passes from its update <paramref name="arrival"/> on, no more than the arrival radius.</summary>
    private float ProbePass(int arrival)
    {
        var request = _request!;
        var nearest = Vector2.Distance(_probe[arrival].At, request.Rest);
        for (var u = arrival + 1; u < _probe.Count; u++)
        {
            nearest = MathF.Min(nearest, Off(_probe[u - 1].At, _probe[u].At, request.Rest));
        }

        return MathF.Min(nearest, request.ArriveRadius);
    }

    /// <summary>How far the trunk's heading is off the bearing to the line 3 m ahead of it, in degrees.</summary>
    private double OffAim(Vector2 here)
    {
        var segment = _segment;
        var aim = PointAt(ArcOf(Trunk, ref segment) + 3f) - here;
        return aim.LengthSquared() < 0.01f ? 0.0 : Normalize((Math.Atan2(aim.X, aim.Y) * (180.0 / Math.PI)) - HeadingOf(Trunk));
    }

    /// <summary>Whether the trunk has gained ground along the line since it was last asked; three decisions in a row that did not are a stall.</summary>
    private bool Progressed()
    {
        var segment = _segment;
        var arc = ArcOf(Trunk, ref segment);
        if (arc > _stallArc + 0.05f)
        {
            _stallArc = arc;
            _stalls = 0;
            return true;
        }

        return ++_stalls < 3;
    }

    /// <summary>
    /// The straight run from the trunk, an update at a time, to <paramref name="horizon"/> updates: its states kept for the first <paramref name="window"/>
    /// (the forks of <see cref="Candidates"/>), its frames, how many of its updates are clean (<paramref name="clean"/>), and how many of those keep to the
    /// band (<paramref name="good"/>).
    /// </summary>
    /// <returns>The update at whose end the body is within the arrival radius, or -1.</returns>
    private int Probe(int horizon, int window, out int clean, out int good)
    {
        var request = _request!;
        _probe.Clear();
        _probeFrames.Clear();
        while (_snaps.Count <= window)
        {
            _snaps.Add(_make());
        }

        _snaps[0].CopyFrom(Trunk);
        _work.CopyFrom(Trunk);
        var at = GlobalOf(Trunk.Position);
        var startArc = ArcOf(Trunk, ref _segment);
        _probe.Add(new Update(at, HeadingOf(Trunk), 0, 0, 0f, _segment, startArc));
        var (f, t) = (_forward, _turn);
        var segment = _segment;
        var air = 0;
        var inBand = true;
        var was = Project(Trunk, ref segment, out _);
        var arrived = -1;
        var toGoal = Vector2.Distance(at, request.Arrive);
        _pass = -1;
        clean = 0;
        good = 0;
        for (var u = 1; u <= horizon && (arrived < 0 || u <= arrived + StopSearchUpdates); u++)
        {
            var first = _probeFrames.Count;
            var ok = AdvanceUpdate(_work, ref f, ref t, true, 0, _probeFrames);
            var point = GlobalOf(_work.Position);
            air = _work.Controller.OnGround ? 0 : air + 1;
            if (!ok || air > 1)
            {
                break;
            }

            var moved = Vector2.Distance(point, _probe[^1].At);
            var distance = Project(_work, ref segment, out var arc);
            _probe.Add(new Update(point, HeadingOf(_work), first, _probeFrames.Count - first, moved, segment, arc));
            clean = u;
            inBand &= !Leaves(distance, was, arc);
            was = distance;
            if (inBand)
            {
                good = u;
            }

            if (u <= window)
            {
                _snaps[u].CopyFrom(_work);
            }

            if (arrived < 0 && Arrived(_work))
            {
                arrived = u;
                if (!request.Stops)
                {
                    return u;
                }
            }

            var away = Vector2.Distance(point, request.Arrive);
            if (arrived < 0 && _pass < 0 && arc >= LineEnd - 0.05f && away > toGoal)
            {
                _pass = u; // beside the line's end and leaving the goal behind: it has run past
            }

            toGoal = away;
        }

        return arrived;
    }

    /// <summary>How many updates past the first inside the arrival radius a stopping run's probe goes on: the stop may let forward go that much later, to rest nearer the spot.</summary>
    private const int StopSearchUpdates = 8;

    /// <summary>
    /// Every turn that may begin in the first <paramref name="window"/> updates of the straight run: pressed after update k, held n updates on a fork of
    /// the ghost, then its straight line followed while it keeps to the band. The furthest few are kept in <see cref="_top"/>, furthest first.
    /// </summary>
    private int Candidates(int window, int horizon)
    {
        var count = 0;
        for (var k = 0; k < window; k += k < 8 ? 1 : 2)
        {
            var from = _probe[k];
            for (var side = -1; side <= 1; side += 2)
            {
                var useful = UsefulTurn(from, side);
                var most = Math.Clamp((int)Math.Ceiling(Math.Max(useful, 0.0) / _turnPerUpdate) + 1, 1, horizon - k - 1);
                _work.CopyFrom(_snaps[k]);
                var (f, t) = (true, 0);
                var segment = from.Segment;
                var last = from.At;
                var air = 0;
                for (var n = 1; n <= most; n++)
                {
                    if (!AdvanceUpdate(_work, ref f, ref t, true, side, null))
                    {
                        break;
                    }

                    air = _work.Controller.OnGround ? 0 : air + 1;
                    if (air > 1)
                    {
                        break;
                    }

                    var point = GlobalOf(_work.Position);
                    var heading = HeadingOf(_work);
                    var moved = Vector2.Distance(point, last);
                    last = point;
                    var distance = Project(_work, ref segment, out var arc);
                    if (n == 1 && k == 0)
                    {
                        var turned = Math.Abs(Normalize(heading - from.Heading));
                        if (turned > 0.5)
                        {
                            _turnPerUpdate = turned; // the ghost's own turn an update, for the next decisions' reach
                        }
                    }

                    if (distance > OffLineMetres)
                    {
                        break;
                    }

                    var lineSegment = segment;
                    Offer(new Candidate(k, side, n, LineReach(point, HeightOf(_work), heading, moved, horizon - k - n, ref lineSegment, arc)), ref count);
                }
            }
        }

        return count;
    }

    /// <summary>How far, in degrees, a turn to <paramref name="side"/> from a state may usefully go: to the bearing of the line's legs ahead, or of the next vertices themselves.</summary>
    private double UsefulTurn(in Update from, int side)
    {
        var best = double.NegativeInfinity;
        for (var j = from.Segment; j < _segments && (j < from.Segment + 3 || _s[j] - from.Arc <= UsefulTurnMetres); j++)
        {
            best = Math.Max(best, side * Normalize((_b[j] * (180.0 / Math.PI)) - from.Heading));
            var to = _a[j] + (_d[j] * _l[j]) - from.At;
            if (to.LengthSquared() > 1f)
            {
                best = Math.Max(best, side * Normalize((Math.Atan2(to.X, to.Y) * (180.0 / Math.PI)) - from.Heading));
            }
        }

        return best;
    }

    /// <summary>
    /// How far along the line the straight run from <paramref name="point"/> along <paramref name="heading"/> gets, stepping <paramref name="step"/> metres
    /// an update for <paramref name="updates"/> updates, while it keeps to the band: the arc where it leaves it, or the goal's reach.
    /// </summary>
    private float LineReach(Vector2 point, float z, double heading, float step, int updates, ref int segment, float arc)
    {
        var request = _request!;
        var (sin, cos) = Math.SinCos(heading * (Math.PI / 180.0));
        var delta = new Vector2((float)sin, (float)cos) * MathF.Max(step, _topSpeed * (float)_update * 0.5f);
        var was = Project(point, ref z, ref segment, out _);
        for (var i = 0; i < updates; i++)
        {
            point += delta;
            var distance = Project(point, ref z, ref segment, out var next); // the height of the line carried on: a straight line has none of its own
            if (Leaves(distance, was, next))
            {
                break;
            }

            was = distance;

            arc = next;
            if (Vector2.Distance(point, request.Arrive) <= request.ArriveRadius && (float.IsNaN(request.ArriveHeight) || MathF.Abs(z - request.ArriveHeight) <= NavRunner.ArrivalHeightMetres))
            {
                return GoalReach() - MathF.Min(Off(point - delta, point + (delta * 4f), request.Rest), request.ArriveRadius);
            }
        }

        return MathF.Min(arc, MissReach);
    }

    /// <summary>
    /// How far along the line a candidate gets as the ghost runs it: the turn, then the straight run after it while it keeps to the band and meets nothing,
    /// to the horizon or the goal. A turn that itself meets something gets nowhere.
    /// </summary>
    private float RunReach(in Candidate candidate, int horizon)
    {
        var request = _request!;
        var from = _probe[candidate.K];
        _work.CopyFrom(_snaps[candidate.K]);
        var (f, t) = (true, 0);
        var segment = from.Segment;
        var arc = from.Arc;
        var air = 0;
        var used = candidate.K;
        for (var n = 0; n < candidate.N; n++, used++)
        {
            if (!AdvanceUpdate(_work, ref f, ref t, true, candidate.Side, null))
            {
                return float.NegativeInfinity;
            }

            air = _work.Controller.OnGround ? 0 : air + 1;
            if (air > 1 || Project(_work, ref segment, out arc) > OffLineMetres)
            {
                return float.NegativeInfinity;
            }
        }

        var after = 0;
        var met = false;
        var arrived = false;
        var was = Project(_work, ref segment, out _);
        _check.CopyFrom(_work);
        for (; used < horizon; used++, after++)
        {
            var ok = AdvanceUpdate(_work, ref f, ref t, true, 0, null);
            air = _work.Controller.OnGround ? 0 : air + 1;
            if (!ok || air > 1)
            {
                met = true;
                break;
            }

            var point = GlobalOf(_work.Position);
            var distance = Project(_work, ref segment, out var next);
            if (Leaves(distance, was, next))
            {
                break;
            }

            was = distance;

            arc = next;
            if (Arrived(_work))
            {
                arrived = true;
                arc = GoalReach() - NearestPass(_work, f, t, point);
                break;
            }
        }

        if (!arrived)
        {
            arc = MathF.Min(arc, MissReach);
        }

        if (after < 2)
        {
            arc = float.NegativeInfinity; // the run after the turn meets something at once: no turn
        }
        else if (met || after * _update < StopRoomSeconds)
        {
            if (!StopsClean(_check, turnHeld: true, out _))
            {
                arc = float.NegativeInfinity; // something stands so near the turn's end that she could not stop short of it: no turn
            }
        }

        Trace?.Invoke(FormattableString.Invariant($"  ran k={candidate.K} s={candidate.Side} n={candidate.N}: line +{candidate.Reach - _probe[0].Arc:F1} run +{arc - _probe[0].Arc:F1} ({after} updates after the turn)"));
        return arc;
    }

    /// <summary>
    /// Whether forward let go from <paramref name="state"/> (the turn key too, with <paramref name="turnHeld"/>) brings the body to rest having met nothing. The
    /// state is not changed: the stop is run on <see cref="_keep"/>.
    /// </summary>
    private bool StopsClean(GhostBody state, bool turnHeld, out Vector2 rest)
    {
        _keep.CopyFrom(state);
        rest = GlobalOf(_keep.Position);
        var (f, t) = (true, turnHeld ? Math.Sign(TurnOf(state)) : 0);
        if (turnHeld && !AdvanceUpdate(_keep, ref f, ref t, true, 0, null))
        {
            return false; // the update on which the turn key goes up runs on: the earliest she can let forward go is after it
        }

        rest = GlobalOf(_keep.Position);
        for (var u = 0; u < 60; u++)
        {
            if (!AdvanceUpdate(_keep, ref f, ref t, false, 0, null))
            {
                return false;
            }

            var point = GlobalOf(_keep.Position);
            if (Vector2.Distance(point, rest) < 1e-4f)
            {
                return true;
            }

            rest = point;
        }

        return true;
    }

    /// <summary>
    /// Whether the coast after the runner's arrival at <paramref name="state"/> (every key let go there, the run key too in a stopping run) comes to rest
    /// having met nothing. The state is not changed: the coast is run on <see cref="_spare"/>.
    /// </summary>
    private bool ArrivalCoastClean(GhostBody state)
    {
        _spare.CopyFrom(state);
        if (_request!.Stops && _spare.Controller.HoldRun)
        {
            _spare.SetHoldRun(false);
        }

        var (f, t) = (_spare.Controller.IsHeld(MotionCommands.WalkForward) == true, TurnOf(_spare));
        if (!_request.Stops)
        {
            return true; // a run that passes its goal keeps its keys: what comes after is the next run's
        }

        var last = GlobalOf(_spare.Position);
        for (var u = 0; u < 60; u++)
        {
            if (!AdvanceUpdate(_spare, ref f, ref t, false, 0, null))
            {
                return false;
            }

            var point = GlobalOf(_spare.Position);
            if (Vector2.Distance(point, last) < 1e-4f)
            {
                return true;
            }

            last = point;
        }

        return true;
    }

    /// <summary>Whether forward and the turn key let go at <paramref name="state"/>, the run key held as it is, bring the body to rest having met nothing. The state is not changed: the stop is run on <see cref="_spare"/>.</summary>
    private bool RestsClean(GhostBody state)
    {
        _spare.CopyFrom(state);
        var (f, t) = (_spare.Controller.IsHeld(MotionCommands.WalkForward) == true, TurnOf(_spare));
        var last = GlobalOf(_spare.Position);
        for (var u = 0; u < 60; u++)
        {
            if (!AdvanceUpdate(_spare, ref f, ref t, false, 0, null))
            {
                return false;
            }

            var point = GlobalOf(_spare.Position);
            if (Vector2.Distance(point, last) < 1e-4f)
            {
                return true;
            }

            last = point;
        }

        return true;
    }

    /// <summary>The turn key a ghost's controller holds: 1 right, -1 left, 0 none.</summary>
    private static int TurnOf(GhostBody ghost) =>
        ghost.Controller.IsHeld(MotionCommands.TurnRight) == true ? 1 : ghost.Controller.IsHeld(MotionCommands.TurnLeft) == true ? -1 : 0;

    /// <summary>A candidate kept: the straight run to its update, then the turn, run again on the ghost for its frames; the trunk moves to the turn's end.</summary>
    private bool CommitTurn(in Candidate candidate)
    {
        _scratchFrames.Clear();
        _work.CopyFrom(_snaps[candidate.K]);
        var (f, t) = (true, 0);
        for (var n = 0; n < candidate.N; n++)
        {
            if (!AdvanceUpdate(_work, ref f, ref t, true, candidate.Side, _scratchFrames))
            {
                return false;
            }
        }

        CommitProbe(candidate.K);
        Commit(_work, _scratchFrames, 0, _scratchFrames.Count);
        (_forward, _turn) = (f, t);
        Turns++;
        _stalls = 0;
        Trace?.Invoke(FormattableString.Invariant($"  turn k={candidate.K} s={candidate.Side} n={candidate.N} -> ({GlobalOf(Trunk.Position).X:F2},{GlobalOf(Trunk.Position).Y:F2}) hd={HeadingOf(Trunk):F1}"));
        return true;
    }

    /// <summary>
    /// The goal reached at the end of probe update <paramref name="arrival"/>. A stopping run lets forward go on the update whose coast, run on the
    /// ghost with the run key held, meets nothing and comes to rest inside the arrival radius nearest <see cref="PilotRequest.Rest"/>; the plan ends with her
    /// standing there, and the runner ends the run after its last step.
    /// </summary>
    private void Stop(int arrival)
    {
        var request = _request!;
        if (!request.Stops)
        {
            CommitProbe(arrival);
            Arrive("ran into the arrival radius");
            return;
        }

        var bestMiss = float.MaxValue;
        var bestAt = -1;
        for (var j = Math.Min(_probe.Count - 1, _snaps.Count - 1); j >= Math.Max(0, arrival - 16); j--)
        {
            var miss = Coast(j, null, out var inside);
            if (inside && miss < bestMiss)
            {
                bestMiss = miss;
                bestAt = j;
            }
        }

        if (bestAt < 0)
        {
            // No coast both meets nothing and rests inside the arrival radius (the goal stands against something, or the run passes it off its centre): she
            // stops where the coast that meets nothing rests nearest it, and the plan goes on from rest (a turn in place and a short run in, whose coast is short).
            for (var j = Math.Min(arrival, Math.Min(_probe.Count - 1, _snaps.Count - 1)); j >= Math.Max(0, arrival - 12); j--)
            {
                _walkFrames.Clear();
                if (WalkIn(_snaps[j], true, 0, _walkFrames, out var walked))
                {
                    CommitProbe(j);
                    Commit(_walker, _walkFrames, 0, _walkFrames.Count);
                    (_forward, _turn) = (false, 0);
                    WalkIns++;
                    Arrive(FormattableString.Invariant($"walked in from the run and came to rest {walked:F2} m from the spot"));
                    return;
                }
            }

            var nearest = -1;
            var nearestMiss = float.MaxValue;
            for (var j = Math.Min(_probe.Count - 1, _snaps.Count - 1); j >= 0; j--)
            {
                var miss = Coast(j, null, out _);
                if (miss < nearestMiss)
                {
                    nearestMiss = miss;
                    nearest = j;
                }
            }

            if (nearest >= 0)
            {
                _scratchFrames.Clear();
                Coast(nearest, _scratchFrames, out _);
                CommitProbe(nearest);
                Commit(_work, _scratchFrames, 0, _scratchFrames.Count);
                (_forward, _turn) = (false, 0);
                if (++_shortStops > 3)
                {
                    Decline("the goal is not reached by a clean coast after three stops short of it");
                }

                return;
            }

            Decline("no stop before the goal meets nothing");
            return;
        }

        _scratchFrames.Clear();
        Coast(bestAt, _scratchFrames, out _);
        CommitProbe(bestAt);
        Commit(_work, _scratchFrames, 0, _scratchFrames.Count);
        (_forward, _turn) = (false, 0);
        Arrive(FormattableString.Invariant($"came to rest {bestMiss:F2} m from the spot"));
    }

    /// <summary>
    /// The walk in: from <paramref name="from"/> (the keys it holds given), forward held with the run key at a walk for the updates after which forward let go
    /// brings her to rest nearest <see cref="PilotRequest.Rest"/>, inside the arrival radius, having met nothing. The frames (the walk, then the coast) go to
    /// <paramref name="frames"/> and <see cref="_walker"/> is left at rest. False when no such walk is found.
    /// </summary>
    private bool WalkIn(GhostBody from, bool forward, int turn, List<PilotFrame> frames, out float miss, bool keepShort = false)
    {
        var request = _request!;
        miss = float.MaxValue;
        var best = -1;
        _walking = true;
        try
        {
            _walker.CopyFrom(from);
            var (f, t) = (forward, turn);
            var was = Vector2.Distance(GlobalOf(_walker.Position), request.Rest);
            var shortAt = -1;
            var shortMiss = was;
            for (var m = 1; m <= WalkInUpdates; m++)
            {
                if (!AdvanceUpdate(_walker, ref f, ref t, true, 0, null) || !_walker.Controller.OnGround)
                {
                    Trace?.Invoke(FormattableString.Invariant($"    walk in: update {m} met {_walker.Physics.LastTransitionObstacle.Kind} at ({GlobalOf(_walker.Position).X:F2},{GlobalOf(_walker.Position).Y:F2}) ground={_walker.Controller.OnGround}"));
                    break;
                }

                var distance = Vector2.Distance(GlobalOf(_walker.Position), request.Rest);
                if (distance <= request.ArriveRadius + 1f)
                {
                    var rest = RestMiss(_walker, out var inside);
                    if (keepShort && rest < shortMiss && Arrived(_spare, NavRunner.PilotShortArriveMetres))
                    {
                        shortMiss = rest;
                        shortAt = m;
                    }

                    if (inside && rest < miss)
                    {
                        miss = rest;
                        best = m;
                    }
                    else if (best >= 0)
                    {
                        break; // the rests move away from the spot again
                    }
                }

                if (best < 0 && m > 4 && distance > was + 1e-3f)
                {
                    break; // walking away from the spot
                }

                was = distance;
            }

            if (best < 0 && shortAt >= 0)
            {
                best = shortAt;
                miss = shortMiss;
            }

            if (best < 0)
            {
                Trace?.Invoke(FormattableString.Invariant($"    walk in: none from ({GlobalOf(from.Position).X:F2},{GlobalOf(from.Position).Y:F2}) hd={HeadingOf(from):F1}, {was:F2} m from the spot at its end"));
                return false;
            }

            _walker.CopyFrom(from);
            (f, t) = (forward, turn);
            for (var m = 0; m < best; m++)
            {
                AdvanceUpdate(_walker, ref f, ref t, true, 0, frames);
            }

            for (var u = 0; u < 60; u++)
            {
                var before = GlobalOf(_walker.Position);
                AdvanceUpdate(_walker, ref f, ref t, false, 0, frames);
                if (Vector2.Distance(GlobalOf(_walker.Position), before) < 1e-4f)
                {
                    break;
                }
            }

            return true;
        }
        finally
        {
            _walking = false;
        }
    }

    /// <summary>
    /// Forward and the turn key let go at <paramref name="state"/>, the run key held as it is: how far from <see cref="PilotRequest.Rest"/> she comes to rest (NaN
    /// when the coast met something), and whether inside the arrival radius. The state is not changed: the stop is run on <see cref="_spare"/>.
    /// </summary>
    private float RestMiss(GhostBody state, out bool inside)
    {
        inside = false;
        _spare.CopyFrom(state);
        var (f, t) = (_spare.Controller.IsHeld(MotionCommands.WalkForward) == true, TurnOf(_spare));
        var last = GlobalOf(_spare.Position);
        for (var u = 0; u < 60; u++)
        {
            if (!AdvanceUpdate(_spare, ref f, ref t, false, 0, null))
            {
                return float.NaN;
            }

            var point = GlobalOf(_spare.Position);
            if (Vector2.Distance(point, last) < 1e-4f)
            {
                break;
            }

            last = point;
        }

        inside = Arrived(_spare);
        return Vector2.Distance(last, _request!.Rest);
    }

    /// <summary>
    /// Inside the arrival radius of a stopping run and still moving (a plan begun there, a run-in's first update): forward and the turn key go up and she comes
    /// to rest. The plan ends there if she still stands inside; else it goes on from rest.
    /// </summary>
    private void RestHere()
    {
        _scratchFrames.Clear();
        _work.CopyFrom(Trunk);
        var (f, t) = (_forward, _turn);
        for (var u = 0; u < 60; u++)
        {
            var before = GlobalOf(_work.Position);
            AdvanceUpdate(_work, ref f, ref t, false, 0, _scratchFrames, allowContact: true);
            if (Vector2.Distance(GlobalOf(_work.Position), before) < 1e-4f)
            {
                break;
            }
        }

        Commit(_work, _scratchFrames, 0, _scratchFrames.Count);
        (_forward, _turn) = (f, t);
        if (Arrived(Trunk))
        {
            Arrive("came to rest within the arrival radius");
        }
        else if (++_shortStops > 3)
        {
            Decline("the goal is not reached by a clean coast after three stops short of it");
        }
    }

    /// <summary>
    /// Forward let go after probe update <paramref name="from"/> and the coast run on the ghost until the body is at rest, the run key held as it is (a run
    /// key that changes as forward goes up glides the body on: docs/wayfinding.md, "Found and left for the next step"). Answers how far from
    /// <see cref="PilotRequest.Rest"/> it rests, and whether it met nothing and rests inside the arrival radius. The frames go to <paramref name="frames"/>.
    /// </summary>
    private float Coast(int from, List<PilotFrame>? frames, out bool inside)
    {
        inside = false;
        _work.CopyFrom(_snaps[from]);
        var (f, t) = (true, 0);
        var last = GlobalOf(_work.Position);
        for (var u = 0; u < 60; u++)
        {
            if (!AdvanceUpdate(_work, ref f, ref t, false, 0, frames))
            {
                return float.NaN;
            }

            var point = GlobalOf(_work.Position);
            if (Vector2.Distance(point, last) < 1e-4f)
            {
                break;
            }

            last = point;
        }

        inside = Arrived(_work);
        return Vector2.Distance(last, _request!.Rest);
    }

    /// <summary>Whether the coast from probe update <paramref name="from"/> (forward let go there) comes to rest having met nothing.</summary>
    private bool CoastsClean(int from, out Vector2 rest)
    {
        _work.CopyFrom(_snaps[from]);
        var (f, t) = (true, 0);
        rest = GlobalOf(_work.Position);
        for (var u = 0; u < 60; u++)
        {
            if (!AdvanceUpdate(_work, ref f, ref t, false, 0, null))
            {
                return false;
            }

            var point = GlobalOf(_work.Position);
            if (Vector2.Distance(point, rest) < 1e-4f)
            {
                return true;
            }

            rest = point;
        }

        return true;
    }

    /// <summary>
    /// A turn in place: forward let go (and with <paramref name="coast"/> the body left to come to rest), the turn key held for the updates that bring the
    /// heading nearest the line ahead, then forward pressed. A body within <see cref="StandTurnDegrees"/> of its aim only presses forward.
    /// </summary>
    private void StandAndTurn(bool coast)
    {
        _scratchFrames.Clear();
        _work.CopyFrom(Trunk);
        var (f, t) = (_forward, _turn);
        if (coast)
        {
            if (++_standTurns > 40)
            {
                Decline("no clean way on after forty turns in place");
                return;
            }

            for (var u = 0; u < 60; u++)
            {
                var before = GlobalOf(_work.Position);
                if (!AdvanceUpdate(_work, ref f, ref t, false, 0, _scratchFrames, allowContact: true))
                {
                    Decline("the coast before a turn in place left the ground");
                    return;
                }

                if (Vector2.Distance(GlobalOf(_work.Position), before) < 1e-4f)
                {
                    break;
                }
            }
        }

        _coastFrames = _scratchFrames.Count;
        if (coast && _frames.Count == LeadFrames)
        {
            // The plan's opening coast is hers already: she was moving when the plan was asked for, along a wall the last walk ended against it may be. What
            // that coast meets is not the plan's doing and does not count against it (the plan presses no key in it; the body is the ghost's own all the same).
            for (var i = 0; i < _scratchFrames.Count; i++)
            {
                if (_scratchFrames[i].Met)
                {
                    _scratchFrames[i] = _scratchFrames[i] with { Met = false };
                    OpeningCoastMet++;
                }
            }
        }

        var at = GlobalOf(_work.Position);
        var segment = _segment;
        var arc = ArcOf(_work, ref segment);
        var aim = PointAt(arc + 3f) - at;
        if (aim.LengthSquared() < 0.01f)
        {
            aim = _request!.Rest - at;
        }

        // The heading to run on: each heading the turn passes within TurnSearchDegrees of the aim is tried on a fork (forward pressed, the run followed while it is good),
        // and the one whose run gets furthest is kept. Standing, a run that gets nearly as far with no turn at all is taken as it stands.
        var bearing = Math.Atan2(aim.X, aim.Y) * (180.0 / Math.PI);
        var error = Normalize(bearing - HeadingOf(_work));
        var side = error >= 0.0 ? 1 : -1;
        var reachAfter = Math.Clamp((int)Math.Round(DecideSeconds / _update), 4, 60);
        var bestReach = float.NegativeInfinity;
        var bestError = double.MaxValue;
        var bestMark = -1;
        var bestUpdates = 0;
        var bestSide = side;
        var unturned = float.NegativeInfinity;
        var (bf, bt) = (f, t);
        var toRest = _request!.Rest - at;
        var walkIn = _request.Stops && toRest.Length() <= (_shortStops > 0 ? WalkInMetres : WalkInNearMetres) && SpeedOf(_work) < StandingSpeed;
        var restBearing = Math.Atan2(toRest.X, toRest.Y) * (180.0 / Math.PI);
        _stand.CopyFrom(_work);
        (_sweepTried, _sweepMet, _sweepAir, _sweepLeft, _sweepNoStop, _sweepMetWhat) = (0, 0, 0, 0, 0, null);
        var standFrames = _scratchFrames.Count;
        var (sf, st) = (f, t);
        var searched = side;
        var shortMark = -1;
        var walkLimit = WalkInAimDegrees;

        // One sweep of the turn key to a side from where she stands: false when the plan ended in it (a walk in).
        bool Sweep(int to, double limit, bool wide)
        {
            _work.CopyFrom(_stand);
            _scratchFrames.RemoveRange(standFrames, _scratchFrames.Count - standFrames);
            (f, t) = (sf, st);
            searched = to;
            for (var u = 0; u < 200; u++)
            {
                if (!wide && walkIn && Math.Abs(Normalize(restBearing - HeadingOf(_work))) <= walkLimit)
                {
                    // Standing this near the spot and facing it: the last metres at a walk, to rest on it.
                    _walkFrames.Clear();
                    // When a point lies against a wall, retain the nearest clean rest
                    // under the runner's existing short-stop rule. Finish the sweep
                    // first so any clean run into the normal radius still wins.
                    var keepShort = _request.AllowShortStop && toRest.Length() <= ShortOfSpotMetres
                        && !Arrived(_work, NavRunner.PilotShortArriveMetres);
                    if (WalkIn(_work, f, t, _walkFrames, out var walked, keepShort) && (!keepShort || Arrived(_walker)))
                    {
                        Commit(_work, _scratchFrames, 0, _scratchFrames.Count);
                        Commit(_walker, _walkFrames, 0, _walkFrames.Count);
                        (_forward, _turn) = (false, 0);
                        WalkIns++;
                        Arrive(FormattableString.Invariant($"walked in and came to rest {walked:F2} m from the spot"));
                        return false;
                    }

                    if (keepShort && _walkFrames.Count > 0 && Arrived(_walker, NavRunner.PilotShortArriveMetres))
                    {
                        shortMark = _scratchFrames.Count;
                    }

                    // If the direct line hits the wall, use the rest of this
                    // turn to probe an oblique approach along it.
                    walkIn = keepShort && shortMark < 0;
                    walkLimit = TurnSearchDegrees;
                }

                error = Normalize(bearing - HeadingOf(_work));
                if (Math.Abs(error) <= limit)
                {
                    if (!(wide && to == side && Math.Abs(error) <= TurnSearchDegrees)) // the wide sweep does not try again what the first one tried
                    {
                        var reach = StandReach(f, t, reachAfter, segment);
                        Trace?.Invoke(FormattableString.Invariant($"    heading {HeadingOf(_work):F1} (aim {bearing:F1}): run +{reach - arc:F1}"));
                        if (u == 0 && !wide)
                        {
                            unturned = reach;
                        }

                        // Of headings whose runs get as far (each reaches the goal), the one nearest the aim: a run-in that grazes the arrival radius coasts out of it.
                        if (reach > bestReach || (reach == bestReach && Math.Abs(error) < bestError))
                        {
                            bestReach = reach;
                            bestError = Math.Abs(error);
                            bestMark = _scratchFrames.Count;
                            bestUpdates = u;
                            bestSide = to;
                            _keep.CopyFrom(_work);
                            (bf, bt) = (f, t);
                        }
                    }
                }
                else if (error * to < 0.0)
                {
                    break; // past the aim by more than the search: no further heading is tried
                }

                AdvanceUpdate(_work, ref f, ref t, false, to, _scratchFrames, allowContact: true);
            }

            return true;
        }

        if (!Sweep(side, TurnSearchDegrees, wide: false))
        {
            return;
        }

        if (_strict && (bestMark < 0 || float.IsNegativeInfinity(bestReach) || bestReach - arc < 0.05f) && toRest.Length() > ShortOfSpotMetres)
        {
            // Nothing near her line runs clean (she stands against what she stopped short of, facing it): any heading within WideTurnSearchDegrees of the line,
            // to either side, whose run gains ground. The run's first metres take her clear, and the turns on the run bring her back to the line. Not this
            // near the spot: there the plan ends StoppedShort, and a run away from the spot and back costs more than the last step it saves.
            (bestReach, bestError, bestMark) = (float.NegativeInfinity, double.MaxValue, -1);
            if (!Sweep(side, WideTurnSearchDegrees, wide: true) || !Sweep(-side, WideTurnSearchDegrees, wide: true))
            {
                return;
            }

            if (bestMark >= 0)
            {
                WideTurns++;
            }
        }

        if (bestMark < 0 || float.IsNegativeInfinity(bestReach) || bestReach - arc < 0.05f)
        {
            if (shortMark >= 0)
            {
                _scratchFrames.RemoveRange(shortMark, _scratchFrames.Count - shortMark);
                _scratchFrames.AddRange(_walkFrames);
                Commit(_walker, _scratchFrames, 0, _scratchFrames.Count);
                (_forward, _turn) = (false, 0);
                WalkIns++;
                Decline("walked to the closest clear stop by the wall");
                return;
            }

            Decline("no heading within reach of a turn in place has a clean run: " + SweepWhy()); // a run that gains nothing is no run
            return;
        }

        if (searched != bestSide)
        {
            // The frames kept are the last sweep's: the best heading's own turn is run again.
            _work.CopyFrom(_stand);
            _scratchFrames.RemoveRange(standFrames, _scratchFrames.Count - standFrames);
            (f, t) = (sf, st);
            for (var u = 0; u < bestUpdates; u++)
            {
                AdvanceUpdate(_work, ref f, ref t, false, bestSide, _scratchFrames, allowContact: true);
            }
        }

        var turned = bestMark > (coast ? CoastFrames() : 0);
        _work.CopyFrom(_keep);
        (f, t) = (bf, bt);
        _scratchFrames.RemoveRange(bestMark, _scratchFrames.Count - bestMark);
        if (turned && !coast && unturned >= bestReach - TurnGainMetres)
        {
            // Standing within reach of as good a run: no turn in place, forward as she stands.
            _scratchFrames.Clear();
            _work.CopyFrom(Trunk);
            (f, t) = (_forward, _turn);
            turned = false;
        }

        AdvanceUpdate(_work, ref f, ref t, true, 0, _scratchFrames, allowContact: true); // the first update of the run the fork found clean
        Commit(_work, _scratchFrames, 0, _scratchFrames.Count);
        (_forward, _turn) = (f, t);
        if (turned && !coast)
        {
            _standTurns++;
        }

        _startZone = ArcOf(Trunk, ref segment) + 3f; // the run gathers speed from here: its first metres find the line
        Trace?.Invoke(FormattableString.Invariant($"  stand-turn coast={coast} -> hd={HeadingOf(Trunk):F1} aim={bearing:F1} run=+{bestReach - arc:F1}"));

        int CoastFrames() => _coastFrames;
    }

    private int _coastFrames;
    private int _sweepTried;
    private int _sweepMet;
    private int _sweepAir;
    private int _sweepLeft;
    private int _sweepNoStop;
    private string? _sweepMetWhat;

    /// <summary>What the headings a turn in place tried came to, for the reason of a plan that found none: how many, and how each kind ended at its first step.</summary>
    private string SweepWhy() => string.Create(
        CultureInfo.InvariantCulture,
        $"{_sweepTried} headings tried: {_sweepMet} met something at the first step{(_sweepMetWhat is { } what ? " (" + what + ")" : string.Empty)}, {_sweepAir} left the ground, {_sweepLeft} left the line, {_sweepNoStop} could not stop short of what they met");

    private static string Describe(in TransitionObstacle obstacle) => obstacle.Kind switch
    {
        TransitionObstacleKind.Object => string.Create(CultureInfo.InvariantCulture, $"object 0x{obstacle.Object?.Id ?? 0:X8}"),
        TransitionObstacleKind.Environment => string.Create(CultureInfo.InvariantCulture, $"a wall or static in 0x{obstacle.CellId:X8}, normal {obstacle.Normal.X:F2} {obstacle.Normal.Y:F2} {obstacle.Normal.Z:F2}"),
        TransitionObstacleKind.Step => string.Create(CultureInfo.InvariantCulture, $"a step or an edge in 0x{obstacle.CellId:X8}"),
        _ => "nothing recorded",
    };

    /// <summary>How far either side of its aim a turn in place looks for the heading to run on, in degrees.</summary>
    public const double TurnSearchDegrees = 40.0;

    /// <summary>
    /// How far either side of its aim a turn in place looks when no heading within <see cref="TurnSearchDegrees"/> has a clean run, in degrees: past a right
    /// angle to the line, so a body standing against a wall across its line finds the run along it.
    /// </summary>
    public const double WideTurnSearchDegrees = 100.0;

    /// <summary>Steps of the plan's opening coast that met something (a body still moving along a wall when the plan was asked for): not counted in <see cref="MetFrames"/>.</summary>
    public int OpeningCoastMet { get; private set; }

    /// <summary>Turns in place whose heading the wide search found (<see cref="WideTurnSearchDegrees"/>).</summary>
    public int WideTurns { get; private set; }

    /// <summary>
    /// How far along the line the run gets from <see cref="_work"/>'s standing state with forward pressed, on a fork: followed for <paramref name="updates"/> updates
    /// while it meets nothing and keeps to the band. A run whose first update meets something gets nowhere.
    /// </summary>
    private float StandReach(bool forward, int turn, int updates, int segment)
    {
        var request = _request!;
        _sweepTried++;
        _check.CopyFrom(_work);
        var (f, t) = (forward, turn);
        var arc = float.NegativeInfinity;
        var was = Project(_check, ref segment, out _);
        var saved = _startZone;
        var met = false;
        _startZone = float.MaxValue; // from a standstill the run finds its line: only what it meets ends it, and leaving the line by OffLineMetres
        try
        {
            for (var u = 0; u < updates; u++)
            {
                if (!AdvanceUpdate(_check, ref f, ref t, true, 0, null) || !_check.Controller.OnGround)
                {
                    met = true;
                    if (u == 0)
                    {
                        if (_check.Controller.OnGround)
                        {
                            _sweepMet++;
                            _sweepMetWhat ??= Describe(_check.Controller.Player.LastTransitionObstacle);
                        }
                        else
                        {
                            _sweepAir++;
                        }
                    }

                    break;
                }

                var distance = Project(_check, ref segment, out var next);
                if (Leaves(distance, was, next))
                {
                    _sweepLeft += u == 0 ? 1 : 0;
                    break;
                }

                was = distance;
                arc = next;
                if (Arrived(_check))
                {
                    // A run-in whose stop here meets something is no run-in.
                    return (request.Stops ? RestsClean(_check) : ArrivalCoastClean(_check)) ? GoalReach() : float.NegativeInfinity;
                }
            }
        }
        finally
        {
            _startZone = saved;
        }

        if (_strict && met && !float.IsNegativeInfinity(arc))
        {
            // The run meets something within the look ahead. Its first update is the one kept, so a stop from there must meet nothing: else she is
            // started towards what she can no longer stop short of.
            _check.CopyFrom(_work);
            (f, t) = (forward, turn);
            if (!AdvanceUpdate(_check, ref f, ref t, true, 0, null) || !RestsClean(_check))
            {
                _sweepNoStop++;
                return float.NegativeInfinity;
            }
        }

        return arc;
    }

    /// <summary>
    /// One physics update of <paramref name="ghost"/>: the keys set (the runner's order: forward, then the turn key let go and the new one pressed), then
    /// host frames ticked until physics runs. False when the step met a wall, an object or an edge (unless <paramref name="allowContact"/>).
    /// </summary>
    private bool AdvanceUpdate(GhostBody ghost, ref bool forward, ref int turn, bool wantForward, int wantTurn, List<PilotFrame>? frames, bool allowContact = false)
    {
        var runKeyToRun = _request!.RunKeyToRun;
        var walk = _walking || (_brakeAt > 0 && _walkCorner is { } turnAt && WalkAtCorner(turnAt,
            new Vector3(GlobalOf(ghost.Position), ghost.Position.Origin.Z), _brakeAt, forward && ghost.Controller.HoldRun != runKeyToRun));
        var runKey = runKeyToRun != walk;
        if ((wantForward || wantTurn != 0) && ghost.Controller.HoldRun != runKey)
        {
            ghost.SetHoldRun(runKey); // the run key goes with the first key pressed (a turn in place is faster with it; the runner's order: the run key, forward, the turn keys); a walk in holds it the other way
        }

        if (wantForward != forward)
        {
            ghost.Press(MotionCommands.WalkForward, wantForward);
            forward = wantForward;
        }

        if (wantTurn != turn)
        {
            if (turn != 0)
            {
                ghost.Press(turn > 0 ? MotionCommands.TurnRight : MotionCommands.TurnLeft, false);
            }

            if (wantTurn != 0)
            {
                ghost.Press(wantTurn > 0 ? MotionCommands.TurnRight : MotionCommands.TurnLeft, true);
            }

            turn = wantTurn;
        }

        return TickUpdate(ghost, forward, turn, frames) || allowContact;
    }

    /// <summary>The ghost ticked until physics runs, its keys as they are; the step's frame goes to <paramref name="frames"/>. False when the step met a wall, an object or an edge.</summary>
    private bool TickUpdate(GhostBody ghost, bool forward, int turn, List<PilotFrame>? frames)
    {
        // A steady step's controller floors the time to its step: half a step past the next one lands on it whatever the sum's last bit says.
        var before = ghost.Physics.OwnTransitions;
        var dt = _request!.SteadyStep ? _request.FrameSeconds * 1.5 : _request.FrameSeconds;
        for (var i = 0; i < MaxFramesPerUpdate; i++)
        {
            _ticks = i + 1;
            var ran = ghost.Tick(ghost.Now + dt);
            if (ran)
            {
                // Nothing is met by a step that did not move the origin; one that did says what it met.
                var met = ghost.Physics.OwnTransitions != before && ghost.Physics.LastTransitionObstacle.Kind != TransitionObstacleKind.None && !ThroughOpenDoor(ghost.Physics.LastTransitionObstacle);
                frames?.Add(new PilotFrame(forward, (sbyte)turn, ghost.Controller.HoldRun, ghost.Position, true, met));
                GhostSteps++;
                return !met;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether what a step recorded is only the leaf of a door that stood open as the plan began (<see cref="PilotRequest.OpenDoors"/>): the physics names an
    /// ethereal object the body passes through, and the walk is not stopped by it. Any other object counts, a portal above all.
    /// </summary>
    private bool ThroughOpenDoor(in TransitionObstacle obstacle) =>
        obstacle is { Kind: TransitionObstacleKind.Object, Object: { } leaf } && (leaf.State & PhysicsState.Ethereal) != 0 && _request!.OpenDoors?.Contains(leaf.Id) == true;

    /// <summary>The first <paramref name="updates"/> updates of the probe's straight run are kept: their frames, and the trunk at their end.</summary>
    private void CommitProbe(int updates)
    {
        if (updates <= 0)
        {
            return;
        }

        var last = _probe[updates];
        Commit(_snaps[updates], _probeFrames, 0, last.FirstFrame + last.FrameCount);
    }

    private void Commit(GhostBody state, List<PilotFrame> frames, int first, int count)
    {
        for (var i = first; i < first + count; i++)
        {
            _frames.Add(frames[i]);
            MetFrames += frames[i].Met ? 1 : 0;
            if (frames[i].Met)
            {
                var met = GlobalOf(frames[i].After);
                Trace?.Invoke(FormattableString.Invariant($"  frame {_frames.Count - 1} met something: the body at ({met.X:F2},{met.Y:F2}) after it"));
            }
        }

        if (!ReferenceEquals(state, Trunk))
        {
            Trunk.CopyFrom(state);
        }

        ArcOf(Trunk, ref _segment);
    }

    private void Arrive(string why)
    {
        // What follows the runner's arrival is run too: with the keys held it lets them go there, and that coast must meet nothing.
        ArrivalClean = ArrivalCoastClean(Trunk);
        End = PilotEnd.Arrived;
        Why = why;
        Trace?.Invoke($"arrived: {why}; frames={_frames.Count} ghost_steps={GhostSteps} turns={Turns} stand_turns={_standTurns}");
    }

    private void Decline(string why)
    {
        // She is not left running into what the pilot could not plan past: forward goes up and, where the coast meets nothing, its frames are the plan's last.
        if (_forward)
        {
            _scratchFrames.Clear();
            _work.CopyFrom(Trunk);
            var (f, t) = (_forward, _turn);
            var clean = true;
            for (var u = 0; u < 60 && clean; u++)
            {
                var before = GlobalOf(_work.Position);
                clean = AdvanceUpdate(_work, ref f, ref t, false, 0, _scratchFrames);
                if (Vector2.Distance(GlobalOf(_work.Position), before) < 1e-4f)
                {
                    break;
                }
            }

            if (clean)
            {
                Commit(_work, _scratchFrames, 0, _scratchFrames.Count);
                (_forward, _turn) = (f, t);
            }
        }

        var short_ = !_forward && _turn == 0 && MetFrames == 0 && _frames.Count > 0 && Vector2.Distance(GlobalOf(Trunk.Position), _request!.Rest) <= ShortOfSpotMetres;
        End = short_ ? PilotEnd.StoppedShort : PilotEnd.Declined;
        Why = why;
        Trace?.Invoke($"{(short_ ? "stopped short" : "declined")}: {why}; frames={_frames.Count} ghost_steps={GhostSteps}");
    }

    private void Offer(in Candidate candidate, ref int count)
    {
        var at = count;
        while (at > 0 && _top[at - 1].Reach < candidate.Reach)
        {
            at--;
        }

        if (at >= _top.Length)
        {
            return;
        }

        var last = Math.Min(count, _top.Length - 1);
        for (var i = last; i > at; i--)
        {
            _top[i] = _top[i - 1];
        }

        _top[at] = candidate;
        count = Math.Min(count + 1, _top.Length);
    }

    /// <summary>Whether a ghost stands where the runner ends the run: within the arrival radius, and for an indoor goal on its floor.</summary>
    private bool Arrived(GhostBody ghost, float extra = 0f)
    {
        var request = _request!;
        return Vector2.Distance(GlobalOf(ghost.Position), request.Arrive) <= request.ArriveRadius + extra
            && (float.IsNaN(request.ArriveHeight) || MathF.Abs(HeightOf(ghost) - request.ArriveHeight) <= NavRunner.ArrivalHeightMetres);
    }

    /// <summary>How far <paramref name="p"/> is from the segment from <paramref name="a"/> to <paramref name="b"/>.</summary>
    private static float Off(Vector2 a, Vector2 b, Vector2 p)
    {
        var ab = b - a;
        var length = ab.LengthSquared();
        var t = length < 1e-8f ? 0f : Math.Clamp(Vector2.Dot(p - a, ab) / length, 0f, 1f);
        return Vector2.Distance(p, a + (ab * t));
    }

    /// <summary>
    /// How near <see cref="PilotRequest.Rest"/> the straight run of <paramref name="ghost"/> passes, from <paramref name="at"/> where it arrived: the run goes
    /// on while it nears the spot. No more than the arrival radius. The ghost is run on.
    /// </summary>
    private float NearestPass(GhostBody ghost, bool forward, int turn, Vector2 at)
    {
        var request = _request!;
        var nearest = Vector2.Distance(at, request.Rest);
        var (f, t) = (forward, turn);
        for (var u = 0; u < StopSearchUpdates; u++)
        {
            if (!AdvanceUpdate(ghost, ref f, ref t, true, 0, null))
            {
                break;
            }

            var next = GlobalOf(ghost.Position);
            var off = Off(at, next, request.Rest);
            if (off < nearest)
            {
                nearest = off;
            }

            if (Vector2.Distance(next, request.Rest) > Vector2.Distance(at, request.Rest))
            {
                break; // past its nearest
            }

            at = next;
        }

        return MathF.Min(nearest, request.ArriveRadius);
    }

    /// <summary>The arc at the line's end.</summary>
    private float LineEnd => _s[_segments - 1] + _l[_segments - 1];

    /// <summary>The most a run that does not reach the goal is worth: the line's end less the arrival radius (a run to the line's end that misses the goal has to come back).</summary>
    private float MissReach => LineEnd - _request!.ArriveRadius;

    /// <summary>The reach of a run that gets to the goal: past the line's end by <see cref="GoalBonusMetres"/>, so it beats any that does not.</summary>
    private float GoalReach() => _s[_segments - 1] + _l[_segments - 1] + GoalBonusMetres;

    /// <summary>
    /// Whether a run stops being good at an update: outside the band there (<see cref="Allowed"/>) and no nearer the line than the update before. A run outside
    /// the band that is coming back to the line is still good: a turn ends where it ends, a stop is made where it is made, and the line is met after it.
    /// </summary>
    private bool Leaves(float distance, float before, float arc) => distance > Allowed(arc) && distance > before - 1e-3f;

    /// <summary>
    /// How far off the line a run may be at <paramref name="arc"/>: the band; near a bend of the line
    /// (and in a plan's first metres, and the first after a turn in place) <see cref="OffLineMetres"/>, since a turn on the run cuts the corner and only the ghost
    /// knows what stands there.
    /// </summary>
    private float Allowed(float arc)
    {
        // On a tight retry stay close to the planned
        // line through the bend instead of cutting it at running clearance.
        if (_walkCorner.HasValue && MathF.Abs(arc - _walkArc) <= NavRunner.WalkNearDoorwayMetres)
        {
            return NavRunner.DoorwayPassMetres;
        }

        if (arc <= _startZone)
        {
            return OffLineMetres;
        }

        for (var j = 1; j < _segments; j++)
        {
            if (_zone[j] > 0f && MathF.Abs(arc - _s[j]) <= _zone[j])
            {
                return OffLineMetres;
            }
        }

        return _request!.Band;
    }

    private void BuildLine(Vector2 body, float bodyZ, IReadOnlyList<Vector3> line)
    {
        var count = Math.Max(line.Count, 1);
        if (_a.Length < count)
        {
            _a = new Vector2[count];
            _d = new Vector2[count];
            _l = new float[count];
            _s = new float[count];
            _b = new double[count];
            _z0 = new float[count];
            _z1 = new float[count];
            _zone = new float[count];
        }

        _segments = 0;
        _walkArc = float.NaN;
        var from = body;
        var fromZ = bodyZ;
        var arc = 0f;
        for (var i = 0; i < line.Count; i++)
        {
            var to = new Vector2(line[i].X, line[i].Y);
            var length = Vector2.Distance(from, to);
            if (length < 0.05f && i < count - 1)
            {
                continue;
            }

            length = MathF.Max(length, 1e-3f);
            _a[_segments] = from;
            _d[_segments] = (to - from) / length;
            _l[_segments] = length;
            _s[_segments] = arc;
            _b[_segments] = Math.Atan2(to.X - from.X, to.Y - from.Y);
            _z0[_segments] = fromZ;
            _z1[_segments] = line[i].Z;
            arc += length;
            if (_walkCorner == line[i])
            {
                _walkArc = arc;
            }

            from = to;
            fromZ = line[i].Z;
            _segments++;
        }

        if (_segments == 0)
        {
            _a[0] = body;
            _d[0] = Vector2.UnitY;
            _l[0] = 1e-3f;
            _s[0] = 0f;
            _b[0] = 0.0;
            _z0[0] = _z1[0] = bodyZ;
            _segments = 1;
        }

        // Each bend's wide band: as far either side of its vertex as a turn on the run at the top speed takes to make it, and a metre.
        var radius = _topSpeed / (float)(NavRunner.PredictTurnDegreesPerSecond * (Math.PI / 180.0));
        _zone[0] = 0f;
        for (var j = 1; j < _segments; j++)
        {
            var bend = Math.Abs(Normalize((_b[j] - _b[j - 1]) * (180.0 / Math.PI)));
            _zone[j] = bend >= BendDegrees ? MathF.Min(6f, (radius * MathF.Tan((float)(Math.Min(bend, 150.0) * (Math.PI / 360.0)))) + 1f) : 0f;
        }
    }

    /// <summary>
    /// How far a point is from the line, searched forward from <paramref name="segment"/> (a track follows the line a leg at a time). <paramref name="z"/> is the
    /// height of the point, and comes back as the height of the line there: a leg more than <see cref="NavRunner.ArrivalHeightMetres"/> above or below the point is
    /// far (a ramp that turns back under itself has two legs at one place seen from above). A leg with an end that carries no height (NaN: a vertex on the
    /// land) is measured seen from above only, and leaves <paramref name="z"/> as it is.
    /// </summary>
    private float Project(Vector2 point, ref float z, ref int segment, out float arc)
    {
        var best = float.MaxValue;
        var bestFlat = 0f;
        var bestIndex = segment;
        var bestT = 0f;
        var bestZ = z;
        for (var i = segment; i < Math.Min(_segments, segment + NavRunner.PredictSegmentReach + 1); i++)
        {
            var t = Math.Clamp(Vector2.Dot(point - _a[i], _d[i]), 0f, _l[i]);
            var flat = Vector2.DistanceSquared(point, _a[i] + (_d[i] * t));
            var lineZ = _z0[i] + ((_z1[i] - _z0[i]) * (t / _l[i]));
            var dz = z - lineZ;
            var d = flat + (MathF.Abs(dz) > NavRunner.ArrivalHeightMetres ? dz * dz * 4f : 0f);
            if (d < best - 1e-6f)
            {
                best = d;
                bestFlat = flat;
                bestIndex = i;
                bestT = t;
                bestZ = float.IsNaN(lineZ) ? z : lineZ;
            }
        }

        segment = bestIndex;
        arc = _s[bestIndex] + bestT;
        z = bestZ;
        return MathF.Sqrt(best);
    }

    /// <summary>A ghost on the line: how far it is from it, and its arc.</summary>
    private float Project(GhostBody ghost, ref int segment, out float arc)
    {
        var z = HeightOf(ghost);
        return Project(GlobalOf(ghost.Position), ref z, ref segment, out arc);
    }

    private float ArcOf(GhostBody ghost, ref int segment)
    {
        Project(ghost, ref segment, out var arc);
        return arc;
    }

    private Vector2 PointAt(float arc)
    {
        for (var i = 0; i < _segments; i++)
        {
            if (arc <= _s[i] + _l[i] || i == _segments - 1)
            {
                return _a[i] + (_d[i] * Math.Clamp(arc - _s[i], 0f, _l[i]));
            }
        }

        return _a[0];
    }

    /// <summary>An angle in degrees brought into (-180, 180].</summary>
    private static double Normalize(double degrees)
    {
        degrees %= 360.0;
        return degrees > 180.0 ? degrees - 360.0 : degrees <= -180.0 ? degrees + 360.0 : degrees;
    }

    private static Vector2 GlobalOf(in CellFrame position) => NavMap.FromCellFrame(position).Global;

    private static float HeightOf(GhostBody ghost) => NavMap.FromCellFrame(ghost.Position).Z;

    private static double HeadingOf(GhostBody ghost) => RetailFrames.GetHeading(ghost.Position.Frame);

    private static float SpeedOf(GhostBody ghost)
    {
        var v = ghost.Physics.CachedVelocity;
        return new Vector2(v.X, v.Y).Length();
    }

    /// <summary>A probe update: where the body is at its end, the frames it took, and its place along the line.</summary>
    private readonly record struct Update(Vector2 At, double Heading, int FirstFrame, int FrameCount, float Moved, int Segment, float Arc);

    /// <summary>A turn: pressed after probe update <see cref="K"/>, to <see cref="Side"/>, held <see cref="N"/> updates; and how far along the line its straight line gets.</summary>
    private readonly record struct Candidate(int K, int Side, int N, float Reach);
}
