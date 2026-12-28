using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Data.Physics;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>
/// The live walk's legs that are no walk (docs/wayfinding.md, "Jump and drop legs"): a drop, a leap or a jump of the room graph's <see cref="RoomGraph.Legs"/>, played on the plan <see cref="PilotLegs.PlanOn"/> makes on the ghost
/// of her body, check, act, check. Before the first key she stands at the leg's start at rest, no hostile creature's awareness holds her, and a fall that does damage leaves her
/// <see cref="SpotRanking.FallHealthShare"/> of her health. Each physics step of the playback is checked against the plan's place; after it she must rest in the far room. A miss is refused for the rest of the run and the
/// walk planned again from where she landed (one recovery, <c>leg-missed</c>); with no way on from there, or on a second miss, the run ends by name.
/// </summary>
public sealed partial class NavRunner
{
    /// <summary>The failure name of a leg refused because a hostile creature's awareness holds her: the fight's rule comes first, and the walk is asked again after it.</summary>
    public const string LegFightFailure = "leg-in-a-fight";

    /// <summary>The failure name of a leg missed with no way on from where she landed, or missed a second time on one walk.</summary>
    public const string LegMissedFailure = "leg-missed";

    /// <summary>The longest she may take to come to rest at a leg's start before its plan, in seconds. Not retail: Lifestone's own.</summary>
    public const double LegSettleSeconds = 3.0;

    /// <summary>The longest she may take to come to rest after the plan's last key (or a step off the plan), in seconds: a fall of 18 m lasts 1.9 s. Not retail: Lifestone's own.</summary>
    public const double LegLandSeconds = 6.0;

    /// <summary>How long after a landing her health is read against the fall's planned damage, in seconds: the server's landing damage and the vitals' way back. Not retail: Lifestone's own.</summary>
    public const double LegHealthWatchSeconds = 2.0;

    private readonly List<PilotLeg> _plannedLegs = [];
    private LegRun? _legRun;
    private int _legMissesThisRun;
    private LegHealthWatch? _legHealthWatch;

    private enum LegPhase
    {
        /// <summary>At the leg's start, keys up, coming to rest before the plan.</summary>
        Settle,

        /// <summary>The plan's keys, one physics step at a time.</summary>
        Play,

        /// <summary>After the plan's last key, or a step off it: keys up, coming to rest.</summary>
        Land,
    }

    /// <summary>Legs whose plan was played in this run.</summary>
    public int LegsTaken { get; private set; }

    /// <summary>Legs that ended with her in the far room in this run.</summary>
    public int LegsLanded { get; private set; }

    /// <summary>Legs missed in this run (refused on the ghost, off the plan and elsewhere, or no rest).</summary>
    public int LegsMissed { get; private set; }

    /// <summary>The last leg's line (its plan, its outcome and its numbers), or null before the first.</summary>
    public string? LastLeg { get; private set; }

    /// <summary>The planned and read falling damage of the last landed leg whose read is done: (planned, read), read null when her health was not known.</summary>
    public (double Planned, int? Read)? LastLegDamage { get; private set; }

    private bool LegCommitted => _legRun is { Phase: LegPhase.Play or LegPhase.Land };

    private void ResetLegs()
    {
        _plannedLegs.Clear();
        _legRun = null;
        _legMissesThisRun = 0;
        _legHealthWatch = null;
    }

    /// <summary>The legs of the current plan, in route order.</summary>
    private void NoteLegs(NavPath path)
    {
        _plannedLegs.Clear();
        for (var i = 0; i < path.Waypoints.Count - 1; i++)
        {
            if (path.Waypoints[i].Leg is { } leg)
            {
                _plannedLegs.Add(leg);
            }
        }

        if (_plannedLegs.Count > 0)
        {
            _log.Info(LogCategory, "the plan takes a leg that is no walk", new LogField("name", Options.Name), new LogField("legs", string.Join(" | ", _plannedLegs.Select(l => l.Kind + " " + l.Name))));
        }
    }

