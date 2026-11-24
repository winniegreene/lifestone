using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>One direction of a pit measured by <see cref="RoomJumps.Measure"/>.</summary>
/// <param name="FlightMetres">The shortest level-ground flight that lands (<see cref="JumpReach"/>), or 0 when a body walks across: the floorless cell's floor is held by another cell (a walkway, a bridge).</param>
/// <param name="RunUpMetres">How far back from the brink the run that made it started.</param>
public readonly record struct JumpMeasure(float FlightMetres, float RunUpMetres);

/// <summary>
/// What a pit's running jump needs, measured by the client's own physics (M7 head start, docs/dungeon-maps.md; closes <c>TODO(maps-pit-need)</c>): the runner's procedure as the Tusker Abode's hand jump was measured
/// (PitJumpDatTests): a body lined up at the run-up runs for the brink, the edge slide holds it there (retail's <c>CTransition::edge_slide</c>, 11.6096 0x0050BEA0), and it lets go with a full bar
/// (<see cref="OfflineWalker.Jump"/>: <c>get_leave_ground_velocity</c> 0x00528CD0, <c>get_jump_v_z</c> 0x005286B0); it lands when it comes to rest on the far side's floor, past its brink. The Jump skill is raised until one lands,
/// and the shortest landing is narrowed to one skill point: the jump's need is that flight on level ground (<see cref="JumpReach"/>) and Lifestone's margin. A body that runs on past the brink, on the ground, to the far floor
/// walks across: the cell is floorless only in the room graph's eyes (its floor is another cell's).
/// </summary>
public static class RoomJumps
{
    /// <summary>The Run skill of every trial: the one the Abode's hand jump was measured with (Run 103, PitJumpDatTests). The arc's shape follows Run and Jump together; the need is stated as a level-ground flight.</summary>
    public const int TrialRunSkill = 103;

    /// <summary>Lifestone's margin over the shortest landing flight, the Abode's (tusker-abode.json, <c>jumps</c>: need 10.75 m over its shortest measured landing, 10.06 m).</summary>
    public const float MarginMetres = 0.69f;

    /// <summary>The highest Jump skill tried (a flight past 24 m with Run 103: <see cref="JumpReach.FlightMetres(int, int, float)"/>). The converter's own setting.</summary>
    public const int MostJumpSkill = 1500;

    /// <summary>How much farther than the gap a flight is tried before the pit is no jump. The converter's own setting.</summary>
    public const float MostOverGapMetres = 5f;

    /// <summary>The flight steps of the first scan, upward from just short of the gap. The converter's own setting.</summary>
    public const float ScanStepMetres = 0.25f;

    /// <summary>The longest a trial runs for the brink or flies, in simulated seconds. The converter's own setting.</summary>
    public const double TrialSeconds = 5.0;

    /// <summary>
    /// The run-ups tried, farthest first: the Abode's hand jump's 4 m (<c>PitFinder.RunUpMetres</c>), then nearer where a body does not stand that far back or its run stops short. The jump's speed is the run's state, not its length
    /// (<c>get_leave_ground_velocity</c> takes the state velocity). The converter's own settings.
    /// </summary>
    public static readonly float[] RunUpMetresTried = [4f, 2.5f, 1.5f, 0.8f];

    /// <summary>How far past the near brink a body on the ground must run to be walking on, not held at the lip (retail's edge slide holds its centre 0.1 to 0.2 m past: <see cref="PitJump.LipMetres"/>). The converter's own setting.</summary>
    public const float WalkedOnMetres = 0.75f;

    private const double Frame = 1.0 / 30.0;

    /// <summary>The shortest level-ground flight with which the walker's running jump over <paramref name="jump"/> lands on the far floor, or null when none does (<see cref="Measure"/>).</summary>
    /// <param name="walker">A walker in the pit's landblock's physics world whose weenie is <paramref name="weenie"/>.</param>
    /// <param name="weenie">The walker's weenie, whose skills each trial sets.</param>
    /// <param name="jump">The jump, one direction.</param>
    /// <param name="clock">The walker's simulated clock, advanced by the trials.</param>
    /// <param name="trials">How many runs it took.</param>
    public static float? ShortestLanding(OfflineWalker walker, JumpTrialWeenie weenie, DirectedJump jump, ref double clock, out int trials) =>
        Measure(walker, weenie, jump, ref clock, out trials, out _)?.FlightMetres;

