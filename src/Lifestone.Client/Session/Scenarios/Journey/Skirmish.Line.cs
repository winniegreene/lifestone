using System.Globalization;
using System.Numerics;
using Lifestone.Client.Navigation;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.World;
using Lifestone.Data.Magic;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The line before a bolt (docs/session.md section 215). Before each War Magic bolt the skirmish asks the session's shot check (<see cref="IShotCheck"/>). Clear, or no answer: the bolt is cast, and the bolts that come to nothing
/// stay the backstop (<c>Skirmish.LifeStrike.cs</c>). Blocked: once a target in a fight-back she steps to a spot with a line (<see cref="LineSpot"/>) and the loop reads everything again; blocked again, or no step possible, the bolt
/// is given up before it is paid for and Life Magic takes that one cast. The verdict is the line's, read from where both stood: it is read again before the next cast at the target.
/// </summary>
internal sealed partial class Skirmish
{
    /// <summary>The rings round her the step for a line probes, nearest first, in metres (Lifestone's own).</summary>
    internal static readonly float[] LineStepRadii = [3f, 6f, 10f];

    /// <summary>The directions probed on each ring: the hunting fight's sidestep's, <see cref="FightScenario.SidestepDirections"/>.</summary>
    internal const int LineStepDirections = FightScenario.SidestepDirections;

    /// <summary>The bound of one step for a line, in seconds (Lifestone's own).</summary>
    internal const double LineStepSeconds = 15;

    /// <summary>
    /// The bound of the walk toward the target for a line, when no ring spot has one (Lifestone's own): long enough to round a wall to its doorway. The smoldering stone's cave, r2 2026-11-26 13:06:53 UTC: the Gouts stood 18 m
    /// off behind the cave's wall and every point within 10 m of her was blocked, so Heart Rend took every cast.
    /// </summary>
    internal const double LineApproachSeconds = 20;

    /// <summary>
    /// The most steps to a clear spot one target gets in one fight under <c>shared_fight_answers = on</c>, each followed by a new shot check (Lifestone's own bound: the walk's one step and one more from the new place); then the fight's own drop.
    /// </summary>
    internal const int ClearSpotTries = 2;

    /// <summary>Which fight reads a shot check. Each keeps its own answer to a Blocked one, behind <see cref="AnswerShot"/>, unless <c>shared_fight_answers = on</c>; the answers differ and are listed in docs/automation-engine.md (BlockedShotAnswer).</summary>
    internal enum ShotFight
    {
        /// <summary>The walk's fight-back: the step for a line, then Life Magic.</summary>
        FightBack,

        /// <summary>The ground fight: the wall stay, else the target dropped.</summary>
        GroundFight,

        /// <summary>The quest step's kill: one walk closer if it may, else the target dropped.</summary>
        QuestKill,

        /// <summary>The quest step's seek before the skirmish takes over: one walk closer, else the target dropped.</summary>
        QuestSeek,
    }

    /// <summary>What a fight does with a shot check's verdict.</summary>
    internal enum ShotMove
    {
        /// <summary>Not blocked: the bolt goes.</summary>
        Cast,

        /// <summary>Blocked: <see cref="AnswerNoLine"/>'s steps, then Life Magic takes the cast.</summary>
        StepThenLife,

        /// <summary>Blocked: the wall stay if it holds, else the target dropped.</summary>
        WallStayThenDrop,

        /// <summary>Blocked: one walk closer if the caller may, else the target dropped.</summary>
        WalkOnceThenDrop,

        /// <summary>Blocked, <c>shared_fight_answers = on</c>: she steps to a clear spot (<see cref="ClearSpotStep"/>) and shoots again, up to <see cref="ClearSpotTries"/> times, then the fight's own drop.</summary>
        StepToClearSpot,
    }