    /// <summary>True while a leg drives the body (this step is the leg's); starts one when she reaches the start of the plan's next leg.</summary>
    private bool StepLeg(double now, in CellFrame position, NavPoint here)
    {
        WatchLegHealth(now);
        if (_legRun is { } run)
        {
            _lastProgressTime = now; // the stuck ladder is not the leg's: each phase has its own bound
            StepLegRun(run, now, position, here);
            return true;
        }

        if (_route is null || _plannedLegs.Count == 0 || _confirming)
        {
            return false;
        }

        var leg = _plannedLegs[0];
        if (position.CellId != leg.FromCell || !AtLegStart(leg, here))
        {
            return false;
        }

        if (Options.Pilot is null)
        {
            End(NavRunState.Failed, string.Create(CultureInfo.InvariantCulture, $"leg-no-pilot: TODO(pilot-jump-host): the walk's {leg.Kind} {leg.Name} is planned on her ghost and this run has no ghost pilot (NavRunnerOptions.Pilot): not taken"), now);
            return true;
        }

        ReleaseAll();
        _legRun = new LegRun(leg) { Since = now };
        _lastProgressTime = now;
        _log.Info(LogCategory, "leg: at its start, coming to rest before its plan", new LogField("name", Options.Name), new LogField("leg", leg.Kind + " " + leg.Name), new LogField("at", position.ToString()));
        return true;
    }

    /// <summary>Within <see cref="JumpTriggerMetres"/> of the leg's start, or on its line from the start toward the landing within that of it.</summary>
    private static bool AtLegStart(PilotLeg leg, NavPoint here)
    {
        var block = NavPoint.BlockOrigin(leg.FromCell & 0xFFFF0000u);
        var start = block + new Vector2(leg.Start.X, leg.Start.Y);
        var body = here.Global;
        if (Vector2.Distance(body, start) <= JumpTriggerMetres)
        {
            return true;
        }

        var d = leg.Direction;
        var along = Vector2.Dot(body - start, d);
        var aside = MathF.Abs((d.X * (body.Y - start.Y)) - (d.Y * (body.X - start.X)));
        return along >= 0f && along <= Vector2.Distance(start, block + new Vector2(leg.Landing.X, leg.Landing.Y)) && aside <= JumpTriggerMetres;
    }

    private void StepLegRun(LegRun run, double now, in CellFrame position, NavPoint here)
    {
        var host = Options.Pilot!;
        switch (run.Phase)
        {
            case LegPhase.Settle:
            {
                if (now - run.Since > LegSettleSeconds)
                {
                    StopLeg(run, now, "leg-settle", string.Create(CultureInfo.InvariantCulture, $"she did not come to rest at the leg's start within {LegSettleSeconds:0} s (speed {_speed:0.00} m/s, on the ground {_body.OnGround}): not taken"));
                    break;
                }

                if (!_body.OnGround || _speed > PilotStandingSpeed || host.Live.PhysicsSteps == run.Serial)
                {
                    run.Serial = host.Live.PhysicsSteps;
                    break; // she comes to rest first, and the plan is made just after a physics step
                }

                BeginLeg(run, host, now, position, here);
                break;
            }

            case LegPhase.Play:
            {
                var serial = host.Live.PhysicsSteps;
                if (serial == run.Serial)
                {
                    break; // no physics step since the keys were set: they stay
                }

                var expected = run.Plan!.Steps[run.Index - 1].After;
                if (serial != run.Serial + 1 || !PilotSame(position, expected))
                {
                    // Check during: the body is not where the plan put it. Every key goes up (the jump key's charge is dropped, not released) and she is judged where she comes to rest.
                    run.Differences++;
                    run.OffPlanOnGround |= _body.OnGround;
                    _log.Warn(
                        LogCategory,
                        "leg: the body is not where the plan put it; every key up, judged where she comes to rest",
                        new LogField("name", Options.Name),
                        new LogField("leg", run.Leg.Name),
                        new LogField("step", run.Index),
                        new LogField("steps_between", serial - run.Serial),
                        new LogField("at", position.ToString()),
                        new LogField("planned", expected.ToString()),
                        new LogField("off_m", Vector3.Distance(position.Frame.Origin, expected.Frame.Origin).ToString("0.000", CultureInfo.InvariantCulture)),
                        new LogField("on_ground", _body.OnGround));
                    LetGoLeg();
                    run.Phase = LegPhase.Land;
                    run.Since = now;
                    break;
                }

                if (run.Index >= run.Plan.Steps.Count)
                {
                    LetGoLeg();
                    run.Phase = LegPhase.Land;
                    run.Since = now;
                    JudgeLanding(run, now, position);
                    break;
                }

                PressLeg(run.Plan.Steps[run.Index++].Keys);
                run.Serial = serial;
                break;
            }

            case LegPhase.Land:
                JudgeLanding(run, now, position);
                break;
        }
    }