    /// <summary>
    /// One direction of a pit, measured: the run-up that stands and reaches the brink, then the shortest landing flight (0 when the body walks across), or null when no run-up works or no flight up to <see cref="MostOverGapMetres"/>
    /// past the gap lands.
    /// </summary>
    /// <param name="walker">A walker in the pit's landblock's physics world whose weenie is <paramref name="weenie"/>.</param>
    /// <param name="weenie">The walker's weenie, whose skills each trial sets.</param>
    /// <param name="jump">The jump, one direction.</param>
    /// <param name="clock">The walker's simulated clock, advanced by the trials.</param>
    /// <param name="trials">How many runs it took.</param>
    /// <param name="lastMiss">How the last run went when none landed (<see cref="JumpTrialOutcome.Landed"/> when one did).</param>
    public static JumpMeasure? Measure(OfflineWalker walker, JumpTrialWeenie weenie, DirectedJump jump, ref double clock, out int trials, out JumpTrialOutcome lastMiss)
    {
        ArgumentNullException.ThrowIfNull(walker);
        ArgumentNullException.ThrowIfNull(weenie);
        trials = 0;
        lastMiss = JumpTrialOutcome.Landed;
        var gap = jump.Crossing.GapMetres;
        static float Flight(int skill) => JumpReach.FlightMetres(TrialRunSkill, skill, 0f);
        static int SkillFor(float flight, int from)
        {
            var skill = from;
            while (skill <= MostJumpSkill && Flight(skill) < flight)
            {
                skill++;
            }

            return skill;
        }

        // The run-up: the farthest one a body stands at whose run reaches the brink (or walks on across), tried with the first scan's jump.
        var skill = SkillFor(gap - 1f, 0);
        float? runUp = null;
        foreach (var metres in RunUpMetresTried)
        {
            trials++;
            var outcome = Run(walker, weenie, jump, skill, metres, ref clock);
            if (outcome == JumpTrialOutcome.WalkedAcross)
            {
                return new JumpMeasure(0f, metres);
            }

            if (outcome is not (JumpTrialOutcome.NoRunUp or JumpTrialOutcome.Stopped))
            {
                runUp = metres;
                if (outcome == JumpTrialOutcome.Landed)
                {
                    return Narrowed(walker, weenie, jump, 0, skill, metres, ref clock, ref trials);
                }

                lastMiss = outcome;
                break;
            }

            lastMiss = outcome;
        }

        if (runUp is not { } from)
        {
            return null;
        }

        // The scan: the flights upward a step at a time, each a Jump skill (the lowest whose flight reaches it).
        var failed = skill;
        for (var target = Flight(skill) + ScanStepMetres; target <= gap + MostOverGapMetres; target += ScanStepMetres)
        {
            skill = SkillFor(target, skill);
            if (skill > MostJumpSkill)
            {
                break;
            }

            trials++;
            var outcome = Run(walker, weenie, jump, skill, from, ref clock);
            if (outcome == JumpTrialOutcome.Landed)
            {
                lastMiss = JumpTrialOutcome.Landed;
                return Narrowed(walker, weenie, jump, failed, skill, from, ref clock, ref trials);
            }

            (failed, lastMiss) = (skill, outcome);
        }

        return null;
    }

    /// <summary>The shortest landing narrowed to one skill point between <paramref name="low"/> (failed, or 0) and <paramref name="high"/> (landed).</summary>
    private static JumpMeasure Narrowed(OfflineWalker walker, JumpTrialWeenie weenie, DirectedJump jump, int low, int high, float runUp, ref double clock, ref int trials)
    {
        while (high - low > 1)
        {
            var mid = (low + high) / 2;
            trials++;
            if (Run(walker, weenie, jump, mid, runUp, ref clock) == JumpTrialOutcome.Landed)
            {
                high = mid;
            }
            else
            {
                low = mid;
            }
        }

        return new JumpMeasure(JumpReach.FlightMetres(TrialRunSkill, high, 0f), runUp);
    }

    /// <summary>
    /// One run: Run <see cref="TrialRunSkill"/> and Jump <paramref name="jumpSkill"/>, from <paramref name="runUp"/> metres back from the brink; held at the brink, it lets go with a full bar and lands when it comes to rest on the far
    /// floor past its brink; carried on past the brink on the ground to the far floor, it walked across.
    /// </summary>
    private static JumpTrialOutcome Run(OfflineWalker walker, JumpTrialWeenie weenie, DirectedJump jump, int jumpSkill, float runUp, ref double clock)
    {
        weenie.Set(TrialRunSkill, jumpSkill);
        var direction = jump.Direction;
        var along = new Vector3(direction.X, direction.Y, 0f);
        var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Atan2(-direction.X, direction.Y)); // the body's forward is its local +Y
        walker.StopMotion(MotionCommands.WalkForward);
        walker.Physics.SetVelocity(Vector3.Zero);
        if (!walker.Place(new CellFrame(jump.From.Cell, new AcFrame(jump.From.Brink - (along * runUp), facing))) || !walker.OnGround)
        {
            return JumpTrialOutcome.NoRunUp;
        }

        float Past(Vector3 at, Vector3 brink) => Vector2.Dot(new Vector2(at.X - brink.X, at.Y - brink.Y), direction);
        bool OnFarFloor(in CellFrame at) => walker.OnGround && at.CellId != jump.Crossing.PitCell && at.CellId != jump.From.Cell
            && MathF.Abs(at.Frame.Origin.Z - jump.To.Brink.Z) <= CellRoutePlanner.StepUpMetres && Past(at.Frame.Origin, jump.To.Brink) >= 0f;