    /// <summary>The one place a Blocked shot verdict is read: the move <paramref name="fight"/> makes on <paramref name="verdict"/>.</summary>
    /// <param name="verdict">The shot check's verdict.</param>
    /// <param name="fight">The fight asking.</param>
    /// <param name="mode"><c>shared_fight_answers</c>: on gives every fight <see cref="ShotMove.StepToClearSpot"/>; off and report give the fight's own answer.</param>
    internal static ShotMove AnswerShot(in ShotVerdict verdict, ShotFight fight, SharedFightAnswersMode mode = SharedFightAnswersMode.Off) =>
        verdict.Answer != ShotAnswer.Blocked
            ? ShotMove.Cast
            : mode == SharedFightAnswersMode.On ? ShotMove.StepToClearSpot
            : fight switch
            {
                ShotFight.FightBack => ShotMove.StepThenLife,
                ShotFight.GroundFight => ShotMove.WallStayThenDrop,
                ShotFight.QuestKill or ShotFight.QuestSeek => ShotMove.WalkOnceThenDrop,
                _ => throw new ArgumentOutOfRangeException(nameof(fight), fight, "no answer to a blocked shot for this fight"),
            };

    private readonly ShotLedger _lineShots = host.Shots ?? new(text => host.Log(text));
    private readonly Dictionary<uint, int> _lineSteppedFor = [];
    private readonly HashSet<uint> _serverNoLine = [];
    private uint _lineGaveUp;
    private double _lineSeconds;
    private string _lineWhy = string.Empty;
    private uint _touchingTarget;

    /// <summary>The bolts the shot check kept her from paying for, and the checks that called a line clear that a bolt then did not cross (the ledger's fields).</summary>
    internal string LineFields => _lineShots.Fields;

    /// <summary>The steps for a line this skirmish walked (report-only).</summary>
    internal int LineSteps { get; private set; }

    /// <summary>The seconds of the dance under fire and of the steps for a line: neither counts against an attacker's timers.</summary>
    private double ExcusedSeconds => _fireSeconds + _lineSeconds;

    /// <summary>
    /// True when a bolt of <paramref name="spell"/> at <paramref name="guid"/> has no line: the server let no bolt fly at it from where she stands (<see cref="ServerStoppedBolt"/>), or the shot check finds it blocked. The reason
    /// is kept for the line that follows. Indoors as outdoors: every host of the skirmish asks it before every War Magic bolt.
    /// </summary>
    private bool LineBlocked(uint guid, string name, SpellInfo spell)
    {
        if (_serverNoLine.Contains(guid))
        {
            _lineWhy = "the server let her last bolt at it from here fly nowhere (no projectile)";
            return true;
        }

        var verdict = _lineShots.Before(S.Actions.Shots, S, spell.Id, guid, name);
        _lineWhy = verdict.Why;
        _touchingTarget = verdict.Touching ? guid : 0;
        return AnswerShot(verdict, ShotFight.FightBack, Context.Facts.SharedFightAnswers) != ShotMove.Cast;
    }

    /// <summary>
    /// A bolt at <paramref name="target"/> the server ended with no projectile (<see cref="ShotLedger.EndedWithNoBolt"/>) while it lives and no line of hers named it since <paramref name="chatMark"/>: ACE's launch test met the world.
    /// Booked once on the leg's ledger (<see cref="ShotLedger.NoteNoBolt"/>), checked or not. At the ledger's count its bolts are given up and Life Magic takes it (<see cref="GiveUpBolts"/>). A confirmed launch failure also blocks
    /// the line when the client skipped its check at touching distance. Only a previously clear check counts as a disagreement.
    /// </summary>
    private bool ServerStoppedBolt(ActionHandle? cast, uint target, long chatMark)
    {
        if (!ShotLedger.EndedWithNoBolt(cast?.Outcome) || !Alive(target) || BoltLine(chatMark, out _) is not null)
        {
            return false;
        }

        var name = S.State.Objects.TryGet(target, out var o) && !string.IsNullOrEmpty(o.Name) ? o.Name : "?";
        var booked = _lineShots.NoteNoBolt(target, name, ScriptLeg.Describe(cast!));
        if (booked.CountReached)
        {
            GiveUpBolts(target, name, "no projectile: the server's launch test met the world");
        }

        // A measured contact differs from a missing physics world. In the
        // latter case the normal flight grace and retry budget still apply.
        return booked.CheckWasClear || _touchingTarget == target;
    }