    /// <summary>Check before, then the plan on the ghost, then the first key.</summary>
    private void BeginLeg(LegRun run, GhostPilotHost host, double now, in CellFrame position, NavPoint here)
    {
        var leg = run.Leg;

        // Check before: no hostile creature's awareness holds her (the fight's rule comes first: no jump is taken in a fight), but for one that fight left standing.
        if (HostileOnHer(here) is { } hostile)
        {
            StopLeg(run, now, LegFightFailure, string.Create(CultureInfo.InvariantCulture, $"creature 0x{hostile.Creature.Guid:X8} stands {hostile.Metres:0.0} m from her, inside its awareness ({hostile.Creature.Radius:0.0} m): no jump is taken in a fight; not taken"));
            return;
        }

        var before = Options.Health?.Invoke();
        host.TakeLive();

        // The leg is planned here, on the game thread, so its ghosts ask her live weenie (her jump's speed and stamina), not the walk pilot's frozen copy, which answers no jump.
        var weenie = host.Live.Player.Weenie!;
        var trunk = new GhostBody(host.Mirror.World, host.Live, weenie);
        trunk.CopyFrom(host.Live);
        var plan = PilotLegs.PlanWhereSheStands(() => new GhostBody(host.Mirror.World, host.Live, weenie), trunk, leg, _body.JumpReachMetres);
        run.Plan = plan;
        run.HealthBefore = before;
        var fields = LegPlanFields(run, position, before);
        if (plan.Refused is { } refused)
        {
            _log.Warn(LogCategory, "leg: refused on her ghost before a key", fields);
            MissLeg(run, now, position, refused);
            return;
        }

        _log.Info(LogCategory, "leg: planned on her ghost", fields);
        if (plan.FallDamage > 0)
        {
            // Check before: the fall's planned damage against her health now.
            if (before is not { } health)
            {
                StopLeg(run, now, "leg-health-unknown", string.Create(CultureInfo.InvariantCulture, $"the fall does {plan.FallDamage:0} falling damage (landing at {plan.LandingSpeed:0.00} m/s) and her health is not known: not taken"));
                return;
            }

            if (health.Current - plan.FallDamage < health.Max * SpotRanking.FallHealthShare)
            {
                StopLeg(run, now, "leg-fall-health", string.Create(CultureInfo.InvariantCulture, $"the fall does {plan.FallDamage:0} falling damage and she has {health.Current} of {health.Max} health: it would leave her under {SpotRanking.FallHealthShare:P0}; not taken"));
                return;
            }
        }

        LegsTaken++;
        run.Phase = LegPhase.Play;
        run.Since = now;
        run.Serial = host.Live.PhysicsSteps;
        if (plan.Steps.Count == 0)
        {
            run.Phase = LegPhase.Land;
            return;
        }

        PressLeg(plan.Steps[0].Keys);
        run.Index = 1;
    }

