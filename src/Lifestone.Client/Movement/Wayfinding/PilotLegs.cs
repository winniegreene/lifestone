using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>What a leg of a route asks of her body beyond a walk.</summary>
public enum PilotLegKind : byte
{
    /// <summary>A running jump over a pit: run from the run-up for the brink with the jump bar filling, let go at the brink on a full bar.</summary>
    RunningJump,

    /// <summary>A standing long jump over pressure plates: charge the bar standing still, hold run forward, let go at the bar that clears them.</summary>
    StandingJump,

    /// <summary>A one-way drop off a brink onto a lower floor: walk to the brink, where the edge slide holds her, and hop off.</summary>
    Drop,

    /// <summary>A step through a doorway the room graph does not walk, onto ground at the sill's height.</summary>
    Step,
}

/// <summary>One leg of a route that is no walk, landblock-local (docs/wayfinding.md, "Jump and drop legs").</summary>
/// <param name="Kind">What it asks of her body.</param>
/// <param name="Name">For the logs.</param>
/// <param name="FromCell">The room she starts in.</param>
/// <param name="Start">Where she stands as the leg begins: a running jump's run-up, a standing jump's take-off, a drop's or a step's place inside the doorway.</param>
/// <param name="ToCell">The room she must stand in after it, or 0 for any room but <paramref name="FromCell"/> (a search for where a hop lands).</param>
/// <param name="Landing">Where the map's body came to rest beyond it (a running jump's aim past the far brink).</param>
public sealed record PilotLeg(PilotLegKind Kind, string Name, uint FromCell, Vector3 Start, uint ToCell, Vector3 Landing)
{
    /// <summary>A running jump's take-off, the near brink: the release is due there.</summary>
    public Vector3? Brink { get; init; }

    /// <summary>
    /// The level-ground flight the jump needs (<see cref="PitJump.NeedMetres"/>), or 0: a running jump is refused before a key when her own full-bar flight (<see cref="JumpReach"/>) is shorter; a standing jump's first touch of the
    /// ground must be at least that less <see cref="PlateJumps.MarginMetres"/> past the take-off.
    /// </summary>
    public float NeedMetres { get; init; }

    /// <summary>A drop-kind leg (a hop off a brink) that lands across a gap at the brink's own height, within the step-up: a ledge across from it.</summary>
    public bool Level { get; init; }

    /// <summary>A drop's quick search: its own heading only, and a walking hop on the lowest bar or a running jump on a full one (the maps' search for ledges across a brink).</summary>
    public bool Quick { get; init; }

    /// <summary>
    /// A running jump from a sill to a sill: the jump key goes down late, a few steps before the release, and not with the first step (docs/wayfinding.md, "Jump and drop legs"). A higher jump strikes the wall over a low doorway,
    /// and a bar that fills from the first step is as full as the run-up is long.
    /// </summary>
    public bool LateCharge { get; init; }

    /// <summary>The way she faces at the start (a horizontal direction), or null for the leg's own direction.</summary>
    public Vector2? Facing { get; init; }

    /// <summary>
    /// The leg played from where this one comes to rest, or null: a jump that lands on a ledge above the far room's floor (a window's sill) goes on with the hop off it. Planned on the same ghost after this one and played as one plan;
    /// the far room is the last leg's.
    /// </summary>
    public PilotLeg? Then { get; init; }

    /// <summary>The last leg of the chain (<see cref="Then"/>): its far room and landing are where the whole leg ends. A method: a property would print itself in the record's text.</summary>
    public PilotLeg Last() => Then?.Last() ?? this;

    /// <summary>The way the leg runs, seen from above, or null for the start's toward the landing: a jump aimed past an opening that comes to rest beyond it, off that line.</summary>
    public Vector2? Heading { get; init; }

    /// <summary>The horizontal direction of the leg: <see cref="Heading"/>, else from the start to the landing.</summary>
    public Vector2 Direction
    {
        get
        {
            var d = Heading ?? new Vector2(Landing.X - Start.X, Landing.Y - Start.Y);
            return d.LengthSquared() > 1e-8f ? Vector2.Normalize(d) : Vector2.UnitY;
        }
    }
}

/// <summary>The keys held for one physics step of a leg's plan.</summary>
/// <param name="Forward">Forward held.</param>
/// <param name="Turn">-1 left, 1 right, 0 none.</param>
/// <param name="Run">She runs, not walks; the character's run-by-default option says whether the run key is down for it (<see cref="IRunByDefaultSource"/>).</param>
/// <param name="Jump">The jump key down (its press charges the bar, its release jumps).</param>
public readonly record struct LegKeys(bool Forward, sbyte Turn, bool Run, bool Jump);

/// <summary>One physics step of a leg's plan: its keys, and the body's place after it as the ghost ran it.</summary>
/// <param name="Keys">The keys held for the step.</param>
/// <param name="After">Where the ghost was after it.</param>
public readonly record struct LegStep(LegKeys Keys, CellFrame After);

/// <summary>What the body did on a leg (<see cref="PilotLegs.Prove"/>).</summary>
/// <param name="Leg">The leg.</param>
/// <param name="Walked">True when the plan made on the ghost, played on the body, ended with her standing in the far room at its floor, every step where the plan put it.</param>
/// <param name="Why">What happened, with the numbers; the refusal's name first when not walked.</param>
/// <param name="Plan">The keys, step by step (empty when no plan was made).</param>
/// <param name="EndCell">The cell the body ended in.</param>
/// <param name="End">Where it ended, landblock-local.</param>
/// <param name="Differences">Steps of the playback where the body was not where the plan put it (1 mm, 0.05 degrees).</param>
/// <param name="FlightMetres">From the release (or the brink she left) to the first touch of the ground, seen from above; 0 without a jump.</param>
/// <param name="FallMetres">From the highest point of the leg down to where she came to rest.</param>
/// <param name="LandingSpeed">Her speed down as she touched the ground, in metres a second: the larger of the body's own and a fall from the highest point.</param>
/// <param name="FallDamage">ACE's falling damage for that landing (<see cref="FallingDamage.AtSpeed"/>).</param>
/// <param name="Bar">The jump bar at the release (0 without a jump).</param>
/// <param name="Runs">Whether she runs the leg, not walks it.</param>
public sealed record LegProof(PilotLeg Leg, bool Walked, string Why, IReadOnlyList<LegStep> Plan, uint EndCell, Vector3 End, int Differences, float FlightMetres, float FallMetres, float LandingSpeed, double FallDamage, float Bar, bool Runs)
{
    /// <summary>One line for the logs and the reports: the outcome and its numbers.</summary>
    public string Line => string.Create(
        CultureInfo.InvariantCulture,
        $"{Leg.Kind} {Leg.Name}: {(Walked ? "walked" : "refused")}: {Why}; {Plan.Count} steps planned on the ghost, {Differences} off the plan on the body; flight {FlightMetres:0.00} m, fall {FallMetres:0.0} m at {LandingSpeed:0.00} m/s, falling damage {FallDamage:0}{(Bar > 0f ? $", bar {Bar:0.00}" : string.Empty)}, {(Runs ? "running" : "walking")}; ended 0x{EndCell:X8} ({End.X:0.00}, {End.Y:0.00}, {End.Z:0.00})");
}

