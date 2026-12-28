using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The fight-back of a role that swings (docs/hazzard.md, "How he fights"): where a mage's bolt would go out, a run of swings at the one attacker (<see cref="SwingRun"/>), the way to it first when it is out of his reach. His kits and
/// drinks go beside a run and end it; the health is the vitals guard's, the stamina is <see cref="FieldStamina"/>'s.
/// </summary>
internal sealed partial class Skirmish
{
    /// <summary>The time between two looks at what ends the fight or leaves its target, while he swings or walks to it, in seconds. Lifestone's own; a swing takes longer.</summary>
    private const double SwingLookSeconds = 0.25;

    private readonly SwingHand _hand = new(host.Context.Log, FightScenario.LogCategory);
    private readonly FieldStamina _stamina = new(host.Context.Log, FightScenario.LogCategory);
    private readonly WeaponExchange _exchange = new(text => host.Context.Log.Info(FightScenario.LogCategory, text), text => host.Context.Log.Warn(FightScenario.LogCategory, text));
    private SwingSide? _swingSide;
    private SwingPatience _patience = new();
    private (uint Guid, string Name)? _fell;
    private uint _told; // the attacker the player was told of last

    /// <summary>The run of a session's last fight-back, for <see cref="Drop"/>.</summary>
    private static readonly ConditionalWeakTable<IGameSessionView, SwingRun> LastRun = [];

    private bool Swings => S.State.Policy.Role.Attack == RoleAttack.Swing;

    /// <summary>What a fight-back counts as its tries, in words.</summary>
    private string Tries => Swings ? "run(s) of swings" : "cast(s)";

    /// <summary>
    /// Ends the swings of a fight-back whose station was dropped. A dropped station's script is not stepped again and never ends them itself, and the server swings on, and pulls him to the target with each swing, until it is asked to
    /// stop (<c>Player.Attack</c> and <c>DoSwingMotion</c>, Player_Melee.cs 375-383 and 420-427 @95ef426d).
    /// </summary>
    internal static void Drop(IGameSessionView? session)
    {
        if (session is not null && LastRun.TryGetValue(session, out var run))
        {
            run.Dispose();
        }
    }

    /// <summary>The run of a fight-back whose role swings, or null for a role that casts.</summary>
    private SwingRun? BeginSwings()
    {
        if (!Swings)
        {
            return null;
        }

        _swingSide ??= new SwingSide(S.Dats, Context.Log);
        _stamina.BeginFight();
        (_patience, _fell, _told) = (new SwingPatience(), null, 0);
        Drop(S);
        var run = new SwingRun(S, Context.Log);
        LastRun.AddOrUpdate(S, run);
        return run;
    }

    /// <summary>Tells the player once of each attacker he stops for.</summary>
    private void Tell(uint guid, string name, bool walksUp)
    {
        if (_told != guid)
        {
            _told = guid;
            host.Say(AutopilotPlain.StopsToFight(name, walksUp, host.StopsFor(guid)));
        }
    }

    /// <summary>The attacker that fell to his last run, told once.</summary>
    private (uint Guid, string Name)? TakeFallen()
    {
        var fell = _fell;
        _fell = null;
        return fell;
    }

    /// <summary>True when he has gone after <paramref name="guid"/>, to which he is turned, in vain for <see cref="FightBackDecisionSeconds"/>. What he gives another attacker or a heal is not counted.</summary>
    private bool InVain(uint guid) =>
        _patience.Look(guid, SwingReachOf(guid).InReach ? double.NaN : PlanarMetres(guid, double.NaN), S.Clock.Now - host.HeldSeconds) > FightBackDecisionSeconds;

    /// <summary>Whether the server would swing at <paramref name="guid"/> from where he stands, and the swing would not carry him where the walk may not go.</summary>
    private SwingReading SwingReachOf(uint guid) => SwingHand.Reach(S, guid, host.MayNotEnter);

    /// <summary>
    /// How near a creature left for its distance stands, for the rule that takes it up again (<see cref="LeftRelease"/>). A role that swings takes up only what it can swing at from where he stands: one that keeps at his heels behind a
    /// wall, or where the walk may not go, would stop every walk and never be hit.
    /// </summary>
    internal double MetresToLeft(uint guid) => !Swings ? PlanarMetres(guid, double.NaN) : SwingReachOf(guid).InReach ? 0 : double.PositiveInfinity;

    /// <summary>An attack that is still the server's from before this fight-back, waited out: it would swallow a new one (<c>Player_Melee.cs</c> 99 @95ef426d) and pull him along on any walk. <see cref="SwingHold"/> bounds it.</summary>
    private IEnumerable<ActionHandle?> EndEarlierSwings(SwingRun run)
    {
        while (run.ServerHolds)
        {
            _ = run.Step(S.Clock.Now);
            yield return null;
        }
    }