    /// <summary>Check after: once she rests, she is in the far room (landed) or not (a miss); bounded by <see cref="LegLandSeconds"/>.</summary>
    private void JudgeLanding(LegRun run, double now, in CellFrame position)
    {
        var resting = _body.OnGround && _speed <= PilotStandingSpeed;
        if (!resting)
        {
            if (now - run.Since > LegLandSeconds)
            {
                MissLeg(run, now, position, string.Create(CultureInfo.InvariantCulture, $"leg-no-rest: she did not come to rest within {LegLandSeconds:0} s of the plan's end (on the ground {_body.OnGround}, speed {_speed:0.00} m/s) at {position}"));
            }

            return;
        }

        if (!PilotLegs.RestsInFarRoom(run.Leg, position, _body.OnGround, out var miss))
        {
            MissLeg(run, now, position, miss);
            return;
        }

        LegsLanded++;
        var plan = run.Plan!;
        LastLeg = string.Create(
            CultureInfo.InvariantCulture,
            $"{run.Leg.Kind} {run.Leg.Name} landed: she rests in 0x{position.CellId:X8} at z {position.Frame.Origin.Z:0.00} (the plan: 0x{plan.End.CellId:X8} z {plan.End.Frame.Origin.Z:0.00}); {run.Differences} steps off the plan; bar {plan.Bar:0.00}, flight {plan.FlightMetres:0.00} m, planned falling damage {plan.FallDamage:0}");
        _log.Info(
            LogCategory,
            "leg: landed in the far room",
            new LogField("name", Options.Name),
            new LogField("leg", run.Leg.Name),
            new LogField("at", position.ToString()),
            new LogField("planned_end", plan.End.ToString()),
            new LogField("off_plan_steps", run.Differences),
            new LogField("off_plan_on_ground", run.OffPlanOnGround),
            new LogField("planned_damage", plan.FallDamage.ToString("0", CultureInfo.InvariantCulture)));
        _legHealthWatch = new LegHealthWatch(run.Leg, plan.FallDamage, run.HealthBefore, now + LegHealthWatchSeconds);
        _legRun = null;
        _plannedLegs.Clear();
        _route = null;
        Plan(now, position, replan: true, "leg-landed"); // the rest of the walk is the far room's
    }

    /// <summary>
    /// The one recovery: the leg is refused for the rest of the run and the walk planned again from where she is, when a way on is there; with none, or on a second miss in the run, the run ends <see cref="LegMissedFailure"/>
    /// by name. The leg itself is never tried again.
    /// </summary>
    private void MissLeg(LegRun run, double now, in CellFrame position, string why)
    {
        LegsMissed++;
        _legMissesThisRun++;
        _legRun = null;
        LetGoLeg();
        var leg = run.Leg;
        LastLeg = string.Create(CultureInfo.InvariantCulture, $"{leg.Kind} {leg.Name} missed: {why}");
        _log.Warn(LogCategory, "leg: missed", new LogField("name", Options.Name), new LogField("leg", leg.Name), new LogField("why", why), new LogField("at", position.ToString()), new LogField("off_plan_steps", run.Differences), new LogField("misses_this_walk", _legMissesThisRun));
        if (_legMissesThisRun > 1)
        {
            End(NavRunState.Failed, string.Create(CultureInfo.InvariantCulture, $"{LegMissedFailure}: the {leg.Kind} {leg.Name}: {why}; a second leg missed on this walk, so no more recovery"), now);
            return;
        }

        if (_rooms is null || !_rooms.Legs.Contains(leg))
        {
            End(NavRunState.Failed, string.Create(CultureInfo.InvariantCulture, $"{LegMissedFailure}: the {leg.Kind} {leg.Name}: {why}; the walk's rooms do not hold the leg, so it cannot be refused: stopped"), now);
            return;
        }

        _rooms.RefuseLeg(leg.Name);
        _plannedLegs.Clear();
        _route = null;
        var onward = _paths.Plan(position, _goal!, Scars);
        if (onward.Status != NavPathStatus.Found)
        {
            End(NavRunState.Failed, string.Create(CultureInfo.InvariantCulture, $"{LegMissedFailure}: the {leg.Kind} {leg.Name}: {why}; no way on from 0x{position.CellId:X8} without it ({onward.Reason ?? onward.Status.ToString()}): stopped"), now);
            return;
        }

        _log.Info(LogCategory, "leg: missed; planned again from where she landed, without the leg", new LogField("name", Options.Name), new LogField("leg", leg.Name), new LogField("from", position.ToString()));
        Plan(now, position, replan: true, "leg-missed");
    }