/// <summary>A leg's plan made on ghosts of her body (<see cref="PilotLegs.PlanOn"/>), and what its replay on a ghost did; nothing yet played on the body.</summary>
/// <param name="Leg">The leg.</param>
/// <param name="Refused">The refusal's line (its name first) when no plan lands her in the far room, else null.</param>
/// <param name="Steps">The keys, step by step, and where the ghost was after each.</param>
/// <param name="Bar">The jump bar at the release (0 without a jump).</param>
/// <param name="Runs">Whether she runs the leg, not walks it.</param>
/// <param name="End">Where the replay came to rest.</param>
/// <param name="FlightMetres">From leaving the ground to the first touch, seen from above.</param>
/// <param name="FallMetres">From the highest point down to the rest.</param>
/// <param name="LandingSpeed">Her speed down at the touch, metres a second.</param>
/// <param name="FallDamage">ACE's falling damage for that landing (<see cref="FallingDamage.AtSpeed"/>).</param>
public sealed record LegPlan(PilotLeg Leg, string? Refused, IReadOnlyList<LegStep> Steps, float Bar, bool Runs, CellFrame End, float FlightMetres, float FallMetres, float LandingSpeed, double FallDamage)
{
    /// <summary>A refused plan from where she stands.</summary>
    internal static LegPlan Refuse(PilotLeg leg, string why, in CellFrame at) => new(leg, why, [], 0f, false, at, 0f, 0f, 0f, 0);

    /// <summary>The heading she leaves on, degrees clockwise from north: her facing after the first step that holds forward (her facing at the start when none does).</summary>
    public double TakeOffHeading
    {
        get
        {
            foreach (var step in Steps)
            {
                if (step.Keys.Forward)
                {
                    return RetailFrames.GetHeading(step.After.Frame);
                }
            }

            return Steps.Count > 0 ? RetailFrames.GetHeading(Steps[0].After.Frame) : double.NaN;
        }
    }
}

/// <summary>
/// The pilot's jump and drop legs (docs/wayfinding.md, "Jump and drop legs"): a leg that is no walk is planned key by key on the ghost of her body before the first key (<see cref="GhostBody"/>, docs/physics.md section 17), then
/// the plan is played on the body, each step's place checked against the plan's, and the leg is walked only when the body ends standing in the far room at its floor. The keys are a player's: forward, the turn keys, the run key and
/// the jump key, whose press charges the bar (<c>ClientCombatSystem::CommenceJump</c>, 11.6096 0x0056BCD0) and whose release jumps with the bar's level (<c>ClientCombatSystem::DoJump</c>, 0x0056BE50). A walking or running body is
/// held at a brink by retail's edge slide (<c>CTransition::edge_slide</c>, 0x0050BEA0), so a drop is a hop off it. The jump leaves with the motion's state velocity (<c>CMotionInterp::get_leave_ground_velocity</c>, 0x00528CD0).
/// Not retail: the search and its thresholds are Lifestone's own.
/// </summary>
public static class PilotLegs
{
    /// <summary>The frame the ghost and the body tick at, in seconds (retail's 30 Hz physics gate).</summary>
    public const double FrameSeconds = 1.0 / 30.0;

    /// <summary>The heading error within which a leg's run begins, in degrees (<see cref="NavRunner.JumpAlignDegrees"/>).</summary>
    public const double AlignDegrees = NavRunner.JumpAlignDegrees;

    /// <summary>The longest a leg's turn, its run to the brink, or its flight and settle may take, each in seconds. Not retail: Lifestone's own.</summary>
    public const double PhaseSeconds = 6.0;

    /// <summary>Releases tried after the first due one when it does not land, each a step later. Not retail: Lifestone's own.</summary>
    public const int ReleaseTries = 8;

    /// <summary>The jump bar levels a drop's hop tries, lowest first (the smallest hop that lands on the floor below). Not retail: Lifestone's own.</summary>
    public static readonly float[] DropBars = [0f, 0.25f, 0.5f, 0.75f, 1f];

    /// <summary>The headings a drop's hop tries, in degrees off the leg's own direction, its own first: a narrow ledge below is landed on along its length. Not retail: Lifestone's own.</summary>
    public static readonly float[] DropHeadings = [0f, 30f, -30f, 60f, -60f];

    /// <summary>The longest a late charge holds the jump key, in physics steps: past it the fill from the first step is tried. Not retail: Lifestone's own.</summary>
    public const int LateHoldSteps = 5;

    /// <summary>Where a sill jump refused from its own start is planned again, in metres along the leg from that start (<see cref="PlanWhereSheStands"/>). Not retail: Lifestone's own.</summary>
    public static readonly float[] LateStarts = [-0.4f, 0.4f, -0.8f, 0.8f];

    /// <summary>The bar levels a standing jump tries, highest first (the longest flight under the ceilings). Not retail: Lifestone's own.</summary>
    public static readonly float[] StandingBars = [1f, 0.9f, 0.8f, 0.7f, 0.6f, 0.5f, 0.4f, 0.3f];

    /// <summary>How near the leg's start she must rest before its keys, seen from above, in metres (else the plan walks her there first). Not retail: Lifestone's own.</summary>
    public const float ApproachMetres = 0.2f;

    /// <summary>How near the landing a step's coast must rest, seen from above, in metres. Not retail: Lifestone's own.</summary>
    public const float StepRestMetres = 1.0f;

    /// <summary>Steps with no headway (under 1 cm) that count her held at a brink or a wall (<see cref="NavRunner.JumpStallFrames"/>).</summary>
    public const int StallSteps = NavRunner.JumpStallFrames;

    private const int MaxTicksPerStep = 4;