    /// <summary>
    /// One turn at an attacker: the stance, the way to it, the weapon's figures, then one run of swings. It ends only when the run is over and the server holds no target, so what comes next may walk, ask for peace or leave.
    /// </summary>
    /// <param name="run">The fight-back's run.</param>
    /// <param name="guid">The attacker.</param>
    /// <param name="name">Its name.</param>
    /// <param name="leg">The host's word in a failure's name.</param>
    /// <param name="retreating">True on the walk back: he walks to no attacker.</param>
    /// <param name="ends">What ends the fight or leaves the attacker now, or null.</param>
    /// <param name="accepted">Told once when the server took the run up.</param>
    private IEnumerable<ActionHandle?> SwingAt(SwingRun run, uint guid, string name, string leg, bool retreating, Func<uint, string, string?> ends, Action accepted)
    {
        if (InVain(guid))
        {
            RunPastOutOfReach(guid, name, SwingReach.StickyMetres, string.Create(CultureInfo.InvariantCulture, $"no swing at it in {FightBackDecisionSeconds:0} s of this fight-back ({SwingReachOf(guid).Why})"));
            yield break;
        }

        if (S.Actions.BusyReason is not null || _stamina.Step(S, S.Clock.Now, guid, null))
        {
            yield break; // bounded by the Action API's own waits
        }

        foreach (var h in host.Until(() => SwingHand.StandsFree(S.Actions.Move), SwingHand.StandSeconds))
        {
            yield return h;
        }

        var stance = RoleHands.FightMode(S.State.Policy.Role);
        if (S.State.Self.Qualities.CombatMode != (int)stance)
        {
            foreach (var h in host.FightStance())
            {
                yield return h;
            }

            if (S.State.Self.Qualities.CombatMode != (int)stance)
            {
                host.Fail($"fight-back:{leg}:no-fight-stance", string.Create(CultureInfo.InvariantCulture, $"the stance to swing in was not reached before a swing at '{name}' 0x{guid:X8} (the mode is {S.State.Self.Qualities.CombatMode}, his hands hold {RoleHands.Names(S.State)})"));
            }
        }

        foreach (var h in host.Until(() => !Alive(guid) || SwingReachOf(guid).Gap != SwingGap.Unknown, SwingHand.StandSeconds))
        {
            yield return h; // the ground is still loading
        }

        if (!Alive(guid))
        {
            yield break;
        }

        if (SwingReachOf(guid) is { InReach: false } reach)
        {
            _ = _hand.ReadsWeapon(S, S.Clock.Now);
            foreach (var h in WalkUpTo(guid, name, retreating, reach, () => ends(guid, name)))
            {
                yield return h;
            }

            yield break;
        }

        foreach (var h in host.Until(() => !_hand.ReadsWeapon(S, S.Clock.Now), SwingHand.ReadSeconds))
        {
            yield return h;
        }

        var wcid = S.State.Objects.TryGet(guid, out var o) ? o.Weenie.WeenieClassId : 0u;
        var answer = _swingSide!.Now(S, wcid, S.Clock.Now);
        if (answer is { IsCeiling: false, Choice.DamagePerSecond: <= 0 })
        {
            if (RoleHands.InPackAgainst(S, wcid) is { } better
                && _exchange.Begin(S.State, better, "fight-back: hands", $"for '{name}', which nothing in them hurts", AutopilotPlain.WeaponForCreature(better.Name, name), wcid))
            {
                while (_exchange.Step(S, S.Clock.Now))
                {
                    yield return null;
                }

                yield break; // made in peace: the next turn asks for the stance
            }

            const string Harmless = "no swing of his hurts it";
            host.Leave(guid, name, forRange: false, "given up: " + Harmless, double.PositiveInfinity);
            Log($"fight-back: '{name}' 0x{guid:X8}: {Harmless}: left; the walk goes on (its hits are still read by the safety lines; {host.LastAttackWord()})");
            yield break;
        }

        foreach (var h in RunOfSwings(run, _hand.Request(S, guid, answer), answer, () => ends(guid, name), Accepted))
        {
            yield return h;
        }

        var report = run.Report;
        Log(string.Create(CultureInfo.InvariantCulture, $"fight-back: swung at '{name}' 0x{guid:X8}: {report.Swings} swing(s), {report.Hits} hit(s) for {report.Damage}, {report.Evades} evaded; {report.End}: {report.Why}; health {VitalWord(MageTemplate.MaxHealth)}, stamina {VitalWord(MageTemplate.MaxStamina)}"));
        switch (_hand.After(guid, in report))
        {
            case SwingNext.Killed:
                _fell = (guid, name);
                break;

            case SwingNext.SetAside:
                RunPastOutOfReach(guid, name, SwingReach.StickyMetres, report.Why);
                break;

            case SwingNext.Free:
                Context.Log.Warn(FightScenario.LogCategory, $"fight-back: the server did not answer his swings ({report.Why}); recovery: peace, then the stance again, which end an attack on its side");
                var peace = S.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Automation);
                foreach (var h in host.Until(() => peace.IsCompleted, TravelLeg.ModeSeconds))
                {
                    yield return h;
                }

                break;

            case SwingNext.Fail:
                host.Fail($"fight-back:{leg}:{FightScenario.SwingStalled}", "the server did not answer his swings, nor after peace and the stance again: " + report.Why);
                break;
        }

