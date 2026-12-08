using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Data.Animation;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>
/// Turning on the run (the owner asked on 2026-11-21 for the stops to turn and the stop-start walking to go; session 128, docs/wayfinding.md "Turning on the run"). Opt-in, off by default
/// (<see cref="NavRunnerOptions.TurnOnTheRun"/>, <see cref="NavRunnerOptions.CornerArcs"/>, <see cref="NavRunnerOptions.HoldRunKey"/>, <see cref="NavRunnerOptions.RunThroughDoors"/>: on, the walk bench's stops fell a fifth but
/// its rungs and swings rose and walk tests failed, docs/session.md section 128). With them on, a running body in a dungeon's rooms that must turn more than <see cref="TurnInPlaceDegrees"/> keeps forward held where the arc
/// the turn sweeps is clear, and D134's indoor corner is run round on the arc tangent to both its legs where that arc is clear; only where the arc is blocked does the body let forward go and turn in place. The arc is the body's own: its run speed (the speed now and
/// <see cref="INavBody.RunSpeed"/>, retail's <c>get_max_speed</c>) and its turn rate at a run (measured from its own turns, <see cref="NotePredictMotion"/>; retail turns 1.5 times faster at a run,
/// <see cref="MotionInterpreter.RunTurnFactor"/>), after the physics update the key waits for. It is swept at the body's radius against the walls the planner knows (the route's cells), the statics its room plans go
/// round, and the physics (<see cref="Lifestone.Data.Physics.World.PhysicsWorld.SweepViewer"/>); outdoors on the land map at the straight run's clearance. Not retail: a person turns on the run where there is room.
/// </summary>
public sealed partial class NavRunner
{
    /// <summary>The most points one swept arc holds (one every <see cref="IndoorLineSampleMetres"/>): past it the arc is too long to be one turn and is not clear.</summary>
    private const int ArcPointsMax = 128;

    private readonly Vector3[] _arcPoints = new Vector3[ArcPointsMax];

    // The ordinary steering's arc turn under way: the key it was cleared for, and the verdict (cleared once a turn: the arc ahead is the rest of the same arc).
    private NavRoute? _arcRoute;
    private int _arcAim = -1;
    private int _arcSide;
    private bool _arcClear;

    /// <summary>The arc corner under way (<see cref="StepCorner"/>'s state 3): forward held, the turn key held to the next leg's heading.</summary>
    private bool _cornerArcing;

    /// <summary>The arc of the corner under way was swept and refused: the corner is stood and turned (D134).</summary>
    private bool _cornerArcRefused;

    private double _cornerArcFrom;

    /// <summary>The corner last ended was run round on its arc (<see cref="Steer"/> passes the vertices it ran inside of).</summary>
    private bool _cornerArcEnded;

    /// <summary>Why the last arc was refused (the log's <c>why=</c>).</summary>
    private string _arcWhy = string.Empty;

    /// <summary>
    /// The ordinary steering's turn on the run (<see cref="Steer"/>): whether a running body (forward held), its heading <paramref name="error"/> degrees off the bearing to <paramref name="aim"/>, past the stand
    /// limit, keeps forward held: the arc to the aim clear (<see cref="RunArcClear"/>), cleared once a turn (route, aimed vertex and side) and logged.
    /// </summary>
    private bool ArcTurnHolds(NavRoute route, in CellFrame position, int next, NavPoint aim, double error)
    {
        if (!Options.TurnOnTheRun)
        {
            return false;
        }

        var side = Math.Sign(error);
        if (!ReferenceEquals(route, _arcRoute) || _arcAim != _aimVertex || _arcSide != side)
        {
            _arcRoute = route;
            _arcAim = _aimVertex;
            _arcSide = side;
            var waypoints = _path!.Waypoints;
            var local = aim.Global - NavPoint.BlockOrigin(position.CellId & 0xFFFF0000u);
            _arcClear = RunArcClear(position, new Vector3(local.X, local.Y, aim.Z), double.NaN, Math.Max(0, next - 1), Math.Min(waypoints.Count - 1, _aimVertex + 1));
            if (_arcClear)
            {
                ArcTurns++;
            }

            _log.Info(
                LogCategory,
                _arcClear ? "a turn on the run: the arc is clear" : "a turn in place: the arc a turn on the run would sweep is blocked",
                new LogField("name", Options.Name),
                new LogField("error_deg", Math.Abs(error).ToString("F0", CultureInfo.InvariantCulture)),
                new LogField("speed_mps", ArcSpeed().ToString("F2", CultureInfo.InvariantCulture)),
                new LogField("run_turn_dps", _pRunRate.ToString("F0", CultureInfo.InvariantCulture)),
                new LogField("why", _arcClear ? "clear" : _arcWhy),
                new LogField("at", position.ToString()));
        }

        return _arcClear;
    }