    /// <summary>
    /// Plans <paramref name="leg"/> on the ghost of <paramref name="walker"/>'s body, plays the plan on the body, and checks where it ends. The walker is placed at the leg's start facing <see cref="PilotLeg.Facing"/> and comes to
    /// rest first; its keys are let go at the end.
    /// </summary>
    /// <param name="walker">A walker in the leg's landblock's physics world, with her weenie (her Run and Jump).</param>
    /// <param name="leg">The leg.</param>
    /// <param name="clock">The world's simulated clock, advanced by the leg.</param>
    public static LegProof Prove(OfflineWalker walker, PilotLeg leg, ref double clock)
    {
        ArgumentNullException.ThrowIfNull(walker);
        ArgumentNullException.ThrowIfNull(leg);
        var body = walker.Controller;
        clock = Math.Max(clock, walker.World.CurrentTime);
        LetGo(body);
        walker.Physics.SetVelocity(Vector3.Zero);
        var facing = leg.Facing is { } f && f.LengthSquared() > 1e-8f ? Vector2.Normalize(f) : leg.Direction;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Atan2(-facing.X, facing.Y)); // the body's forward is its local +Y
        if (!walker.Place(new CellFrame(leg.FromCell, new AcFrame(leg.Start, turn))))
        {
            return Refused(leg, "leg-no-stand: no body stands at the leg's start", walker, []);
        }

        // She comes to rest where she stands, as a walk ends.
        for (var i = 0; i < 60 && !AtRest(walker.Physics); i++)
        {
            clock = TickBody(body, clock);
        }

        if (!body.OnGround)
        {
            return Refused(leg, "leg-no-stand: the body placed at the leg's start does not stand", walker, []);
        }

        var ghost = new GhostBody(walker.World, body, walker.Weenie);
        ghost.CopyFrom(body);
        var bodyClock = walker.World.ClockState;
        var made = PlanOn(() => new GhostBody(walker.World, walker.Controller, walker.Weenie), ghost, leg, JumpReach.FlightMetres(walker.Weenie));
        walker.World.ClockState = bodyClock; // the ghosts stepped the shared world's clock on their own times
        clock = bodyClock.CurrentTime;
        var plan = made.Steps;
        if (made.Refused is { } why)
        {
            LetGo(body);
            return Refused(leg, why, walker, plan);
        }

        // The plan on the body: the same keys at the same steps; each step's place checked against the plan's.
        var held = default(LegKeys);
        var differences = 0;
        var track = new Track(walker.Position, body.OnGround);
        foreach (var step in plan)
        {
            Press(body, ref held, step.Keys, clock);
            clock = TickBody(body, clock);
            differences += SamePlace(walker.Position, step.After) ? 0 : 1;
            track.Add(walker.Physics);
        }