    /// <summary>A bolt at <paramref name="guid"/> has no line: the step for one (once a target; under <c>shared_fight_answers = on</c> up to <see cref="ClearSpotTries"/> times) in a fight-back, else its bolts given up for Life Magic.</summary>
    private IEnumerable<ActionHandle?> AnswerNoLine(uint guid, string name, uint wcid, SpellInfo spell, bool retreating)
    {
        var c = CultureInfo.InvariantCulture;
        string giveUp;
        var stepped = _lineSteppedFor.GetValueOrDefault(guid);
        var allowed = Context.Facts.SharedFightAnswers == SharedFightAnswersMode.On ? ClearSpotTries : 1;
        if (retreating)
        {
            giveUp = "she does not step aside for a line on the walk back";
        }
        else if (stepped >= allowed)
        {
            giveUp = stepped == 1 ? "she has already stepped once for a line to it in this fight-back" : string.Create(c, $"she has already stepped {stepped} times for a line to it in this fight-back");
        }
        else
        {
            _lineSteppedFor[guid] = stepped + 1;
            var run = new ClearSpotRun();
            foreach (var h in ClearSpotStep(S, host.WhereSheStands(), guid, name, wcid, spell.Id, spell.Name, SpellReach(spell), _lineWhy, "fight-back", host.StepForLine, Log, run))
            {
                yield return h;
            }

            _lineSeconds += run.Seconds;
            LineSteps++;
            if (run.End is ClearSpotEnd.Stepped or ClearSpotEnd.Lined)
            {
                _serverNoLine.Remove(guid); // a new place: the check is asked again from it
            }

            if (run.End != ClearSpotEnd.NoLine)
            {
                yield break;
            }

            giveUp = run.GiveUp;
        }

        _lineGaveUp = guid;
        Log(string.Create(c, $"fight-back: no clear line to '{name}' 0x{guid:X8} ({_lineWhy}) and {giveUp}: the bolt is given up before it is paid for, and Life Magic takes this cast; the line is read again before the next cast at it"));
    }

    /// <summary>How <see cref="ClearSpotStep"/> ended.</summary>
    internal enum ClearSpotEnd
    {
        /// <summary>The step to a spot with a line arrived.</summary>
        Stepped,

        /// <summary>The step to a spot did not arrive; the line is read again from where she stands.</summary>
        StepFailed,

        /// <summary>No ring spot had a line and the walk toward the target found one.</summary>
        Lined,

        /// <summary>Neither a spot nor the walk found a line: <see cref="ClearSpotRun.GiveUp"/> says why.</summary>
        NoLine,
    }

    /// <summary>What <see cref="ClearSpotStep"/> did, written as it runs.</summary>
    internal sealed class ClearSpotRun
    {
        /// <summary>How the step ended.</summary>
        public ClearSpotEnd End { get; set; }

        /// <summary>The seconds the step took.</summary>
        public double Seconds { get; set; }

        /// <summary>Why no line was found, when <see cref="End"/> is <see cref="ClearSpotEnd.NoLine"/>.</summary>
        public string GiveUp { get; set; } = string.Empty;
    }

    /// <summary>The walk of a step for a line (<see cref="ISkirmishHost.StepForLine"/>).</summary>
    internal delegate IEnumerable<ActionHandle?> LineWalk(CellFrame spot, string why, double maxSeconds, LineStepResult result, Func<bool>? doneWhen);