    /// <summary>The arc turn's key forgotten (the turn done, or a stand): the next turn past the limit is swept again.</summary>
    private void EndArcTurn()
    {
        _arcRoute = null;
        _arcAim = -1;
        _arcSide = 0;
        _arcClear = false;
    }

    private bool _optionsOffNoted;

    /// <summary>
    /// The two of section 128's options still off by default, named once a runner at its first <see cref="Start"/> (the loud TODOs of docs/session.md section 193): D134's corners stand and turn
    /// (<c>TODO(m6-arc-walk-tests)</c>), and the doorway's walk is chosen afresh each frame (<c>TODO(m6-run-key-settle)</c>).
    /// </summary>
    private void NoteOptionsOff()
    {
        if (_optionsOffNoted)
        {
            return;
        }

        _optionsOffNoted = true;
        if (!Options.CornerArcs)
        {
            _log.Info(LogCategory, "TODO(m6-arc-walk-tests): D134's corners are stood and turned: the corner arcs are off by default until the walk tests pass with them (docs/session.md section 193)", new LogField("name", Options.Name));
        }

        if (!Options.HoldRunKey)
        {
            _log.Info(LogCategory, "TODO(m6-run-key-settle): the doorway's walk is chosen each frame: the held run key is off by default until its hold is timed by the body's own response (docs/session.md section 193)", new LogField("name", Options.Name));
        }
    }

    /// <summary>Whether <paramref name="here"/> is in the walk zone before the stop (<see cref="WalkZoneMetres"/>): walked, the body turns at the walk's rate, not the run's, so no arc is run there (section 193).</summary>
    private bool InStopWalkZone(NavPoint here) => Options.Stop && _goal is { } goal && here.HorizontalDistance(goal.Point) <= WalkZoneMetres(goal.StopTolerance, _speed, _frameSeconds);

    /// <summary>The arc corner's turning side (+1 right, -1 left), fixed when it begins.</summary>
    private int _cornerArcSide;

    /// <summary>Whether the arc corner's turn key is held this step (<see cref="StepCorner"/>'s state 3).</summary>
    private bool _cornerArcHold;