        // The run for the brink: held run, forward, until the edge slide holds the body (no headway for a few frames), it is off the ground, or it runs on past the brink to the far floor.
        walker.SetHoldRun(true);
        walker.DoMotion(MotionCommands.WalkForward);
        var last = Past(walker.Position.Frame.Origin, jump.From.Brink);
        var still = 0;
        var walkedOn = false;
        for (var t = 0.0; t < TrialSeconds && walker.OnGround && still < 3; t += Frame)
        {
            clock += Frame;
            walker.Tick(clock);
            var now = Past(walker.Position.Frame.Origin, jump.From.Brink);
            walkedOn |= now > WalkedOnMetres;
            if (walkedOn)
            {
                if (OnFarFloor(walker.Position))
                {
                    walker.StopMotion(MotionCommands.WalkForward);
                    return JumpTrialOutcome.WalkedAcross;
                }

                still = now - last < 0.01f ? still + 1 : 0;
            }
            else
            {
                still = now - last < 0.01f && now > -1f ? still + 1 : 0;
            }

            last = now;
        }

        if (!walker.OnGround || still < 3 || walkedOn)
        {
            walker.StopMotion(MotionCommands.WalkForward);
            return !walker.OnGround ? JumpTrialOutcome.WentOver : JumpTrialOutcome.Stopped; // no runner's release: over the brink without the edge slide, or stopped short of it (or past it, short of the far floor)
        }

        walker.Jump(1f);
        var flew = false;
        for (var t = 0.0; t < TrialSeconds; t += Frame)
        {
            clock += Frame;
            walker.Tick(clock);
            flew |= !walker.OnGround;
            if (flew && walker.OnGround)
            {
                break;
            }
        }

        walker.StopMotion(MotionCommands.WalkForward);
        var at = walker.Position;
        if (!flew || !walker.OnGround)
        {
            return JumpTrialOutcome.Fell;
        }

        var level = MathF.Abs(at.Frame.Origin.Z - jump.To.Brink.Z) <= CellRoutePlanner.StepUpMetres;
        return OnFarFloor(at) ? JumpTrialOutcome.Landed
            : level && Past(at.Frame.Origin, jump.To.Brink) < 0f ? JumpTrialOutcome.Short
            : JumpTrialOutcome.Fell;
    }
}

/// <summary>How one run of <see cref="RoomJumps"/> went.</summary>
public enum JumpTrialOutcome
{
    /// <summary>On the far floor, past its brink, after the jump.</summary>
    Landed,

    /// <summary>On the far floor having run on across, on the ground the whole way: the cell's floor is another cell's.</summary>
    WalkedAcross,

    /// <summary>No body stands at the run-up (a wall, no floor).</summary>
    NoRunUp,

    /// <summary>The run stopped short of the brink (something stands between), or ran on past it and stopped short of the far floor.</summary>
    Stopped,

    /// <summary>The run went over the brink: no edge slide held it there.</summary>
    WentOver,

    /// <summary>The jump came down at the far brink's height but short of it (it caught the lip, or hit something and stopped above the pit).</summary>
    Short,

    /// <summary>The jump came down lower than the far floor, or never came to rest.</summary>
    Fell,
}

/// <summary>A player's weenie whose Run and Jump skills a trial sets (<see cref="RoomJumps"/>): the answers are <see cref="OfflinePlayerWeenie"/>'s for those skills.</summary>
public sealed class JumpTrialWeenie : IPhysicsWeenie
{
    private OfflinePlayerWeenie _skills = new();

    /// <summary>Sets the skills the next answers are for.</summary>
    /// <param name="runSkill">The Run skill.</param>
    /// <param name="jumpSkill">The Jump skill.</param>
    public void Set(int runSkill, int jumpSkill) => _skills = new OfflinePlayerWeenie(runSkill, jumpSkill);

    /// <inheritdoc/>
    public bool IsCreature => _skills.IsCreature;

    /// <inheritdoc/>
    public bool IsThePlayer => _skills.IsThePlayer;

    /// <inheritdoc/>
    public bool IsPlayer => _skills.IsPlayer;

    /// <inheritdoc/>
    public bool IsPK => _skills.IsPK;

    /// <inheritdoc/>
    public bool IsPKLite => _skills.IsPKLite;

    /// <inheritdoc/>
    public bool IsImpenetrable => _skills.IsImpenetrable;

    /// <inheritdoc/>
    public bool TryGetRunRate(out float rate) => _skills.TryGetRunRate(out rate);

    /// <inheritdoc/>
    public bool TryGetJumpVelocity(float extent, out float velocityZ) => _skills.TryGetJumpVelocity(extent, out velocityZ);

    /// <inheritdoc/>
    public bool CanJump(float extent) => _skills.CanJump(extent);

    /// <inheritdoc/>
    public bool TryGetJumpStaminaCost(float extent, out int staminaCost) => _skills.TryGetJumpStaminaCost(extent, out staminaCost);
}