    /// <summary>
    /// The one step to a clear spot, the fight-back's and, under <c>shared_fight_answers = on</c>, every fight's: the nearest spot round her with a clear line (<see cref="LineSpot"/>) within the spell's range less the walk's tolerance;
    /// else a walk toward the target until its bolt has a line (<see cref="LineApproachSeconds"/>). The caller reads the line again after it.
    /// </summary>
    /// <param name="s">The session.</param>
    /// <param name="here">Where she stands, or null when not known.</param>
    /// <param name="guid">The target.</param>
    /// <param name="name">Its name.</param>
    /// <param name="wcid">Its weenie class (the spot's line test aims at its body).</param>
    /// <param name="spellId">The bolt's id.</param>
    /// <param name="spellName">The bolt's name.</param>
    /// <param name="reach">The bolt's range from her skill (ACE's <c>Player.VerifySpellRange</c>).</param>
    /// <param name="lineWhy">The shot check's reason, for the lines.</param>
    /// <param name="prefix">The fight's name in the lines.</param>
    /// <param name="walk">The fight's walk to a point.</param>
    /// <param name="log">The fight's log.</param>
    /// <param name="run">What the step did.</param>
    internal static IEnumerable<ActionHandle?> ClearSpotStep(IGameSessionView s, CellFrame? here, uint guid, string name, uint wcid, uint spellId, string spellName, double reach, string lineWhy, string prefix, LineWalk walk, Action<string> log, ClearSpotRun run)
    {
        var c = CultureInfo.InvariantCulture;
        var range = reach - JourneyTravel.ToleranceMetres;
        if (SpotRound(s, here, guid, wcid, range, out var spotWhy) is { } spot)
        {
            log(string.Create(c, $"{prefix}: no clear line to '{name}' 0x{guid:X8} ({lineWhy}): she steps to 0x{spot.CellId:X8} [{spot.Frame.Origin.X:0.#} {spot.Frame.Origin.Y:0.#} {spot.Frame.Origin.Z:0.#}], {spotWhy}, within {spellName}'s range {reach:0.#} m less the walk's tolerance {JourneyTravel.ToleranceMetres:0.#} m"));
            var result = new LineStepResult();
            var at = s.Clock.Now;
            foreach (var h in walk(spot, $"a clear line to '{name}'", LineStepSeconds, result, null))
            {
                yield return h;
            }

            run.Seconds = s.Clock.Now - at;
            run.End = result.Failure is null ? ClearSpotEnd.Stepped : ClearSpotEnd.StepFailed;
            log(result.Failure is null
                ? string.Create(c, $"{prefix}: the step for a line to '{name}' 0x{guid:X8} arrived in {run.Seconds:0.0} s; the line is checked again before the bolt")
                : string.Create(c, $"{prefix}: the step for a line to '{name}' 0x{guid:X8} did not arrive in {run.Seconds:0.0} s ({result.Failure}); the line is checked again from where she stands"));
            yield break;
        }

        var approach = new LineStepResult();
        var from = s.Clock.Now;
        var lined = false;
        log(string.Create(c, $"{prefix}: no clear line to '{name}' 0x{guid:X8} ({lineWhy}) and no spot round her has one ({spotWhy}): she walks toward it, round the wall, until her bolt has a line within {spellName}'s range {reach:0.#} m less the walk's tolerance {JourneyTravel.ToleranceMetres:0.#} m (at most {LineApproachSeconds:0} s); Life Magic only if none comes"));
        if (s.State.Objects.TryGet(guid, out var target) && target.Position is { } targetAt)
        {
            foreach (var h in walk(targetAt, $"toward '{name}' for a clear line", LineApproachSeconds, approach, () => lined = LineFromHere(s, here, guid, spellId, range)))
            {
                yield return h;
            }
        }
        else
        {
            approach.Failure = "its position is not known";
        }

        run.Seconds = s.Clock.Now - from;
        if (lined)
        {
            run.End = ClearSpotEnd.Lined;
            log(string.Create(c, $"{prefix}: the walk toward '{name}' 0x{guid:X8} found a clear line in {run.Seconds:0.0} s; the line is checked again before the bolt"));
            yield break;
        }

        run.End = ClearSpotEnd.NoLine;
        run.GiveUp = string.Create(c, $"the walk toward it found no line in {run.Seconds:0.0} s ({approach.Failure ?? "it reached its goal with no line"})");
    }