    /// <summary>A leg not taken (refused before a key): every key up and the run ended by name.</summary>
    private void StopLeg(LegRun run, double now, string outcome, string why)
    {
        _legRun = null;
        LetGoLeg();
        LastLeg = string.Create(CultureInfo.InvariantCulture, $"{run.Leg.Kind} {run.Leg.Name} {outcome}: {why}");
        _log.Warn(LogCategory, "leg: " + outcome, new LogField("name", Options.Name), new LogField("leg", run.Leg.Name), new LogField("why", why));
        End(NavRunState.Failed, string.Create(CultureInfo.InvariantCulture, $"{outcome}: the {run.Leg.Kind} {run.Leg.Name}: {why}"), now);
    }

    /// <summary>The creatures whose discs were walls on the plan (docs/session.md section 200.6), named after a failed plan's reason: <c> (creature walls: n: 0x..., ...)</c>; empty with none.</summary>
    private string CreatureWallsNote()
    {
        const int named = 8;
        var walls = Creatures.All.Where(c => c.Wall > 0f).ToList();
        return walls.Count == 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $" (creature walls: {walls.Count}: {string.Join(", ", walls.Take(named).Select(c => string.Create(CultureInfo.InvariantCulture, $"0x{c.Guid:X8} {c.Wall:0.0} m")))}{(walls.Count > named ? " and more" : string.Empty)})");
    }

    /// <summary>The nearest hostile creature whose awareness disc holds her on her storey (the run's creature layer, refreshed here from its feed), or null. One the walk runs past counts no more.</summary>
    private (NavCreature Creature, float Metres)? HostileOnHer(NavPoint here)
    {
        var me = here.Global;
        if (_creatureFeed is not null)
        {
            Creatures.Refresh(_creatureFeed, me, CreatureLookMetres, _goal?.Sought ?? 0);
        }

        (NavCreature Creature, float Metres)? found = null;
        foreach (var c in Creatures.All)
        {
            var metres = Vector2.Distance(me, c.Centre);
            if (metres < c.Radius && !c.RunPast && (float.IsNaN(c.Z) || MathF.Abs(c.Z - here.Z) <= NavCreatures.StoreyBandMetres) && (found is null || metres < found.Value.Metres))
            {
                found = (c, metres);
            }
        }

        return found;
    }

    /// <summary>The keys of one plan step, in a player's order: the run key, forward, the turn keys, the jump key (its press charges the bar, its release jumps).</summary>
    private void PressLeg(LegKeys keys)
    {
        SetRunKey(keys.Run != _move.RunByDefault);
        SetForward(keys.Forward);
        SetTurn(keys.Turn);
        if (keys.Jump != _legJumpDown)
        {
            _legJumpDown = keys.Jump;
            Send(keys.Jump ? _move.ChargeJump(ActionSource.Automation) : _move.Jump(ActionSource.Automation));
        }
    }

    /// <summary>Every key up; a charging jump bar is dropped, never released (a release would jump).</summary>
    private void LetGoLeg()
    {
        if (_legJumpDown)
        {
            _legJumpDown = false;
            Send(_move.AbortJumpCharge(ActionSource.Automation));
        }

        ReleaseAll();
    }

    private bool _legJumpDown;

    /// <summary>
    /// Within <see cref="LegHealthWatchSeconds"/> of a landing: her health read against the fall's planned damage, logged once at the window's end, or at the run's end when that comes first (<paramref name="atEnd"/>, said in
    /// the line); a loss over the plan is a finding, logged loudly.
    /// </summary>
    private void WatchLegHealth(double now, bool atEnd = false)
    {
        if (_legHealthWatch is not { } watch || (now < watch.Until && !atEnd))
        {
            return;
        }

        _legHealthWatch = null;
        var after = Options.Health?.Invoke();
        int? read = watch.Before is { } b && after is { } a ? b.Current - a.Current : null;
        LastLegDamage = (watch.Planned, read);
        var fields = new[]
        {
            new LogField("name", Options.Name),
            new LogField("leg", watch.Leg.Name),
            new LogField("planned_damage", watch.Planned.ToString("0", CultureInfo.InvariantCulture)),
            new LogField("read_damage", read is { } r ? r.ToString(CultureInfo.InvariantCulture) : "unknown"),
            new LogField("health_before", watch.Before is { } hb ? $"{hb.Current}/{hb.Max}" : "unknown"),
            new LogField("health_after", after is { } ha ? $"{ha.Current}/{ha.Max}" : "unknown"),
            new LogField("read_s_after_landing", (now - (watch.Until - LegHealthWatchSeconds)).ToString("0.00", CultureInfo.InvariantCulture)),
        };
        if (read is { } lost && lost > Math.Ceiling(watch.Planned))
        {
            _log.Warn(LogCategory, "leg: she lost more health than the fall's planned damage (a finding: the plan and the server disagree, or something else hit her)", fields);
        }
        else
        {
            _log.Info(LogCategory, "leg: the fall's damage read against the plan", fields);
        }
    }

    private LogField[] LegPlanFields(LegRun run, in CellFrame position, (int Current, int Max)? health)
    {
        var plan = run.Plan!;
        return
        [
            new("name", Options.Name),
            new("leg", run.Leg.Kind + " " + run.Leg.Name),
            new("from", position.ToString()),
            new("heading", RetailFrames.GetHeading(position.Frame).ToString("0.0", CultureInfo.InvariantCulture)),
            new("take_off_heading", plan.TakeOffHeading.ToString("0.0", CultureInfo.InvariantCulture)),
            new("run_jump_reach_m", _body.JumpReachMetres is { } reach ? reach.ToString("0.00", CultureInfo.InvariantCulture) : "unknown"),
            new("health", health is { } h ? $"{h.Current}/{h.Max}" : "unknown"),
            new("steps", plan.Steps.Count),
            new("bar", plan.Bar.ToString("0.00", CultureInfo.InvariantCulture)),
            new("runs", plan.Runs),
            new("flight_m", plan.FlightMetres.ToString("0.00", CultureInfo.InvariantCulture)),
            new("fall_m", plan.FallMetres.ToString("0.0", CultureInfo.InvariantCulture)),
            new("landing_speed", plan.LandingSpeed.ToString("0.00", CultureInfo.InvariantCulture)),
            new("planned_damage", plan.FallDamage.ToString("0", CultureInfo.InvariantCulture)),
            new("planned_end", plan.End.ToString()),
            new("refused", plan.Refused ?? "no"),
        ];
    }

    private sealed class LegRun(PilotLeg leg)
    {
        public PilotLeg Leg { get; } = leg;

        public LegPhase Phase { get; set; } = LegPhase.Settle;

        public double Since { get; set; }

        public long Serial { get; set; } = -1;

        public LegPlan? Plan { get; set; }

        public int Index { get; set; }

        public int Differences { get; set; }

        /// <summary>Whether a step off the plan came while she stood (a flight's difference is the jump bar's timing against the host's frame: the bar is read at the frame's time, the ghost's at the physics step's).</summary>
        public bool OffPlanOnGround { get; set; }

        public (int Current, int Max)? HealthBefore { get; set; }
    }

    private sealed record LegHealthWatch(PilotLeg Leg, double Planned, (int Current, int Max)? Before, double Until);
}