        void Accepted(uint target)
        {
            Tell(target, name, walksUp: false);
            _patience.BeginAgain(target);
            accepted();
        }
    }

    /// <summary>The run itself, stepped each frame until it is over and the server let go. What ends the fight stops it and waits for its end; so does a swing that would carry him where the walk may not go.</summary>
    private IEnumerable<ActionHandle?> RunOfSwings(SwingRun run, SwingRequest request, SwingAnswer answer, Func<string?> ends, Action<uint> accepted)
    {
        var (told, lookAt) = (false, S.Clock.Now + SwingLookSeconds);
        _ = run.Start(in request, S.Clock.Now);
        while (run.State is not (SwingState.Idle or SwingState.Ended) || run.ServerHolds)
        {
            yield return null;
            var now = S.Clock.Now;
            _ = run.Step(now);
            if (!told && (run.State is SwingState.Approaching or SwingState.Swinging || run.Report.Swings > 0))
            {
                told = true;
                accepted(request.Target);
            }

            if (SwingHand.CarriedInto(S, request.Target, host.MayNotEnter) is not 0 and var cell)
            {
                run.Stop($"the next swing would carry him into the cell 0x{cell:X8}, where the walk may not go", now);
            }
            else if (now >= lookAt)
            {
                lookAt = now + SwingLookSeconds;
                if (Alive(request.Target) && ends() is { } why)
                {
                    run.Stop(why, now);
                }
            }

            _ = _stamina.Step(S, now, request.Target, answer, run); // its motion makes him busy, which ends the run (Player_Use.cs 268-311, Player_Melee.cs 262-264 @95ef426d)
        }
    }

    /// <summary>
    /// The way to an attacker out of his reach: to a place from where the server swings at it (<see cref="SwingReach.StandFor"/>). It ends when he can swing, when another attacker comes into his reach, when the target went elsewhere, when
    /// he has gone after it in vain for long enough (<see cref="InVain"/>), and at what ends the fight. An attacker he can not get to is run past.
    /// </summary>
    private IEnumerable<ActionHandle?> WalkUpTo(uint guid, string name, bool retreating, SwingReading reach, Func<string?> ends)
    {
        var spot = SwingReach.Read(S, guid).InReach ? null : SwingReach.StandFor(S, guid);
        var none = retreating ? $"he walks to no attacker on the way back ({reach.Why})"
            : spot is not { } place ? $"no floor beside it has a clear line to it ({reach.Why})"
            : host.MayNotEnter(place.CellId) ? $"the floor beside it is in the cell 0x{place.CellId:X8}, where the walk may not go"
            : null;
        if (none is null && S.State.Objects.TryGet(guid, out var it) && PlaceOf(it) is { } planned)
        {
            Tell(guid, name, walksUp: true);
            var (began, lookAt, stop) = (S.Clock.Now, S.Clock.Now + SwingLookSeconds, false);
            var result = new LineStepResult { Beside = guid };
            S.State.Objects.WalkAwareness.ClearKeptClear(); // the creatures an earlier fight left are walls to a plan: those behind a closed door would keep him from the door
            foreach (var h in host.StepForLine(spot!.Value, $"to swing at '{name}' 0x{guid:X8} ({reach.Why})", LineStepSeconds, result, Arrived))
            {
                yield return h;
            }

            none = result.Failure is { } failure && S.Clock.Now - began < LineStepSeconds ? "no way to it: " + failure : null; // at the step's bound the next turn plans the way again, or runs past it

            bool Arrived()
            {
                if (!Alive(guid) || PlaceOf(it) is not { } at)
                {
                    return true;
                }

                var now = S.Clock.Now;
                var moved = at.ToGlobal().DistanceTo(planned.ToGlobal());
                var there = SwingReachOf(guid);
                if (SwingHand.MayStop(in there, moved))
                {
                    return true;
                }

                if (now >= lookAt)
                {
                    lookAt = now + SwingLookSeconds;
                    GatherThreats(_attackers);
                    stop = InVain(guid) || _attackers.Exists(a => a.Guid != guid && SwingReachOf(a.Guid).InReach) || ends() is not null;
                }

                return stop || SwingHand.PlansAgain(in there, moved, PlanarMetres(guid, 0), now - began);
            }
        }

        if (none is not null)
        {
            RunPastOutOfReach(guid, name, SwingReach.StickyMetres, none);
        }
    }

    private CellFrame? PlaceOf(WorldObject o) => S.Live.OnServer(o) ?? o.Position;
}