    /// <summary>The one line a fight that is not the fight-back says where <c>shared_fight_answers = report</c> would answer a blocked shot otherwise: once a target and fight.</summary>
    /// <param name="log">The fight's log.</param>
    /// <param name="said">What was said already.</param>
    /// <param name="fight">The fight asking.</param>
    /// <param name="guid">The target.</param>
    /// <param name="name">Its name.</param>
    /// <param name="verdict">The blocked verdict.</param>
    /// <param name="spot">Reads the spot the step would take, or why none (<see cref="SpotRound"/>); asked only when the line is said.</param>
    internal static void ReportShot(Action<string> log, HashSet<(uint, ShotFight)> said, ShotFight fight, uint guid, string name, in ShotVerdict verdict, Func<string> spot)
    {
        if (fight == ShotFight.FightBack || !said.Add((guid, fight)))
        {
            return;
        }

        var today = fight == ShotFight.GroundFight ? "she stays at the wall or drops it" : "she walks closer once, then drops it";
        log(string.Create(CultureInfo.InvariantCulture, $"shared fight answers (report): {fight} fight: the shot at '{name}' 0x{guid:X8} is blocked ({verdict.Why}): today {today}; the shared rule: she steps to a clear spot and shoots again (at most {ClearSpotTries} tries, then the fight's own drop); {spot()}"));
    }

    /// <summary>True when a bolt of <paramref name="spellId"/> from where she stands now flies clear to <paramref name="guid"/> within <paramref name="range"/> metres (planar, as ACE measures a spell's range): the approach's stop.</summary>
    private static bool LineFromHere(IGameSessionView s, CellFrame? at, uint guid, uint spellId, double range)
    {
        if (at is not { } here || !s.State.Objects.TryGet(guid, out var o) || o.Position is not { } it)
        {
            return false;
        }

        var (a, b) = (here.ToGlobal(), it.ToGlobal());
        var (dx, dy) = (a.X - b.X, a.Y - b.Y);
        return Math.Sqrt((dx * dx) + (dy * dy)) <= range && s.Actions.Shots?.Check(s, spellId, guid).Answer == ShotAnswer.Clear;
    }

    /// <summary>True when the line just read at <paramref name="guid"/> gave its bolt up (<see cref="AnswerNoLine"/>); the verdict is spent by this read, whatever the target (docs/session.md section 215, "The verdict is the line's").</summary>
    private bool TakeLineGaveUp(uint guid)
    {
        var gaveUp = _lineGaveUp == guid;
        _lineGaveUp = 0;
        return gaveUp;
    }

    /// <summary>
    /// The hosts' step for a line (<see cref="ISkirmishHost.StepForLine"/>): a point walk through the journey's travel seam, stepped each frame, stopped at <paramref name="maxSeconds"/>; a failure is written to
    /// <paramref name="result"/>, never thrown.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="travel">The journey's travel seam.</param>
    /// <param name="log">The host's log.</param>
    /// <param name="to">The spot as a destination.</param>
    /// <param name="why">The walk in words.</param>
    /// <param name="maxSeconds">The bound.</param>
    /// <param name="result">Why the walk did not arrive.</param>
    /// <param name="doneWhen">Read each frame: true ends the walk there, as arrived.</param>
    internal static IEnumerable<ActionHandle?> WalkForLine(IGameSessionView session, IJourneyTravel travel, Action<string> log, TeleportDestination to, string why, double maxSeconds, LineStepResult result, Func<bool>? doneWhen = null)
    {
        result.Failure = null;
        var until = session.Clock.Now + maxSeconds;
        using var leg = travel.GoTo(session, new TravelRequest(to, TravelPurpose.Cell), session.Clock.Now);
        log($"step for a line: {why}: a walk to {to.Name}");
        TravelStatus status;
        while ((status = leg.Step(session, session.Clock.Now)) == TravelStatus.Running)
        {
            if (doneWhen?.Invoke() == true)
            {
                yield break; // the walk's own goal is met before its point: the leg is disposed here, which stops her
            }

            if (session.Clock.Now > until)
            {
                result.Failure = string.Create(CultureInfo.InvariantCulture, $"not there within the step's bound {maxSeconds:0} s");
                yield break;
            }

            yield return null;
        }

        if (status != TravelStatus.Arrived)
        {
            result.Failure = leg.Failure ?? "the walk failed with no reason given";
        }
    }