    /// <summary>
    /// D134's corner on an arc (<see cref="StepCorner"/>): whether the body, running towards the corner's point along the leg before it, may begin the corner's turn now and run it round. Section 193: the trigger is
    /// where a turn begun now lands on the next leg's line (<see cref="ArcLanding"/>), from where the body is and the way it faces, at its speed between its own physics moves (<see cref="ArcSpeed"/>) and its measured
    /// run turn rate, after the update the key waits for. Session 128's trigger, r tan(θ/2) before the corner's point along the snapped leg, assumed the body on that leg's line and facing along it: the
    /// approach holds the line only within <see cref="CornerApproachDeadBandDegrees"/>, so the arcs landed up to 1.15 m off the next leg's line (the walk bench's Tusker Abode), and the turn back onto it was
    /// a reversal. There the arc to the next leg's heading, and the straight run along that heading to the corner's last vertex and on to the one after, is swept (<see cref="RunArcClear"/>); clear, the corner is run round
    /// (state 3, <see cref="ArcCorners"/>, logged); blocked, or with its landing already more than <see cref="TrackReleaseMetres"/> past the line when it falls due, it is refused once and the body stands and turns at the point
    /// as before (logged).
    /// </summary>
    /// <returns>True when the arc begins now.</returns>
    private bool CornerArcBegins(in CellFrame position, NavPoint here, int next)
    {
        if (_cornerArcRefused || !_forward || !Options.CornerArcs || InStopWalkZone(here))
        {
            return false;
        }

        double heading = RetailFrames.GetHeading(position.Frame);
        var left = Normalize(_cornerHeading - heading);
        var cornerSide = Math.Sign(Normalize(_cornerHeading - Bearing(Vector2.Zero, _cornerIn)));
        if (Math.Sign(left) != cornerSide || cornerSide == 0)
        {
            return false; // facing past the next leg's heading already: no arc of the corner's own turn lands on it
        }

        // The arc's press keeps the turn key's own rule (TurnKeyMinSeconds, which the arc's later presses may pass): with the other side's key held, or let go less than that ago, the press would be a flip
        // (section 193: the den's stepped corridors ran arc into arc, a flip each, 50 in its walk at Run 273), so the arc begins once the other side has been up that long, and its landing is the landing then.
        var wait = _turn == -cornerSide ? TurnKeyMinSeconds : _releasedTurn == -cornerSide ? Math.Max(0.0, TurnKeyMinSeconds - (_lastTime - _turnReleasedAt)) : 0.0;
        var speed = ArcSpeed();
        var rate = Math.Max(_pRunRate, 1.0);
        var latency = ArcLatencySeconds();
        var landing = ArcLanding(here.Global, heading, _cornerHeading, cornerSide, speed, rate, latency + wait);
        var shortMetres = ArcShort(landing);
        var due = 0.5 * speed * Math.Clamp(_pUpdate, 1.0 / 60.0, 0.1) * Math.Abs(Math.Sin(left * (Math.PI / 180.0))); // half an update's travel of the landing: the begin falls within a physics update of the tangent point
        if (shortMetres > due)
        {
            return false;
        }

        var late = shortMetres < -TrackReleaseMetres; // looked at too late, or the landing jumped past the line in one step (a body gathering speed after a stop, or turning on its approach): no arc lands near the line
        if (!late && wait > 0.0)
        {
            return false; // due once the other side's key has been up TurnKeyMinSeconds
        }
        var waypoints = _path!.Waypoints;
        var after = Math.Min(waypoints.Count - 1, _cornerLast + 1);
        var end = _route!.Vertices[after].Global - NavPoint.BlockOrigin(position.CellId & 0xFFFF0000u);
        var clear = !late && RunArcClear(position, new Vector3(end.X, end.Y, _route.Vertices[after].Z), _cornerHeading, Math.Max(0, next - 1), after);
        _log.Info(
            LogCategory,
            clear ? "a corner run round on its arc (D134 on the run)" : "a corner stood and turned: its arc on the run is blocked (D134)",
            new LogField("name", Options.Name),
            new LogField("turn_deg", Math.Abs(left).ToString("F0", CultureInfo.InvariantCulture)),
            new LogField("radius_m", (speed / (rate * (Math.PI / 180.0))).ToString("F2", CultureInfo.InvariantCulture)),
            new LogField("speed_mps", speed.ToString("F2", CultureInfo.InvariantCulture)),
            new LogField("run_turn_dps", rate.ToString("F0", CultureInfo.InvariantCulture)),
            new LogField("landing_short_m", shortMetres.ToString("F2", CultureInfo.InvariantCulture)),
            new LogField("why", clear ? "clear" : late ? "late" : _arcWhy),
            new LogField("at", position.ToString()));
        if (!clear)
        {
            _cornerArcRefused = true;
            return false;
        }

        ArcCorners++;
        _cornerArcing = true;
        _cornerArcSide = cornerSide;
        _cornerArcHold = true;
        _cornerArcFrom = _lastTime;
        return true;
    }

