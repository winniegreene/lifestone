using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The own buff pass of a character that casts none (<see cref="CharacterPolicy.NoOwnBuffs"/>), or nothing in the field. A station that ends at once stands in the place of a pass with nothing to do, wherever the outer loop begins one,
/// so what follows a pass follows here.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The log line's prefix.</summary>
    internal const string OwnPassPrefix = "buff: own pass: ";

    private int _ownPassSaidIn = -1; // the cycle the skip was last said in: a cycle has one visit home

    private HandsMove _handsSaid;
    private int? _windsSaid;

    /// <summary>Each frame, for a role that swings: the panel says what a swap for its own buffs does with the weapon and the shield, whichever station runs the pass.</summary>
    private void NoteHands(IGameSessionView session)
    {
        if (session.State.Policy.Role.CastsInTheField)
        {
            return;
        }

        var aside = HandsAside.Of(session.State);
        var wind = SecondWind.Of(session.State);
        if (wind.Moves != (_windsSaid ??= wind.Moves))
        {
            _windsSaid = wind.Moves;
            if (wind.Last is { Did.Casts: > 0 } last)
            {
                Plain = AutopilotPlain.TurnedHealth(last.Did.Took, last.Did.Gave, last.Healed, last.InFight);
                _story.Add(_clock, Plain.Story!);
            }
        }

        if (wind.Holds(_clock))
        {
            _handsSaid = aside.Move; // the hands move for the spell, not for the buffs
        }

        if (aside.Move == _handsSaid)
        {
            return;
        }

        _handsSaid = aside.Move;
        if ((aside.Move == HandsMove.TakingUp ? _handsTakeUp : aside.InWords(session.State)) is { } hands && AutopilotPlain.Hands(aside.Move, hands, aside.ManaSpent, SwapQuiet.Blocks(session, session.Clock.Now) is not null, aside.Uncast) is { } plain)
        {
            Plain = plain;
            if (plain.Story is { } line)
            {
                _story.Add(_clock, line);
            }
        }
    }

    private HandsRun? _handsBack;
    private IStationRun? _swapUnder; // the station under which the open swap began: its pass closes it
    private double _handsBackAfter = double.NegativeInfinity;
    private int _handsNotFilled; // tries in a row that left a hand empty
    private string? _handsTakeUp; // what goes into the empty hand, for the panel
    private string? _lackSaid;

    /// <summary>The seconds before the hands are tried again after they could not be filled. Lifestone's own.</summary>
    private const double HandsAgainSeconds = 30;

    /// <summary>
    /// The one place where weapon and shield come back to a role that swings. A swap for a cast whose pass is gone closes here in any state: its station was ended from outside (an attacker, a watchdog, a retreat, an order), or its
    /// own way back failed. A hand that is empty for any other reason (<see cref="RoleHands.Missing"/>) is filled at each known state and before each station. True while the hands are being filled; nothing else runs until they are,
    /// so no fight begins with a caster in the hand. A death fills them by its own steps.
    /// </summary>
    /// <remarks>
    /// A try that leaves a hand empty is made again after <see cref="HandsAgainSeconds"/>, in the station under way (<see cref="StationGoesOn"/>) or before the next. A piece the server never lets him hold ends so: without a weapon his
    /// fight is refused by name, and the recovery table ends that; without his shield he goes on, as every judgement of a fight reads what his hands do hold.
    /// </remarks>
    private bool HandsComeBack(IGameSessionView session)
    {
        var state = session.State;
        if (state.Policy.Role.CastsInTheField || _deathSeen || _state == AutopilotState.Death || _audit is not null || _wornRestorer is not null || _phase is not (RunPhase.Known or RunPhase.Vitals or RunPhase.Peace or RunPhase.Running))
        {
            _handsBack = null;
            return false;
        }

        var aside = HandsAside.Of(state);
        if (_handsBack is null)
        {
            var wind = SecondWind.Of(state);
            if (wind.Holds(_clock))
            {
                return false; // its caller gives them back
            }

            if (wind.Dropped(_clock))
            {
                wind.Stop(session, _clock, "its caller is gone");
            }

            var open = HandsAside.Open(state);
            var missing = !open && _phase is RunPhase.Known or RunPhase.Peace ? RoleHands.Missing(state) : default;
            if (!open)
            {
                _swapUnder = null;
                if (!missing.Any)
                {
                    _handsNotFilled = _phase is RunPhase.Known or RunPhase.Peace ? 0 : _handsNotFilled;
                    return false;
                }
            }

            if (_clock < _handsBackAfter
                || (open && _run is { } run && !aside.Left && ReferenceEquals(_swapUnder ??= run, run))
                || (_phase == RunPhase.Running && _handsNotFilled > 0 && StationGoesOn(session)))
            {
                return false;
            }

            _log.Warn(LogCategory, open
                ? $"hands: a swap for a cast is open and its pass is over ({StateName(_state)} state): the hands hold {RoleHands.Names(state)}; {aside.InWords(state)} come back before anything else"
                : $"hands: a hand is empty ({StateName(_state)} state): the hands hold {RoleHands.Names(state)}; {missing.InWords} in the pack: into the hands before anything else");
            (aside.Move, _handsTakeUp) = open ? (HandsMove.TakingBack, null) : (HandsMove.TakingUp, missing.InWords);
            _handsBack = new HandsRun();
        }

        var status = _handsBack.Step(session, _clock);
        if (status == HandsStatus.Running)
        {
            return true;
        }

        var notFilled = status == HandsStatus.Failed || RoleHands.Missing(state).Any;
        (_handsNotFilled, _handsBackAfter) = notFilled ? (_handsNotFilled + 1, _clock + HandsAgainSeconds) : (0, double.NegativeInfinity);
        aside.Left |= notFilled; // no pass is left to close the swap, so the time alone holds the next try
        var said = $"hands: {(notFilled ? string.Create(CultureInfo.InvariantCulture, $"not filled, {_handsNotFilled} time(s) in a row") : "filled")}: {_handsBack.Why}{(_handsBack.Gap is { } gap ? "; missing: " + gap : string.Empty)}";
        if (status == HandsStatus.Failed || _handsBack.Gap is not null)
        {
            _log.Warn(LogCategory, said);
        }
        else
        {
            _log.Info(LogCategory, said);
        }

        (_handsBack, _swapUnder, aside.Move) = (null, null, HandsMove.None);
        return false;
    }

    /// <summary>
    /// True when the station under way is not held up by another try: <see cref="RecoveryTable.RepeatStopCount"/> of them failed in a row, or only the shield is missing and something can attack him, as his fight stands still while
    /// his hands are filled.
    /// </summary>
    private bool StationGoesOn(IGameSessionView session) =>
        _handsNotFilled >= RecoveryTable.RepeatStopCount || (RoleHands.Armed(session.State) && SwapQuiet.Blocks(session, session.Clock.Now) is not null);

    /// <summary>Says once on the panel that no buffs of his own are cast for now and why; <paramref name="lack"/> is <see cref="BuffCycle.HandsLack"/>'s answer.</summary>
    private void NoteLack(string? lack)
    {
        if (lack == _lackSaid)
        {
            return;
        }

        _lackSaid = lack;
        if (lack is not null)
        {
            var why = NoPassWhy(lack);
            Plain = new PlainNow(Plain.Doing, why, null);
            _story.Add(_clock, why);
        }
    }

    private static string NoPassWhy(string lack) => AutopilotPlain.NoPassWhy(noCaster: lack == "caster-missing");

    /// <summary><paramref name="words"/> of a sentence that promise the character's own pass, or nothing for a character whose pass is passed over.</summary>
    private string WithOwnPass(string words) => _session?.State.Policy.NoOwnBuffs is not null ? string.Empty : words;

    /// <summary>
    /// The station in place of <paramref name="spec"/> when it is a pass the character casts none of, or one that would cast nothing now (<see cref="BuffCycle.PassCastsNow(double, List{string})"/>, for a role that casts nothing in the
    /// field); null: the factory makes the station.
    /// </summary>
    private SkippedPass? OwnPassSkipped(StationSpec spec)
    {
        if (spec.Kind != StationKinds.Buff || _session is not { } session)
        {
            return null;
        }

        if (session.State.Policy.NoOwnBuffs is { } why)
        {
            if (_ownPassSaidIn != _cycle)
            {
                _ownPassSaidIn = _cycle;
                _log.Info(LogCategory, $"{OwnPassPrefix}passed over: {why}: the buff bot's lines stand alone");
            }

            return new SkippedPass(spec.Name, Why: null);
        }

        if (session.State.Policy.Role.CastsInTheField)
        {
            return null;
        }

        var reads = BuffReads(session, inFight: JourneyStations.FieldOptions(spec, new BuffOptions(), _ground).FieldDamageTypes is not null); // the lines the station would read
        if (reads.PassCastsNow(_clock, _homePassCasts) != 0)
        {
            return null;
        }

        var lack = reads.HandsLack();
        _log.Info(LogCategory, $"{OwnPassPrefix}passed over: {NoCastWhy(reads, reads.LinesDue, "no line is due")}: {ManaWords(session)}");
        return new SkippedPass(spec.Name, lack is not null ? NoPassWhy(lack) : reads.LinesDue ? AutopilotPlain.BuffsUnpaidWhy : AutopilotPlain.NoBuffDueWhy);
    }

    /// <summary>Why a pass begun now would cast nothing, for the log: what the hands lack, else the mana when lines are <paramref name="due"/>, else <paramref name="none"/>. A role that casts in the field has only the last.</summary>
    private static string NoCastWhy(BuffCycle reads, bool due, string none) => reads.HandsLack() ?? (due ? "the mana does not pay for the lines that are due" : none);

    /// <summary>The due lines as the log names them: those under the margin, then those that stand at a lower level than he casts now.</summary>
    private static string DueInWords(IReadOnlyList<string> due, string[] stronger, double marginSeconds)
    {
        var off = string.Create(CultureInfo.InvariantCulture, $"{string.Join(';', due.Except(stronger))} under the {marginSeconds:0.#} s margin");
        return stronger.Length == 0 ? off : (stronger.Length == due.Count ? string.Empty : off + ", ") + string.Join(';', stronger) + " at a higher level than the one that stands";
    }

    /// <summary>
    /// <paramref name="fight"/> when it keeps the buff lines up itself, or null. It does so with casts between its kills, so only for a role that casts in the field. A role that swings puts its weapon away for a pass, so its fight stops
    /// for one instead, where nothing can reach it (<see cref="SwapQuiet"/>).
    /// </summary>
    private static IBuffRefreshFight? KeepsItsLines(IGameSessionView session, IStoppableFight? fight) => session.State.Policy.Role.CastsInTheField ? fight as IBuffRefreshFight : null;

    /// <summary>Why the fight is not stopped for a buff pass now, or null: a hostile in reach, and for a role that swings whatever keeps a caster out of its hands. Its pass asks the same before the hands are emptied.</summary>
    private string? PassWaits(IGameSessionView session) =>
        !session.State.Policy.Role.CastsInTheField ? SwapQuiet.Blocks(session, session.Clock.Now) : HostileInReach(out var what) ? what : null;

    /// <summary>
    /// True when the upkeep's pass goes before the keeper's: a role that swings heals from its pack or by lying down for minutes, and the quiet the pass needs may not last them. The keeper's pass follows it, before the fight.
    /// </summary>
    private bool PassGoesFirst(AutopilotState state) => state == AutopilotState.Upkeep && _session is { } session && !session.State.Policy.Role.CastsInTheField;

    /// <summary>
    /// Takes back the stop asked for a pass when what the pass waits for is gone before the fight's safe point, so what came while the last corpse was emptied is fought. The lines are due again at the next quiet. A role that casts in the
    /// field is never stopped for a pass that waits.
    /// </summary>
    private bool PassStopTakenBack(IGameSessionView session, IStoppableFight fight)
    {
        if (session.State.Policy.Role.CastsInTheField || fight.StopReason is not { } reason || (reason != BuffMargin && reason != PassOwed) || PassWaits(session) is not { } what || !fight.WithdrawStop(reason))
        {
            return false;
        }

        _fightStop = null;
        _log.Info(LogCategory, $"autopilot fight: the stop for the buff pass is taken back: {what}: {session.State.Policy.Role.Title} fights on");
        return true;
    }

    /// <summary>
    /// True when a fight-back that stands in for the upkeep goes on as the hunt, for a role that swings: at its lull something can still reach him, so the pass could not run, and he would leave a creature half dead to rest beside it.
    /// </summary>
    private bool FightBackGoesOn(AutopilotState standsFor)
    {
        if (standsFor != AutopilotState.Upkeep || _session is not { } session || session.State.Policy.Role.CastsInTheField || PassWaits(session) is not { } what)
        {
            return false;
        }

        _keeperBack = null;
        _log.Info(LogCategory, $"autopilot keeper: the lull came ({LastHitNow()}), but {what}: the upkeep waits, and the fight-back goes on as the hunt");
        return true;
    }

    /// <summary>
    /// True while a role that swings rests before its next pull. A pass in the middle would end the rest, and the fight after it would not take it up again: it asks by the first line, not by the one a rest goes to. The rest is over
    /// long before the line lapses.
    /// </summary>
    private static bool RestsFirst(IGameSessionView session, IStoppableFight? fight) => !session.State.Policy.Role.CastsInTheField && fight is FightScenario { PullRestWaiting: true };

    /// <summary>A pass that needs nothing, casts nothing and ends well at its first step.</summary>
    /// <param name="Name">The station's name.</param>
    /// <param name="Why">Why he goes on without it, in a player's words; null when the character casts no buffs of its own.</param>
    private sealed record SkippedPass(string Name, string? Why) : IStation, IStationRun
    {
        public StationNeeds Needs => StationNeeds.None;

        public string Stage => "done";

        public string? Failure => null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => true;

        public IStationRun Start(JourneyContext context) => this;

        public ScenarioStatus Step(IGameSessionView session, double now) => ScenarioStatus.Succeeded;

        public string VerdictFields() => "pass=skipped";
    }
}