    /// <summary>The spot for the step (<see cref="LineSpot"/>) on the live world, or null with why none.</summary>
    internal static CellFrame? SpotRound(IGameSessionView s, CellFrame? at, uint guid, uint wcid, double range, out string why)
    {
        var shots = s.Actions.Shots;
        if (shots?.ReachWorld(s) is not { } world)
        {
            why = "no physics world to test a spot's line";
            return null;
        }

        // the target where the shot check aims (PhysicsShotCheck: the server's last report of it, as ACE's own launch test aims at its body there), not where its body is drawn: a hovering creature's drawn place jumps
        if (at is not { } here || !s.State.Objects.TryGet(guid, out var o) || o.Position is not { } it)
        {
            why = "her position or its is not known";
            return null;
        }

        if (!LandDefs.IsOutdoorCell(here.CellId))
        {
            why = string.Create(CultureInfo.InvariantCulture, $"TODO(m6-line-step-indoor): she stands indoors (0x{here.CellId:X8}) and the spot search reads the outdoor ground only");
            return null;
        }

        return LineSpot(here, it, range, (from, step) => shots.GroundAt(in from, step), (spot, target) => world.Clear(in spot, in target, wcid), out why);
    }

    /// <summary>
    /// The nearest spot round <paramref name="here"/> with a clear line to <paramref name="target"/>: the points on <see cref="LineStepRadii"/>, <see cref="LineStepDirections"/> to a ring, nearest ring first, each placed on the ground
    /// by <paramref name="ground"/> (null: no ground there), within <paramref name="range"/> metres of the target (planar, as ACE measures a spell's range) and clear by <paramref name="clear"/>. Null with why none.
    /// </summary>
    /// <param name="here">Her feet.</param>
    /// <param name="target">The target's feet.</param>
    /// <param name="range">The farthest a spot may stand from the target, in metres.</param>
    /// <param name="ground">The ground at an offset from a point, or null.</param>
    /// <param name="clear">Whether a bolt from the first point flies clear to a body at the second.</param>
    /// <param name="why">The chosen spot, or why none, in words.</param>
    internal static CellFrame? LineSpot(CellFrame here, CellFrame target, double range, Func<CellFrame, Vector2, CellFrame?> ground, Func<CellFrame, CellFrame, bool> clear, out string why)
    {
        var goal = target.ToGlobal();
        var (probed, onGround, swept) = (0, 0, 0);
        foreach (var radius in LineStepRadii)
        {
            for (var k = 0; k < LineStepDirections; k++)
            {
                var angle = k * 2 * Math.PI / LineStepDirections;
                probed++;
                if (ground(here, new Vector2((float)(Math.Cos(angle) * radius), (float)(Math.Sin(angle) * radius))) is not { } spot)
                {
                    continue;
                }

                onGround++;
                var g = spot.ToGlobal();
                var (dx, dy) = (g.X - goal.X, g.Y - goal.Y);
                var planar = Math.Sqrt((dx * dx) + (dy * dy));
                if (planar > range)
                {
                    continue;
                }

                swept++;
                if (clear(spot, target))
                {
                    why = string.Create(CultureInfo.InvariantCulture, $"{radius:0.#} m from her and {planar:0.0} m from it, with a clear line ({swept} line(s) swept)");
                    return spot;
                }
            }
        }

        why = string.Create(CultureInfo.InvariantCulture, $"none of the {probed} point(s) within {LineStepRadii[^1]:0.#} m of her has a clear line within {range:0.#} m of it ({onGround} on the ground, {swept} line(s) swept)");
        return null;
    }
}