    /// <summary>The arc corner done (<see cref="StepCorner"/>): where it landed against the next leg's line is logged (report-only, the check after), and <see cref="Steer"/> passes the vertices it ran inside of.</summary>
    private void EndCornerArc(NavPoint here, double left)
    {
        _cornerActive = false;
        _cornerArcing = false;
        _cornerArcHold = false;
        _cornerArcEnded = true;
        _log.Info(
            LogCategory,
            "a corner's arc ended (report-only)",
            new LogField("name", Options.Name),
            new LogField("off_line_m", ArcShort(here.Global).ToString("F2", CultureInfo.InvariantCulture)),
            new LogField("heading_left_deg", left.ToString("F1", CultureInfo.InvariantCulture)),
            new LogField("arc_s", (_lastTime - _cornerArcFrom).ToString("F2", CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// The body's speed for an arc, in metres a second: its speed over the ground between its own physics moves (the predictive steering's measure, <see cref="NotePredictMotion"/>). Section 193: the per-frame
    /// speed (<see cref="_speed"/>) read 9.72 m/s where the body ran 7.83 between its moves at the Facility Hub (the walk bench at 60 frames a second over the 30 Hz physics, <see cref="PhysicsGlobals.MinQuantum"/>),
    /// which put the arcs' radius a quarter too wide and their begin early.
    /// </summary>
    private float ArcSpeed() => _pSpeed > 0.1f ? _pSpeed : MathF.Max(_speed, 0f);

    /// <summary>
    /// Where a body at <paramref name="from"/> (global), facing <paramref name="heading"/>, runs onto the heading <paramref name="finalHeading"/> by a turn on the run: straight on for <paramref name="latency"/> seconds
    /// (the update the key waits for), then round a circle of radius speed over rate on <paramref name="side"/> until it faces <paramref name="finalHeading"/>. Retail's turn at a run: its rate is constant while the key
    /// is held, the forward speed unchanged (<see cref="MotionInterpreter.RunTurnFactor"/>).
    /// </summary>
    private static Vector2 ArcLanding(Vector2 from, double heading, double finalHeading, int side, float speed, double rateDegrees, double latency)
    {
        var start = from + (Direction(heading) * (float)(speed * latency));
        var radius = (float)(speed / (Math.Max(rateDegrees, 1.0) * (Math.PI / 180.0)));
        var centre = start + (Direction(heading + (90.0 * side)) * radius);
        return centre - (Direction(finalHeading + (90.0 * side)) * radius);
    }

    /// <summary>How far <paramref name="point"/> (global) lies off the corner's next leg's line on the side the body came from, in metres: positive short of it (the arc turned too soon), negative past it.</summary>
    private float ArcShort(Vector2 point)
    {
        var along = Direction(_cornerHeading);
        var from = Math.Sign(Cross(along, -_cornerIn));
        return from * Cross(along, point - _cornerPoint);
    }

    private static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);

    /// <summary>
    /// How long a change of the run key is held before it may change back, in seconds: the time the body's speed takes to settle to the new pace, three time constants of its ramp
    /// (<see cref="SpeedRampSeconds"/>, fitted to the walker's speed after a key; within 5 per cent of the new pace). A walk shorter than this never slows the body to a walk: it only flickers the key.
    /// </summary>
    public const double RunKeyHoldSeconds = 3.0 * SpeedRampSeconds;

    private double _doorwayWalkFrom = double.NegativeInfinity;

    // The building doors whose straight line the physics confirmed (RunsThroughBuildingDoor), per path: 0 not yet swept, 1 clear, -1 not.
    private sbyte[] _doorLineChecked = new sbyte[16];

    // The same doors' run-through verdicts (DoorLineConfirmed): 0 not yet decided, 1 run through, -1 walked near.
    private sbyte[] _doorRunChecked = new sbyte[16];
    private NavPath? _doorLinePath;

    /// <summary>
    /// The doorway walk held (session 128; the sprint's runs 6, 9, 10 and 11 flickered the run key 272, 79, 61 and 8 times, back within 0.3 s, by Holtburg's shops and the Facility Hub): a walk begins at once when a
    /// doorway asks for it, and ends only after <see cref="RunKeyHoldSeconds"/> of it and only with forward held: the run key changed while forward is up glides the body on at the new pace with no forward key
    /// (docs/wayfinding.md; a held walk let go in a turn in place ran a building's short walk into a rung).
    /// </summary>
    /// <returns>Whether the body walks for a doorway this step.</returns>
    private bool HeldDoorwayWalk(bool wanted, bool forward)
    {
        if (wanted == _doorwayWalk || (!wanted && !forward))
        {
            return _doorwayWalk || wanted;
        }

        if (wanted)
        {
            // A walk begins at once, also where the zone left is shorter than the settling time: a walk begun only when forward goes up for a stand changes the run key with forward up, and the
            // physics glides the body on at a walk with no forward key (docs/wayfinding.md, the run key changed as forward goes up; the Facility Hub's drop to the Blackmire portal had a wall frame).
            _doorwayWalkFrom = _lastTime;
            return true;
        }

        return _lastTime - _doorwayWalkFrom < RunKeyHoldSeconds;
    }

    /// <summary>
    /// Session 128: whether the body runs through a building's door, doorway vertex <paramref name="i"/>, instead of the thin-doorway walk (<see cref="WalkNearDoorwayMetres"/> each side, which walked 650 s of the sprint's
    /// run 6 by Holtburg's shops): where the plan's line through it is straight and the physics confirmed it (<see cref="DoorLineConfirmed"/>), and the body runs on that line, its heading's line passing the doorway
    /// within <see cref="DoorwayPassMetres"/> while it is before it (<see cref="Passes"/>); past the doorway it runs on. Without a <see cref="RouteConfirmer"/> it walks, as before.
    /// </summary>
    private bool RunsThroughBuildingDoor(NavRoute route, NavPoint here, in CellFrame position, float s, int i)
    {
        if (!DoorLineConfirmed(route, i))
        {
            return false;
        }

        return s >= route.ArcLengthAt(i) || Passes(here, position, route.Vertices[i], DoorwayPassMetres);
    }

    /// <summary>
    /// Whether the body runs through building doorway vertex <paramref name="i"/> (<see cref="RunsThroughBuildingDoor"/>): its line is straight and confirmed (<see cref="DoorLineStraight"/>), and the next place along the
    /// route where the body walks again (a doorway it walks near, or the stop) lies far enough on that a body that had walked through this door would have run up to its top speed before it anyway
    /// (<see cref="DoorRunSettleMetres"/>). Section 193: Thelnoth's cellar 0xA9B40111 from Holtburg's lifestone ran through its inner door 0x0115 and reached the cellar's door, which it walks near, still at a run
    /// (the run key's walk reaches the body's pace only once its motion's queued links play out), and climbed two rungs on its jamb (<c>NavRunnerDatTests</c>). Logged once a path.
    /// </summary>
    private bool DoorLineConfirmed(NavRoute route, int i)
    {
        var waypoints = _path!.Waypoints;
        if (_confirmer is null || i < 1 || i + 1 >= waypoints.Count)
        {
            return false;
        }

        ResetDoorLines(waypoints.Count);
        if (_doorRunChecked[i] != 0)
        {
            return _doorRunChecked[i] > 0;
        }

        var straight = DoorLineStraight(route, i);
        var walkAgain = -1;
        if (straight)
        {
            var settle = DoorRunSettleMetres();
            for (var k = i + 1; k < waypoints.Count && route.ArcLengthAt(k) - route.ArcLengthAt(i) < settle; k++)
            {
                if (k == waypoints.Count - 1 ? Options.Stop : waypoints[k].Doorway && !RunsThroughDoorway(route, k) && (k + 1 >= waypoints.Count || !DoorLineStraight(route, k)))
                {
                    walkAgain = k;
                    break;
                }
            }
        }

        var ok = straight && walkAgain < 0;
        _doorRunChecked[i] = (sbyte)(ok ? 1 : -1);
        _log.Info(
            LogCategory,
            ok ? "a building's door on a straight confirmed line: run through"
                : straight ? "a building's door: walked near (the body walks again too soon after it to run through it)"
                : "a building's door: walked near (its line is not straight, or the physics stops it)",
            new LogField("name", Options.Name),
            new LogField("doorway", i),
            new LogField("walks_again_at", walkAgain),
            new LogField("at", waypoints[i].At.ToString()));
        return ok;
    }

    /// <summary>
    /// How far on from a building's door the body must next walk for a run through it to be no faster there than the walk through it it replaces, in metres: the walk's zone each side of the door and the next
    /// place's zone before it (<see cref="WalkNearDoorwayMetres"/> twice), and the run up from a walk to the body's top run speed (<see cref="INavBody.RunSpeed"/>) over the run key's settling time
    /// (<see cref="RunKeyHoldSeconds"/>).
    /// </summary>
    private float DoorRunSettleMetres() => (2f * WalkNearDoorwayMetres) + (float)(PredictTop() * RunKeyHoldSeconds);

    private void ResetDoorLines(int count)
    {
        if (ReferenceEquals(_doorLinePath, _path) && _doorLineChecked.Length >= count)
        {
            return;
        }

        _doorLinePath = _path;
        if (_doorLineChecked.Length < count)
        {
            _doorLineChecked = new sbyte[Math.Max(count, _doorLineChecked.Length * 2)];
            _doorRunChecked = new sbyte[_doorLineChecked.Length];
        }

        Array.Clear(_doorLineChecked);
        Array.Clear(_doorRunChecked);
    }

    /// <summary>
    /// Whether the plan's line through doorway vertex <paramref name="i"/> is straight and confirmed: the line from the waypoint before it to the waypoint after it passes the doorway within
    /// <see cref="DoorwayPassMetres"/>, and a sphere of the body's radius swept along it <see cref="IndoorLineLiftMetres"/> above the floor (the room sweep's transition,
    /// <see cref="Lifestone.Data.Physics.World.PhysicsWorld.SweepViewer"/>) is not stopped. Swept once a path. Allocates nothing after the first path.
    /// </summary>
    private bool DoorLineStraight(NavRoute route, int i)
    {
        var waypoints = _path!.Waypoints;
        if (_confirmer is null || i < 1 || i + 1 >= waypoints.Count)
        {
            return false;
        }

        ResetDoorLines(waypoints.Count);
        if (_doorLineChecked[i] != 0)
        {
            return _doorLineChecked[i] > 0;
        }

        var ok = SegmentDistance(route.Vertices[i].Global, route.Vertices[i - 1].Global, route.Vertices[i + 1].Global) <= DoorwayPassMetres;
        if (ok)
        {
            var lift = new Vector3(0f, 0f, IndoorLineLiftMetres);
            var a = waypoints[i - 1].At;
            var b = waypoints[i + 1].At;
            ok = !_confirmer.World.SweepViewer(new CellFrame(a.CellId, new AcFrame(a.Origin + lift, Quaternion.Identity)), new CellFrame(b.CellId, new AcFrame(b.Origin + lift, Quaternion.Identity)), NavCreatures.PlayerRadiusMetres).Blocked;
        }

        _doorLineChecked[i] = (sbyte)(ok ? 1 : -1);
        return ok;
    }

    /// <summary>The time from a key's press to the turn it asks for: the physics update under way, and one more when the host's keys wait an update (the predictive steering's measure, <see cref="NotePredictMotion"/>).</summary>
    private double ArcLatencySeconds() => Math.Clamp(_pUpdate, 1.0 / 60.0, 0.1) * (_pDelay >= 0.5 ? 2.0 : 1.0);

    /// <summary>
    /// Whether a turn on the run, begun now with forward held, is clear. The body runs on at a speed and turns at its run turn rate (<see cref="_pRunRate"/>, measured from its own turns at a run) after
    /// <see cref="ArcLatencySeconds"/> straight on, every <see cref="CurveStepSeconds"/>, towards <paramref name="finalHeading"/> (or, when it is NaN, the bearing of <paramref name="target"/> from where it is then),
    /// until its heading is within the turn key's release; then it runs straight: to <paramref name="target"/>, or along <paramref name="finalHeading"/> as far as <paramref name="target"/>'s foot on that line. The
    /// track is played at the speed now and at the top run speed (a body still gathering speed swings wider); each is swept at the body's radius: indoors inside the body's cell and the route's cells from
    /// <paramref name="behind"/> to <paramref name="to"/> (<see cref="SweepInRouteCells"/>), out of the statics the room plans go round (<see cref="CellRoutePlanner.InStatic"/>) and, with a
    /// <see cref="RouteConfirmer"/>, through the physics; outdoors on the land map at the straight run's clearance (<see cref="PathPlanner.StraightenMinClearance"/>), off water, slopes and steep edges and the
    /// run's scars. A target the turn never faces (inside the turning circle: the body circles it) is not clear. <paramref name="target"/> is landblock-local to the body's landblock. Allocates nothing.
    /// </summary>
    private bool RunArcClear(in CellFrame position, Vector3 target, double finalHeading, int behind, int to)
    {
        _arcWhy = string.Empty;
        var outdoors = LandDefs.IsOutdoorCell(position.CellId);
        if (outdoors ? _paths.Map is null : _rooms is null)
        {
            _arcWhy = "no-map";
            return false;
        }

        if (!outdoors && _confirmer is null)
        {
            _arcWhy = "no-physics"; // the cells alone cannot see a wall between two rooms of the route (a sample each side of it lies in a room): indoors an arc needs the physics' sweep
            return false;
        }

        if (outdoors || !_dungeonRooms)
        {
            // In a dungeon's rooms only. A building's rooms hold furniture the cells and the chest-high sweep do not show, as D134 found for its corners, and an arc on the land before Renald's door carried
            // her up onto his counter (VendorStopConfirmDatTests, z 94.54 over the floor's 94.00): there the turns stand and turn as before.
            _arcWhy = outdoors ? "land" : "building";
            return false;
        }

        var top = _body.RunSpeed is var run && run > 0f && !float.IsNaN(run) ? run : PredictTop();
        var now = ArcSpeed();
        if (!ArcTrackClear(position, now, target, finalHeading, behind, to, outdoors))
        {
            _arcWhy = "speed-now:" + _arcWhy;
            return false;
        }

        if (top > now + 0.1f && !ArcTrackClear(position, top, target, finalHeading, behind, to, outdoors))
        {
            _arcWhy = "top-speed:" + _arcWhy;
            return false;
        }

        return true;
    }

    /// <summary><see cref="RunArcClear"/> at one speed.</summary>
    private bool ArcTrackClear(in CellFrame position, float speed, Vector3 target, double finalHeading, int behind, int to, bool outdoors)
    {
        var rate = Math.Max(_pRunRate, 1.0);
        var latency = ArcLatencySeconds();
        var release = Math.Max(TurnReleaseDegrees, rate * PhysicsGlobals.MinQuantum * TurnReleaseQuanta);
        var limit = latency + (360.0 / rate);
        var p = new Vector2(position.Origin.X, position.Origin.Y);
        var flat = new Vector2(target.X, target.Y);
        double heading = RetailFrames.GetHeading(position.Frame);
        var z0 = position.Origin.Z;
        var count = 0;
        _arcPoints[count++] = position.Origin;
        var last = p;
        var t = 0.0;
        while (true)
        {
            var want = double.IsNaN(finalHeading) ? Bearing(p, flat) : finalHeading;
            var error = Normalize(want - heading);
            if (t >= latency)
            {
                if (Math.Abs(error) <= release)
                {
                    break;
                }

                heading += Math.Sign(error) * Math.Min(Math.Abs(error), rate * CurveStepSeconds);
            }

            p += Direction(heading) * (float)(speed * CurveStepSeconds);
            t += CurveStepSeconds;
            if (t > limit)
            {
                _arcWhy = "circles"; // the target lies inside the turning circle
                return false;
            }

            if (double.IsNaN(finalHeading) && Vector2.Distance(p, flat) < IndoorLineSampleMetres)
            {
                break; // the turn ends at the target itself (a near aim): the arc is the whole way
            }

            if (Vector2.Distance(p, last) >= IndoorLineSampleMetres)
            {
                if (count >= ArcPointsMax - 2)
                {
                    _arcWhy = "long";
                    return false;
                }

                last = p;
                _arcPoints[count++] = new Vector3(p.X, p.Y, z0);
            }
        }

        if (count >= ArcPointsMax - 2)
        {
            _arcWhy = "long";
            return false;
        }

        _arcPoints[count++] = new Vector3(p.X, p.Y, z0);
        var end = flat;
        if (!double.IsNaN(finalHeading))
        {
            var along = Direction(finalHeading);
            end = p + (along * MathF.Max(0f, Vector2.Dot(flat - p, along)));
        }

        _arcPoints[count++] = new Vector3(end.X, end.Y, target.Z);

        // The arc keeps to the route's corridor: a point further off the route than the predictive steering lets a track stray (PredictOffRouteMetres, a metre inside the off-route replan)
        // would carry the body into a replan the turn in place never needed. It keeps clear of the kept portals (M6 7 AI) and the pressure plates' reach (M6 14), as the plan does.
        if (_route is { } route)
        {
            var origin = NavPoint.BlockOrigin(position.CellId & 0xFFFF0000u);
            var plates = _rooms?.UncrossedPlates is { } walls && (position.CellId & 0xFFFF0000u) == _rooms.LandblockId ? walls : null;
            for (var i = 1; i < count; i++)
            {
                var a = origin + new Vector2(_arcPoints[i - 1].X, _arcPoints[i - 1].Y);
                var b = origin + new Vector2(_arcPoints[i].X, _arcPoints[i].Y);
                if (route.DistanceFrom(NavPoint.FromGlobal(b, _arcPoints[i].Z)) > PredictOffRouteMetres)
                {
                    _arcWhy = string.Create(CultureInfo.InvariantCulture, $"off-route@({_arcPoints[i].X:F2},{_arcPoints[i].Y:F2})");
                    return false;
                }

                if (_keep?.FirstMeeting(a, _arcPoints[i - 1].Z, b, _arcPoints[i].Z) is { } portal)
                {
                    _arcWhy = "keep-off:" + portal.Name;
                    return false;
                }

                if (plates?.FirstMeeting(_arcPoints[i - 1], _arcPoints[i]) is not null)
                {
                    _arcWhy = string.Create(CultureInfo.InvariantCulture, $"plate@({_arcPoints[i].X:F2},{_arcPoints[i].Y:F2})");
                    return false;
                }
            }
        }

        return outdoors ? ArcClearOutdoors(position, count) : ArcClearIndoors(position, count, behind, to);
    }

    /// <summary>The swept arc (<see cref="_arcPoints"/>) indoors: the route's cells at the body's radius, the statics, the physics.</summary>
    private bool ArcClearIndoors(in CellFrame position, int count, int behind, int to)
    {
        for (var i = 1; i < count; i++)
        {
            if (!SweepInRouteCells(_arcPoints[i - 1], _arcPoints[i], behind, to, position.CellId))
            {
                _arcWhy = string.Create(CultureInfo.InvariantCulture, $"cells@({_arcPoints[i].X:F2},{_arcPoints[i].Y:F2})");
                return false;
            }
        }

        if (_rooms is not { } rooms)
        {
            return false;
        }

        if (rooms.Cells.GetCell(position.CellId) is { } bodyCell && !rooms.Planner.InStatic(bodyCell, position.Origin))
        {
            var holder = bodyCell.Id;
            var body = new Vector2(position.Origin.X, position.Origin.Y);
            for (var i = 1; i < count; i++)
            {
                var at = _arcPoints[i];
                if (Vector2.DistanceSquared(new Vector2(at.X, at.Y), body) <= PredictStaticNearMetres * PredictStaticNearMetres)
                {
                    continue; // the body's own spot: the physics took it there
                }

                if (InRouteCell(at with { Z = at.Z + CurveCellLiftMetres }, ref holder, behind, to, position.CellId) && rooms.Cells.GetCell(holder) is { } cell && rooms.Planner.InStatic(cell, at))
                {
                    _arcWhy = string.Create(CultureInfo.InvariantCulture, $"static@({at.X:F2},{at.Y:F2})");
                    return false;
                }
            }
        }

        if (_confirmer is null)
        {
            return true;
        }

        var world = _confirmer.World;
        var lift = new Vector3(0f, 0f, IndoorLineLiftMetres);
        var from = new CellFrame(position.CellId, new AcFrame(position.Origin + lift, Quaternion.Identity));
        for (var i = 2; i < count + 1; i += 2)
        {
            var k = Math.Min(i, count - 1);
            var result = world.SweepViewer(from, new CellFrame(from.CellId, new AcFrame(_arcPoints[k] + lift, Quaternion.Identity)), NavCreatures.PlayerRadiusMetres);
            if (result.Blocked)
            {
                _arcWhy = string.Create(CultureInfo.InvariantCulture, $"physics@({_arcPoints[k].X:F2},{_arcPoints[k].Y:F2})");
                return false;
            }

            from = result.Position;
            if (k == count - 1)
            {
                break;
            }
        }

        return true;
    }

    /// <summary>The swept arc outdoors: every <see cref="NavMap.SightSampleMetres"/> on the land map at the straight run's clearance, off water, slopes, steep edges and the run's scars.</summary>
    private bool ArcClearOutdoors(in CellFrame position, int count)
    {
        var map = _paths.Map!;
        var origin = NavPoint.BlockOrigin(position.CellId & 0xFFFF0000u);
        var scars = CopyScars();
        for (var i = 1; i < count; i++)
        {
            var a = origin + new Vector2(_arcPoints[i - 1].X, _arcPoints[i - 1].Y);
            var b = origin + new Vector2(_arcPoints[i].X, _arcPoints[i].Y);
            if (!map.Sight(a, b, PathPlanner.StraightenMinClearance, NavFlags.Water | NavFlags.Slope | NavFlags.SteepEdge, _scarBuffer, _scarIgnored, scars))
            {
                _arcWhy = string.Create(CultureInfo.InvariantCulture, $"land@({b.X:F2},{b.Y:F2})");
                return false;
            }
        }

        return true;
    }
}