        LetGo(body);
        var end = walker.Position;
        var arrived = Arrived(leg, walker.Physics, out var miss);
        var standingNeed = leg.Kind == PilotLegKind.StandingJump && track.Flight < leg.NeedMetres - PlateJumps.MarginMetres
            ? string.Create(CultureInfo.InvariantCulture, $"leg-short: her first touch of the ground is {track.Flight:0.00} m past the take-off, short of the plates' far walls ({leg.NeedMetres - PlateJumps.MarginMetres:0.00} m)")
            : null;
        var ok = arrived && differences == 0 && standingNeed is null;
        var line = ok
            ? string.Create(CultureInfo.InvariantCulture, $"she stands in 0x{end.CellId:X8} at z {end.Frame.Origin.Z:0.00} (the far floor {leg.Landing.Z:0.00})")
            : differences > 0 ? string.Create(CultureInfo.InvariantCulture, $"leg-off-plan: {differences} steps of the playback were not where the ghost's plan put them") : standingNeed ?? miss;
        return new LegProof(leg, ok, line, plan, end.CellId, end.Frame.Origin, differences, track.Flight, track.FallMetres(end.Frame.Origin.Z), track.LandingSpeed(end.Frame.Origin.Z),
            FallingDamage.AtSpeed(track.LandingSpeed(end.Frame.Origin.Z)), made.Bar, made.Runs);
    }

    /// <summary>
    /// Plans <paramref name="leg"/> key by key on ghosts of her body, from <paramref name="trunk"/>'s state (her body as it stands now, copied), and replays the plan on a fork from that state for what it does: where she comes
    /// to rest, the flight, the fall and its damage. Nothing touches the body. The live walk plays the plan (<c>NavRunner.Legs</c>); <see cref="Prove"/> plays it on an offline body.
    /// </summary>
    /// <param name="ghosts">Makes a ghost of her body in the world the trunk steps in.</param>
    /// <param name="trunk">A ghost holding her body's state now; the plan is made on it and it ends where the plan ends.</param>
    /// <param name="leg">The leg.</param>
    /// <param name="flightMetres">Her full-bar running jump on level ground (<see cref="JumpReach"/>), or null when not known: a jump whose need is longer is refused before a key.</param>
    public static LegPlan PlanOn(Func<GhostBody> ghosts, GhostBody trunk, PilotLeg leg, float? flightMetres)
    {
        ArgumentNullException.ThrowIfNull(ghosts);
        ArgumentNullException.ThrowIfNull(trunk);
        ArgumentNullException.ThrowIfNull(leg);
        var start = ghosts();
        start.CopyFrom(trunk);
        if (leg.Kind is PilotLegKind.RunningJump or PilotLegKind.StandingJump && leg.NeedMetres > 0f && flightMetres is { } flight && flight < leg.NeedMetres)
        {
            return LegPlan.Refuse(leg, string.Create(CultureInfo.InvariantCulture, $"leg-reach: the jump needs a flight of {leg.NeedMetres:0.00} m and her full-bar running jump flies {flight:0.00} m (her Run and Jump)"), trunk.Position);
        }

        var plan = new List<LegStep>();
        var planner = new Planner(ghosts, trunk, leg, plan);
        if (planner.Make() is { } why)
        {
            return LegPlan.Refuse(leg, why, trunk.Position) with { Steps = plan };
        }

        // The plan replayed on a fork from the start: what the body will do if every step goes where the plan put it.
        var fork = ghosts();
        fork.CopyFrom(start);
        var held = default(LegKeys);
        var track = new Track(fork.Position, fork.Physics.HasContact && fork.Physics.OnWalkable);
        foreach (var step in plan)
        {
            Press(fork, ref held, step.Keys);
            TickGhost(fork);
            track.Add(fork.Physics);
        }

        var end = fork.Position;
        var z = end.Frame.Origin.Z;
        return new LegPlan(leg, null, plan, planner.Bar, planner.Runs, end, track.Flight, track.FallMetres(z), track.LandingSpeed(z), FallingDamage.AtSpeed(track.LandingSpeed(z)));
    }

    /// <summary>
    /// <see cref="PlanOn"/> for a walk that stands at the leg. A sill jump (<see cref="PilotLeg.LateCharge"/>) refused from the leg's start is planned again from each of <see cref="LateStarts"/>: her turn
    /// rests up to <see cref="AlignDegrees"/> off the leg's line, some of those run-ups strike a doorway's jamb, and a walk to another start ends in another facing.
    /// </summary>
    /// <param name="ghosts">Makes a ghost of her body in the world the trunk steps in.</param>
    /// <param name="trunk">A ghost holding her body's state now.</param>
    /// <param name="leg">The leg.</param>
    /// <param name="flightMetres">Her full-bar running jump on level ground, or null when not known.</param>
    public static LegPlan PlanWhereSheStands(Func<GhostBody> ghosts, GhostBody trunk, PilotLeg leg, float? flightMetres)
    {
        ArgumentNullException.ThrowIfNull(ghosts);
        ArgumentNullException.ThrowIfNull(trunk);
        ArgumentNullException.ThrowIfNull(leg);
        var here = ghosts();
        here.CopyFrom(trunk);
        var own = PlanOn(ghosts, trunk, leg, flightMetres);
        if (own.Refused is null || !leg.LateCharge)
        {
            return own;
        }

        var line = leg.Direction;
        foreach (var along in LateStarts)
        {
            trunk.CopyFrom(here);
            var other = PlanOn(ghosts, trunk, leg with { Start = leg.Start + new Vector3(line * along, 0f), Heading = line }, flightMetres);
            if (other.Refused is null)
            {
                return other;
            }
        }

        return own;
    }

    /// <summary>
    /// Whether a body at <paramref name="at"/> ends <paramref name="leg"/> standing in its far room: on the ground, in <see cref="PilotLeg.ToCell"/> (any room but the start's when it is 0), on the far floor's height within the
    /// step-up for a jump, a step or a leap, below the brink by more than the step-up for a drop. The miss's name and numbers when not.
    /// </summary>
    /// <param name="leg">The leg.</param>
    /// <param name="at">Where the body is.</param>
    /// <param name="onGround">Whether it stands on walkable ground.</param>
    /// <param name="miss">Why not, or empty.</param>
    public static bool RestsInFarRoom(PilotLeg leg, in CellFrame at, bool onGround, out string miss)
    {
        ArgumentNullException.ThrowIfNull(leg);
        return RestsIn(leg.Last(), at, onGround, out miss);
    }

    /// <summary><see cref="RestsInFarRoom"/> for <paramref name="leg"/> alone, not the legs after it.</summary>
    private static bool RestsIn(PilotLeg leg, in CellFrame at, bool onGround, out string miss)
    {
        miss = string.Empty;
        if (!onGround)
        {
            miss = string.Create(CultureInfo.InvariantCulture, $"leg-in-the-air: the body is still off the ground at 0x{at.CellId:X8} z {at.Frame.Origin.Z:0.00}");
            return false;
        }

        if (leg.ToCell == 0 ? at.CellId == leg.FromCell : at.CellId != leg.ToCell)
        {
            miss = string.Create(CultureInfo.InvariantCulture, $"leg-elsewhere: she came to rest in 0x{at.CellId:X8} at z {at.Frame.Origin.Z:0.00}, not in {(leg.ToCell == 0 ? "another room" : $"0x{leg.ToCell:X8}")}");
            return false;
        }

        // A drop comes to rest anywhere on the far room's floor below the brink (a room's floor may have several heights); a jump or a step on the far floor's own height.
        var level = leg.Kind == PilotLegKind.Drop && !leg.Level ? at.Frame.Origin.Z < leg.Start.Z - CellRoutePlanner.StepUpMetres : MathF.Abs(at.Frame.Origin.Z - leg.Landing.Z) <= CellRoutePlanner.StepUpMetres;
        if (!level)
        {
            miss = string.Create(CultureInfo.InvariantCulture, $"leg-off-the-floor: she came to rest at z {at.Frame.Origin.Z:0.00}, the far floor is at {leg.Landing.Z:0.00} (she started at {leg.Start.Z:0.00})");
            return false;
        }

        return true;
    }

    /// <summary>Whether the body ended the leg standing in the far room within the step-up of its landing's height (the chain's last leg's).</summary>
    private static bool Arrived(PilotLeg leg, Lifestone.Data.Physics.Objects.PhysicsObj body, out string miss) =>
        RestsInFarRoom(leg, body.Position, body.HasContact && body.OnWalkable, out miss);

    /// <summary>Whether the body ended <paramref name="leg"/> itself standing in its far room (a chain's leg before its next).</summary>
    private static bool ArrivedHere(PilotLeg leg, Lifestone.Data.Physics.Objects.PhysicsObj body, out string miss) =>
        RestsIn(leg, body.Position, body.HasContact && body.OnWalkable, out miss);

    private static LegProof Refused(PilotLeg leg, string why, OfflineWalker walker, IReadOnlyList<LegStep> plan) =>
        new(leg, false, why, plan, walker.Position.CellId, walker.Position.Frame.Origin, 0, 0f, 0f, 0f, 0, 0f, false);

    /// <summary>Every key let go, the bar dropped.</summary>
    private static void LetGo(PlayerMovementController body)
    {
        body.HandleCommand(MotionCommands.WalkForward, false);
        body.HandleCommand(MotionCommands.TurnLeft, false);
        body.HandleCommand(MotionCommands.TurnRight, false);
        body.AbortJumpCharge();
        body.SetHoldRun(false);
    }

    /// <summary>Where the run key is for <paramref name="body"/> to run, or to walk: the run-by-default option inverts it.</summary>
    private static bool RunKeyFor(PlayerMovementController body, bool run) => run != body.RunByDefault;

    /// <summary>The keys changed from <paramref name="held"/> to <paramref name="want"/> in a player's order: the run key, forward, the turn keys, the jump key.</summary>
    private static void Press(PlayerMovementController body, ref LegKeys held, LegKeys want, double now)
    {
        if (body.HoldRun != RunKeyFor(body, want.Run))
        {
            body.SetHoldRun(RunKeyFor(body, want.Run));
        }

        if (want.Forward != held.Forward)
        {
            body.HandleCommand(MotionCommands.WalkForward, want.Forward);
        }

        if (want.Turn != held.Turn)
        {
            if (held.Turn != 0)
            {
                body.HandleCommand(held.Turn > 0 ? MotionCommands.TurnRight : MotionCommands.TurnLeft, false);
            }

            if (want.Turn != 0)
            {
                body.HandleCommand(want.Turn > 0 ? MotionCommands.TurnRight : MotionCommands.TurnLeft, true);
            }
        }

        if (want.Jump != held.Jump)
        {
            if (want.Jump)
            {
                body.CommenceJump(now);
            }
            else
            {
                body.DoJump(now);
            }
        }

        held = want;
    }

    private static void Press(GhostBody ghost, ref LegKeys held, LegKeys want)
    {
        if (ghost.Controller.HoldRun != RunKeyFor(ghost.Controller, want.Run))
        {
            ghost.SetHoldRun(RunKeyFor(ghost.Controller, want.Run));
        }

        if (want.Forward != held.Forward)
        {
            ghost.Press(MotionCommands.WalkForward, want.Forward);
        }

        if (want.Turn != held.Turn)
        {
            if (held.Turn != 0)
            {
                ghost.Press(held.Turn > 0 ? MotionCommands.TurnRight : MotionCommands.TurnLeft, false);
            }

            if (want.Turn != 0)
            {
                ghost.Press(want.Turn > 0 ? MotionCommands.TurnRight : MotionCommands.TurnLeft, true);
            }
        }

        if (want.Jump != held.Jump)
        {
            if (want.Jump)
            {
                ghost.CommenceJump();
            }
            else
            {
                ghost.DoJump();
            }
        }

        held = want;
    }

    /// <summary>The body ticked a frame at a time until physics runs.</summary>
    private static double TickBody(PlayerMovementController body, double clock)
    {
        for (var i = 0; i < MaxTicksPerStep; i++)
        {
            clock += FrameSeconds;
            if (body.Tick(clock))
            {
                break;
            }
        }

        return clock;
    }

    private static void TickGhost(GhostBody ghost)
    {
        // A steady step's controller floors the time to its step: half a step past the next one lands on it whatever the sum's last bit says (GhostPilot's own rule).
        var steady = ghost.Controller.Options.SteadyStepSeconds;
        var dt = steady > 0.0 ? steady * 1.5 : FrameSeconds;
        for (var i = 0; i < MaxTicksPerStep; i++)
        {
            if (ghost.Tick(ghost.Now + dt))
            {
                break;
            }
        }
    }

    private static bool SamePlace(in CellFrame a, in CellFrame b) =>
        a.CellId == b.CellId && Vector3.Distance(a.Frame.Origin, b.Frame.Origin) <= 0.001f
        && MathF.Abs(Quaternion.Dot(a.Frame.Orientation, b.Frame.Orientation)) >= MathF.Cos(0.05f * MathF.PI / 360f);

    /// <summary>The steps she has made no headway (under 1 cm) since she first moved: a body starting from rest gains under a centimetre on its first steps and is not held by anything.</summary>
    private static int Stalled(Vector3 now, Vector3 last, int still, ref bool moving)
    {
        var gained = Vector2.Distance(new Vector2(now.X, now.Y), new Vector2(last.X, last.Y));
        moving |= gained >= 0.01f;
        return moving && gained < 0.01f ? still + 1 : 0;
    }

    private static bool AtRest(Lifestone.Data.Physics.Objects.PhysicsObj body) => body.HasContact && body.OnWalkable && body.Velocity.Length() < 0.01f;

    /// <summary>The body's heading error to <paramref name="direction"/>, in degrees: positive when the direction is to her left.</summary>
    private static double ErrorTo(in CellFrame at, Vector2 direction)
    {
        var forward = Vector3.Transform(Vector3.UnitY, at.Frame.Orientation);
        var mine = MathF.Atan2(forward.Y, forward.X);
        var want = MathF.Atan2(direction.Y, direction.X);
        var error = (want - mine) * 180.0 / Math.PI;
        while (error > 180.0)
        {
            error -= 360.0;
        }

        while (error < -180.0)
        {
            error += 360.0;
        }

        return error;
    }

    /// <summary>What a leg's run did: the highest point of each fall, the fastest fall, the first touch of the ground after leaving it. A chain (<see cref="PilotLeg.Then"/>) lands more than once: each fall is its own.</summary>
    private sealed class Track(CellFrame start, bool onGround)
    {
        private Vector3 _leftAt = start.Frame.Origin;
        private bool _air = !onGround;
        private bool _touched;
        private float _highest = start.Frame.Origin.Z;
        private float _fastestDown;
        private float _longestFall;

        public float Flight { get; private set; }

        public void Add(Lifestone.Data.Physics.Objects.PhysicsObj body)
        {
            var at = body.Position.Frame.Origin;
            var ground = body.HasContact && body.OnWalkable;
            if (!ground)
            {
                if (!_air && !_touched)
                {
                    _leftAt = at;
                }

                _air = true;
                _highest = MathF.Max(_highest, at.Z);
                _fastestDown = MathF.Max(_fastestDown, -body.Velocity.Z);
                return;
            }

            if (_air)
            {
                if (!_touched)
                {
                    _touched = true;
                    Flight = Vector2.Distance(new Vector2(at.X, at.Y), new Vector2(_leftAt.X, _leftAt.Y));
                }

                // A landing: the fall ends here, and the next one is measured from the ground she stands on.
                _longestFall = MathF.Max(_longestFall, _highest - at.Z);
                _air = false;
                _highest = at.Z;
                return;
            }

            _highest = MathF.Max(_highest, at.Z);
        }

        public float FallMetres(float restZ) => MathF.Max(0f, MathF.Max(_longestFall, _highest - restZ));

        public float LandingSpeed(float restZ) => MathF.Max(_fastestDown, (float)FallingDamage.SpeedAfter(FallMetres(restZ)));
    }

    /// <summary>The plan's search on the ghost.</summary>
    private sealed class Planner(Func<GhostBody> ghosts, GhostBody trunk, PilotLeg leg, List<LegStep> plan, bool approach = true)
    {
        private readonly GhostBody _fork = ghosts();
        private LegKeys _held;

        public float Bar { get; private set; }

        public bool Runs { get; private set; }

        private static int Steps(double seconds) => (int)Math.Ceiling(seconds / FrameSeconds);

        /// <summary>The plan, or the refusal's line; a chain's next leg (<see cref="PilotLeg.Then"/>) planned on from where this one rests.</summary>
        public string? Make()
        {
            if (approach)
            {
                // A start the walk does not come to rest at (a placement that settles off it, against a wall) is begun from where she stands, as before the walk to it.
                var before = ghosts();
                before.CopyFrom(trunk);
                var (held, steps) = (_held, plan.Count);
                if (Approach() is not null)
                {
                    trunk.CopyFrom(before);
                    _held = held;
                    plan.RemoveRange(steps, plan.Count - steps);
                }
            }

            if (MakeThis() is { } why)
            {
                return why;
            }

            if (leg.Then is not { } then)
            {
                return null;
            }

            var next = new List<LegStep>();
            if (new Planner(ghosts, trunk, then, next, approach: false).Make() is { } thenWhy) // the next leg starts where this one rests
            {
                plan.AddRange(next);
                return "leg-then: " + then.Name + ": " + thenWhy;
            }

            plan.AddRange(next);
            return null;
        }

        private string? MakeThis()
        {
            if (leg.Kind == PilotLegKind.Drop)
            {
                return Drop(); // each heading tried has its own turn
            }

            if (Turn(leg.Direction) is { } turnWhy)
            {
                return turnWhy;
            }

            return leg.Kind switch
            {
                PilotLegKind.RunningJump => RunningJump(),
                PilotLegKind.StandingJump => StandingJump(),
                PilotLegKind.Step => Step(),
                _ => "leg-kind: TODO(route-leg-kind): a leg kind the pilot does not plan",
            };
        }

        /// <summary>
        /// The walk to the leg's start when she rests further than <see cref="ApproachMetres"/> from it (the live walk hands a leg over within <see cref="NavRunner.JumpTriggerMetres"/> of it, and a jump through a narrow opening is
        /// made from its start alone): the turn in place toward it, then forward at a walk, let go on the first step whose coast, run on a fork, rests within <see cref="ApproachMetres"/> of it. Why not, or null.
        /// </summary>
        private string? Approach()
        {
            var at = trunk.Position.Frame.Origin;
            var flat = new Vector2(leg.Start.X - at.X, leg.Start.Y - at.Y);
            if (flat.Length() <= ApproachMetres)
            {
                return null;
            }

            if (Turn(Vector2.Normalize(flat)) is { } turnWhy)
            {
                return "leg-approach: " + turnWhy;
            }

            var keys = new LegKeys(true, 0, false, false);
            var nearest = float.MaxValue;
            for (var i = 0; i < Steps(PhaseSeconds); i++)
            {
                Keep(keys);
                _fork.CopyFrom(trunk);
                var h = _held;
                Press(_fork, ref h, default);
                for (var k = 0; k < Steps(2.0) && !AtRest(_fork.Physics); k++)
                {
                    TickGhost(_fork);
                }

                var rest = _fork.Position.Frame.Origin;
                var off = Vector2.Distance(new Vector2(rest.X, rest.Y), new Vector2(leg.Start.X, leg.Start.Y));
                if (off <= ApproachMetres)
                {
                    for (var k = 0; k < Steps(2.0) && (k == 0 || !AtRest(trunk.Physics)); k++)
                    {
                        Keep(default);
                    }

                    return null;
                }

                if (off > nearest + 0.25f)
                {
                    break; // past the start
                }

                nearest = MathF.Min(nearest, off);
            }

            return string.Create(CultureInfo.InvariantCulture, $"leg-approach: her walk to the leg's start does not rest within {ApproachMetres:0.00} m of it (nearest {nearest:0.00} m)");
        }

        /// <summary>One step of the trunk with <paramref name="keys"/>, kept in the plan.</summary>
        private void Keep(LegKeys keys)
        {
            Press(trunk, ref _held, keys);
            TickGhost(trunk);
            plan.Add(new LegStep(keys, trunk.Position));
        }

        /// <summary>
        /// The turn in place to the leg's direction: the turn key held on the trunk while a fork of it, let go and come to rest, is still further from the direction than <see cref="AlignDegrees"/>, then let go and the turn
        /// left to end.
        /// </summary>
        private string? Turn(Vector2 direction)
        {
            var error = ErrorTo(trunk.Position, direction);
            if (Math.Abs(error) <= AlignDegrees)
            {
                return null;
            }

            var side = (sbyte)(error > 0 ? -1 : 1); // the direction to her left is a turn left
            var best = double.MaxValue;
            for (var i = 0; i < Steps(PhaseSeconds); i++)
            {
                Keep(new LegKeys(false, side, false, false));
                var held = _held;
                _fork.CopyFrom(trunk);
                Press(_fork, ref held, default);
                for (var k = 0; k < 10; k++)
                {
                    TickGhost(_fork);
                }

                var after = Math.Abs(ErrorTo(_fork.Position, direction));
                if (after <= AlignDegrees || after > best)
                {
                    break;
                }

                best = after;
            }

            var last = double.NaN;
            for (var i = 0; i < Steps(PhaseSeconds); i++)
            {
                Keep(default);
                var now = ErrorTo(trunk.Position, direction);
                if (!double.IsNaN(last) && Math.Abs(now - last) < 0.01 && AtRest(trunk.Physics))
                {
                    break;
                }

                last = now;
            }

            error = ErrorTo(trunk.Position, direction);
            return Math.Abs(error) <= AlignDegrees * 2
                ? null
                : string.Create(CultureInfo.InvariantCulture, $"leg-turn: her turn in place ends {error:0.0} degrees off the leg's direction");
        }

        /// <summary>From the trunk's state, the release now (the jump key up), forward up on the next step, then the flight and the settle: whether it lands on the far floor.</summary>
        private bool LandsFrom(GhostBody from, LegKeys held, out string why)
        {
            _fork.CopyFrom(from);
            Press(_fork, ref held, held with { Jump = false });
            TickGhost(_fork);
            Press(_fork, ref held, default);
            var air = !(_fork.Physics.HasContact && _fork.Physics.OnWalkable);
            for (var i = 0; i < Steps(PhaseSeconds); i++)
            {
                TickGhost(_fork);
                var ground = _fork.Physics.HasContact && _fork.Physics.OnWalkable;
                air |= !ground;
                if (air && ground && AtRest(_fork.Physics))
                {
                    break;
                }
            }

            if (leg.Level && !air)
            {
                why = "leg-never-left: she never left the ground";
                return false;
            }

            return ArrivedHere(leg, _fork.Physics, out why);
        }

        /// <summary>Plays the release found on the trunk: jump key up, forward up, then the flight and the settle into the plan.</summary>
        private void KeepRelease()
        {
            Keep(_held with { Jump = false });
            Keep(default);
            var air = !(trunk.Physics.HasContact && trunk.Physics.OnWalkable);
            for (var i = 0; i < Steps(PhaseSeconds); i++)
            {
                Keep(default);
                var ground = trunk.Physics.HasContact && trunk.Physics.OnWalkable;
                air |= !ground;
                if (air && ground && AtRest(trunk.Physics))
                {
                    break;
                }
            }
        }

        private float Along(Vector3 at, Vector3 from)
        {
            var d = leg.Direction;
            return ((at.X - from.X) * d.X) + ((at.Y - from.Y) * d.Y);
        }

        /// <summary>
        /// The running jump (the runner's own procedure, <c>NavRunner.Jumps</c>): run forward and the jump key at once, the run held to the brink, where the edge slide holds her. Each step from her reaching the brink to
        /// <see cref="ReleaseTries"/> steps after the bar is full is a release; the fullest bar whose flight, run on a fork, comes to rest on the far floor is the plan's (a full bar that flies past the far room is let go earlier).
        /// </summary>
        private string? RunningJump()
        {
            var brink = leg.Brink ?? leg.Start;
            Runs = true;
            if (leg.LateCharge && ReleasedLate(brink))
            {
                return null;
            }

            var press = new LegKeys(true, 0, true, false);
            Keep(press);
            Keep(press with { Jump = true });
            var charged = 0;
            var still = 0;
            var moving = false;
            var last = trunk.Position.Frame.Origin;
            var releases = new List<(GhostBody At, LegKeys Held, int Count, float Bar)>();
            var fullSince = -1;
            for (var i = 0; i < Steps(PhaseSeconds) && (fullSince < 0 || i - fullSince <= ReleaseTries); i++)
            {
                charged++;
                var at = trunk.Position.Frame.Origin;
                still = Stalled(at, last, still, ref moving);
                last = at;
                if (!(trunk.Physics.HasContact && trunk.Physics.OnWalkable))
                {
                    if (releases.Count > 0)
                    {
                        break;
                    }

                    return string.Create(CultureInfo.InvariantCulture, $"leg-off-the-brink: she left the ground {Along(at, brink):0.00} m past the brink before a release (bar {trunk.Controller.JumpBarLevel:0.00})");
                }

                var full = charged * FrameSeconds >= JumpCharge.FillSeconds && trunk.Controller.JumpBarLevel >= NavRunner.JumpFullBar;
                if (full && fullSince < 0)
                {
                    fullSince = i;
                }

                if (Along(brink, at) <= NavRunner.JumpReleaseMetres || still >= StallSteps)
                {
                    var copy = ghosts();
                    copy.CopyFrom(trunk);
                    releases.Add((copy, _held, plan.Count, trunk.Controller.JumpBarLevel));
                }

                Keep(_held);
            }

            if (releases.Count == 0)
            {
                return string.Create(CultureInfo.InvariantCulture, $"leg-run-up: she did not reach the brink within {PhaseSeconds:0} s ({Along(brink, trunk.Position.Frame.Origin):0.00} m short of it)");
            }

            var lastMiss = string.Empty;
            for (var r = releases.Count - 1; r >= 0; r--)
            {
                var (at, held, count, bar) = releases[r];
                if (LandsFrom(at, held, out var why))
                {
                    trunk.CopyFrom(at);
                    _held = held;
                    plan.RemoveRange(count, plan.Count - count);
                    Bar = bar;
                    KeepRelease();
                    return null;
                }

                if (lastMiss.Length == 0)
                {
                    lastMiss = string.Create(CultureInfo.InvariantCulture, $"bar {bar:0.00}: {why}");
                }
            }

            return string.Create(CultureInfo.InvariantCulture, $"leg-no-landing: no release of {releases.Count} at the brink (bars {releases[0].Bar:0.00} to {releases[^1].Bar:0.00}) lands on the far floor (the fullest: {lastMiss})");
        }

        /// <summary>
        /// The running jump with the jump key pressed late (<see cref="PilotLeg.LateCharge"/>): run forward alone, and each step from her reaching the brink until the edge slide holds her is a release after a hold of 1 to
        /// <see cref="LateHoldSteps"/> steps, each run on a fork. The middle one of the first three holds in a row that land is the plan's, else the first that lands. False, the trunk and the plan as they were, when none does.
        /// </summary>
        private bool ReleasedLate(Vector3 brink)
        {
            var run = new LegKeys(true, 0, true, false);
            var charging = run with { Jump = true };
            var before = (Body: ghosts(), Held: _held, plan.Count);
            before.Body.CopyFrom(trunk);
            var ran = new List<(GhostBody Body, LegKeys Held, int Count)>();
            var fork = ghosts();
            (int From, int Hold)? lands = null;
            var middle = false;
            var still = 0;
            var moving = false;
            var last = trunk.Position.Frame.Origin;
            for (var i = 0; i < Steps(PhaseSeconds) && !middle && still <= StallSteps && trunk.Physics.HasContact && trunk.Physics.OnWalkable; i++)
            {
                var copy = ghosts();
                copy.CopyFrom(trunk);
                ran.Add((copy, _held, plan.Count));
                var at = trunk.Position.Frame.Origin;
                still = Stalled(at, last, still, ref moving);
                last = at;
                var row = 0;
                for (var hold = 1; hold <= LateHoldSteps && hold < i && !middle && (Along(brink, at) <= NavRunner.JumpReleaseMetres || still >= StallSteps); hold++)
                {
                    var (from, held, _) = ran[i - hold];
                    fork.CopyFrom(from);
                    Press(fork, ref held, charging);
                    for (var k = 0; k < hold; k++)
                    {
                        TickGhost(fork);
                    }

                    row = fork.Physics.HasContact && fork.Physics.OnWalkable && LandsFrom(fork, held, out _) ? row + 1 : 0;
                    middle = row == 3;
                    lands = middle ? (i - hold + 1, hold - 1) : row > 0 ? lands ?? (i - hold, hold) : lands;
                }

                Keep(run);
            }

            var start = lands is { } l ? ran[l.From] : before;
            trunk.CopyFrom(start.Body);
            _held = start.Held;
            plan.RemoveRange(start.Count, plan.Count - start.Count);
            if (lands is not { } chosen)
            {
                return false;
            }

            for (var k = 0; k < chosen.Hold; k++)
            {
                Keep(charging);
            }

            Bar = trunk.Controller.JumpBarLevel;
            KeepRelease();
            return true;
        }

        /// <summary>The standing long jump over plates: at rest, the jump key alone; then run forward held; the release at each bar tried, highest first; the first that lands is the plan's.</summary>
        private string? StandingJump()
        {
            Runs = true;
            string lastMiss = "none tried";
            foreach (var bar in StandingBars)
            {
                var start = ghosts();
                start.CopyFrom(trunk);
                var held = _held;
                Press(start, ref held, held with { Jump = true });
                TickGhost(start);
                Press(start, ref held, held with { Forward = true, Run = true });
                TickGhost(start);
                var steps = Math.Max(1, (int)Math.Ceiling(bar * JumpCharge.FillSeconds / FrameSeconds));
                for (var i = 1; i < steps && start.Controller.JumpBarLevel < bar; i++)
                {
                    TickGhost(start);
                }

                if (LandsFrom(start, held, out var why) && TouchPast(start, held))
                {
                    Bar = start.Controller.JumpBarLevel;
                    Keep(_held with { Jump = true });
                    Keep(_held with { Forward = true, Run = true });
                    for (var i = 1; i < steps && trunk.Controller.JumpBarLevel < bar; i++)
                    {
                        Keep(_held);
                    }

                    KeepRelease();
                    return null;
                }

                lastMiss = string.Create(CultureInfo.InvariantCulture, $"bar {bar:0.00}: {(why.Length > 0 ? why : "her first touch of the ground is short of the plates' far walls")}");
            }

            return "leg-no-landing: no bar of a standing long jump lands past the plates (the last: " + lastMiss + ")";
        }

        /// <summary>Whether, from <paramref name="from"/>'s release, the first touch of the ground is past the plates' walls.</summary>
        private bool TouchPast(GhostBody from, LegKeys held)
        {
            _fork.CopyFrom(from);
            Press(_fork, ref held, held with { Jump = false });
            TickGhost(_fork);
            Press(_fork, ref held, default);
            var track = new Track(_fork.Position, true);
            for (var i = 0; i < Steps(PhaseSeconds) && track.Flight == 0f; i++)
            {
                TickGhost(_fork);
                track.Add(_fork.Physics);
            }

            return track.Flight >= leg.NeedMetres - PlateJumps.MarginMetres;
        }

        /// <summary>
        /// The drop: for each heading tried (<see cref="DropHeadings"/>, the leg's own first), the turn in place to it, then forward held (a walk first, then a run) until she leaves the ground or the edge slide holds her at the
        /// brink; held there, a hop off it at each bar tried, lowest first, forward still down. The first whose fall comes to rest on the floor below is the plan's.
        /// </summary>
        private string? Drop()
        {
            var at = ghosts();
            at.CopyFrom(trunk);
            var startHeld = _held;
            var mark = plan.Count; // the approach's steps stay
            var tried = new List<string>();
            foreach (var offset in leg.Quick ? [0f] : DropHeadings)
            {
                var radians = offset * MathF.PI / 180f;
                var d = leg.Direction;
                var heading = new Vector2((d.X * MathF.Cos(radians)) - (d.Y * MathF.Sin(radians)), (d.X * MathF.Sin(radians)) + (d.Y * MathF.Cos(radians)));
                foreach (var run in new[] { false, true })
                {
                    trunk.CopyFrom(at);
                    _held = startHeld;
                    plan.RemoveRange(mark, plan.Count - mark);
                    if (Turn(heading) is not null)
                    {
                        continue;
                    }

                    Runs = run;
                    var keys = new LegKeys(true, 0, run, false);
                    var still = 0;
                    var moving = false;
                    var last = trunk.Position.Frame.Origin;
                    var held = false;
                    var how = string.Create(CultureInfo.InvariantCulture, $"{offset:+0;-0;0} degrees, {(run ? "running" : "walking")}");
                    for (var i = 0; i < Steps(PhaseSeconds); i++)
                    {
                        Keep(keys);
                        var now = trunk.Position.Frame.Origin;
                        if (!(trunk.Physics.HasContact && trunk.Physics.OnWalkable))
                        {
                            // Off the brink on the run itself: the fall is the plan.
                            KeepRelease();
                            if (ArrivedHere(leg, trunk.Physics, out var why))
                            {
                                return null;
                            }

                            tried.Add($"{how}, off the brink: {why}");
                            break;
                        }

                        still = Stalled(now, last, still, ref moving);
                        last = now;
                        if (still >= StallSteps)
                        {
                            held = true;
                            break;
                        }
                    }

                    if (!held)
                    {
                        continue;
                    }

                    foreach (var bar in leg.Quick ? [run ? 1f : 0f] : DropBars)
                    {
                        var hop = ghosts();
                        hop.CopyFrom(trunk);
                        var h = _held;
                        Press(hop, ref h, h with { Jump = true });
                        TickGhost(hop);
                        var steps = (int)Math.Ceiling(bar * JumpCharge.FillSeconds / FrameSeconds);
                        for (var i = 1; i < steps; i++)
                        {
                            TickGhost(hop);
                        }

                        if (LandsFrom(hop, h, out var why))
                        {
                            Bar = hop.Controller.JumpBarLevel;
                            Keep(_held with { Jump = true });
                            for (var i = 1; i < steps; i++)
                            {
                                Keep(_held);
                            }

                            KeepRelease();
                            return null;
                        }

                        tried.Add(string.Create(CultureInfo.InvariantCulture, $"{how}, bar {bar:0.00}: {why}"));
                    }
                }
            }

            trunk.CopyFrom(at);
            _held = startHeld;
            plan.RemoveRange(mark, plan.Count - mark);
            return $"leg-no-landing: no hop off the brink comes to rest on the floor below ({tried.Count} tried; the first: {tried.FirstOrDefault() ?? "none held at a brink"})";
        }

        /// <summary>The step: forward held at a walk; forward let go on the first step whose coast, run on a fork, rests on the far floor within <see cref="StepRestMetres"/> of the landing.</summary>
        private string? Step()
        {
            var keys = new LegKeys(true, 0, false, false);
            var still = 0;
            var moving = false;
            var last = trunk.Position.Frame.Origin;
            var nearest = float.MaxValue;
            for (var i = 0; i < Steps(PhaseSeconds); i++)
            {
                Keep(keys);
                _fork.CopyFrom(trunk);
                var h = _held;
                Press(_fork, ref h, default);
                for (var k = 0; k < Steps(2.0) && !AtRest(_fork.Physics); k++)
                {
                    TickGhost(_fork);
                }

                var rest = _fork.Position.Frame.Origin;
                var off = Vector2.Distance(new Vector2(rest.X, rest.Y), new Vector2(leg.Landing.X, leg.Landing.Y));
                if (off <= StepRestMetres && ArrivedHere(leg, _fork.Physics, out _))
                {
                    Keep(default);
                    for (var k = 0; k < Steps(2.0) && !AtRest(trunk.Physics); k++)
                    {
                        Keep(default);
                    }

                    return null;
                }

                if (off > nearest + 0.5f)
                {
                    break; // past the landing
                }

                nearest = MathF.Min(nearest, off);
                var now = trunk.Position.Frame.Origin;
                still = Stalled(now, last, still, ref moving);
                last = now;
                if (still >= StallSteps)
                {
                    return string.Create(CultureInfo.InvariantCulture, $"leg-step-held: her walk is stopped at 0x{trunk.Position.CellId:X8} ({now.X:0.00}, {now.Y:0.00}, {now.Z:0.00}), {nearest:0.00} m from the landing");
                }
            }

            return string.Create(CultureInfo.InvariantCulture, $"leg-step-missed: no coast of her walk rests within {StepRestMetres:0.0} m of the landing on the far floor (nearest {nearest:0.00} m)");
        }
    }
}
