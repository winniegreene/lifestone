using System.Globalization;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Magic;
using DatReaderWriter.Enums;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M6 16 Q7 (docs/automation-engine.md section 2, "one combat entry": the skirmish, anywhere off a mapped ground): the travel leg's fight-back as an engine of its own, moved out of the leg unchanged so other callers can use it. A
/// coroutine (<see cref="Run"/>) over a small host (<see cref="ISkirmishHost"/>: which creatures to fight and leave, when the run past is judged again, when a retreat is due, where to log, and its hands). It keeps what a fight-back learns
/// for the host's lifetime: the bolts refused for a component, the targets whose bolts came to nothing, the dance's rounds.
/// <para>
/// The host releases an attacker for combat. The same <see cref="CombatAttack"/> decision as the hunt compares the bolt, other War spells, a drain and an opener.
/// The shared cast policy checks the chosen spell on every attempt. Each projectile is tracked through impact while the next cast can begin once her hands are ready. M6 14 the hovering Zefir (<c>Skirmish.Reach.cs</c>): the reach is the spell's own, ACE's range from her skill,
/// planar where the client draws both; an attacker beyond the bolt's range gets Life Magic when a Harm Other reaches it, else she runs past it at once, left until it attacks her from within her reach; a target with no cast at it in
/// <see cref="FightBackDecisionSeconds"/> is run past the same way. M6 14 caught on the run (rule 2): on the run, when the attackers the run past stopped her for are spent, it judges again there (<see cref="ISkirmishHost.RunPastAgain"/>)
/// and the fight-back goes on while it names any; the end line names what is still on her and the last attack heard (<see cref="ISkirmishHost.EndWhy"/>).
/// Ends in peace. Named failures: <c>fight-back:&lt;leg&gt;:no-war-spell</c>, and (M6 6 R1F) <c>fight-back:&lt;leg&gt;:no-magic-mode</c> when the check before a cast cannot enter the magic mode. M6 6 R1F: the bolt is one the pack holds the
/// components for (<see cref="Bolt"/>); a bolt ACE refuses for a component (0x0400) is dropped for the host and the next is picked; none left sets the retreat due (<c>no-components</c>). M6 6 E: the health under the
/// retreat line or the timeout set the retreat due (<see cref="ISkirmishHost.RetreatDue"/>) and end the fight-back; a retreating fight-back (the walk back) leaves such an attacker instead and the walk back goes on. No mana for the
/// cast, once the dance under fire and a spare drink cannot make it, sets no retreat due for any host (no fight path leaves on a mana line, docs/autopilot-rules.md "Staying alive"): the creature is left and the host goes on, unless
/// the host takes it back for its own wait for the mana (<see cref="ISkirmishHost.WaitsForMana"/>).
/// </para>
/// </summary>
/// <param name="host">What only the caller knows.</param>
internal sealed partial class Skirmish(ISkirmishHost host)
{
    /// <summary>
    /// Seconds one fight-back may take before the host retreats (<c>why=timeout</c>, M6 6 E), the dance's seconds and the steps for a line not counted: Lifestone's own bound, the one every host's fight-back reads. It counts the whole
    /// fight-back, every attacker in it, not one creature's kill.
    /// </summary>
    internal const double FightBackSeconds = 180;

    /// <summary>
    /// The fight-backs one walk makes at most (a travel leg's before it retreats, a quest walk's before it fails by name), both only when her distance to the goal is not read, and the hostiles in a quest walk's lane it fights at
    /// most. With the distance read, a walk's stops are judged by progress and by the fight (<see cref="Vitals.WalkStops"/>). Lifestone's own bound: a run attacked again and again leaves, it does not fight on.
    /// </summary>
    internal const int MaxWalkFightBacks = 8;

    /// <summary>The fight-backs a station makes at most (the heal station's pre-check, the recharge's entry): Lifestone's own bound, a wave and two stragglers; a fourth attack says the place is not quiet enough.</summary>
    internal const int MaxStationFightBacks = 3;

    /// <summary>
    /// The cap every host reads (docs/autopilot-rules.md, "Moving"): her settings file's <c>fight_back_cap</c> when it names one (<see cref="OwnerFigures.FightBackCap"/>, one cap for the walk and the
    /// station alike), else the place's own, <see cref="MaxWalkFightBacks"/> or <see cref="MaxStationFightBacks"/>.
    /// </summary>
    /// <param name="figures">Her settings file's figures, read at each ask.</param>
    /// <param name="station">True for a station's cap, false for a walk's.</param>
    internal static int FightBackCap(OwnerFigures figures, bool station) => figures.FightBackCap ?? (station ? MaxStationFightBacks : MaxWalkFightBacks);

    // A walk may be interrupted many times while still making progress. Count fights
    // only when the route host cannot report a distance. Both hosts ask before engaging.
    internal static Vitals.WalkStopVerdict OnWalk(OwnerFigures figures, IReadOnlyList<Vitals.WalkStop> stops,
        double? metres, double? routeLeft, int fights)
    {
        if (metres is { } distance)
        {
            return Vitals.WalkStops.Judge(stops, distance, figures.TriesBeforeMovingOn, routeLeft);
        }

        var cap = FightBackCap(figures, station: false);
        return new(fights >= cap, string.Create(CultureInfo.InvariantCulture,
            $"stopped by attackers {fights + 1} times (at most {cap}; her distance to the goal is not read, so the count stands)"));
    }


    /// <summary>The bound of the wait after a bolt for its kill when no line says it resolved (a wall hit, a projectile lost), counted from the bolt's arrival (<see cref="BoltWaitFor"/>): Lifestone's own.</summary>
    private const double BoltWaitSeconds = 2.0;

    /// <summary>
    /// The seconds to wait for a bolt's answer: its flight, <paramref name="metres"/> over the spell's projectile speed (<see cref="WarSpellData"/>, the weenie's MaximumVelocity; ACE's <c>GetProjectileSpeed</c>,
    /// WorldObject_Magic.cs:1898 @95ef426d), then <see cref="BoltWaitSeconds"/>. Live m6r7h 10:32:19.368 a Frost Bolt created for Gout 35.7 m off killed it at 10:32:21.601 (2.2 s on), after the 2 s wait had called it a
    /// bolt that came to nothing; 65.4 m takes 4.4 s. A spell with no projectile row waits the bound alone.
    /// </summary>
    /// <param name="spellId">The bolt's spell.</param>
    /// <param name="metres">The distance to the target when the bolt was made.</param>
    internal static double BoltWaitFor(uint spellId, double metres) =>
        WarSpellData.TryGet(spellId, out var row) && row.SpeedMetresPerSecond > 0 && metres > 0 ? (metres / row.SpeedMetresPerSecond) + BoltWaitSeconds : BoltWaitSeconds;

    /// <summary>
    /// M6 14 bolt wait: after the bolt's damage or resist line, the seconds the kill notice is given to follow it (ACE sends the death's motion and the kill text in the same tick as the killing blow's damage line or the next; Lifestone's own
    /// grace: a few frames over a tick, far under the two seconds it replaces).
    /// </summary>
    private const double KillNoticeGraceSeconds = 0.3;

    /// <summary>M6 6 R1F: the bolts ACE refused for a missing component (never cast again by this skirmish's host).</summary>
    private readonly HashSet<uint> _boltsRefused = [];
    private readonly HashSet<uint> _permanentRefusals = [];

    private IGameSessionView S => host.Session;

    private JourneyContext Context => host.Context;
    private string? Account => host.AccountName ?? Context.Facts.FormulaAccount;

    private int BoltCap => FightScenario.PlanCap(null,
        S.State.Self.Qualities.Level, Context.Facts.CombatOptions, out _);

    /// <summary>The fight-backs this skirmish made (report-only).</summary>
    internal int FoughtBack { get; private set; }

    /// <summary>The attackers the fight-backs killed (report-only).</summary>
    internal int Kills { get; private set; }

    /// <summary>The casts the fight-backs made at attackers (the walk's stops read them).</summary>
    internal int Casts { get; private set; }

    private void Log(string text) => host.Log(text);

    /// <summary>One fight-back (see the class).</summary>
    /// <param name="leg">The host's word in a failure's name and its lines.</param>
    /// <param name="retreating">True on the walk back: the retreat is never set due again; an attacker that cannot be fought is left.</param>
    /// <param name="reserveWhy">Why the fight keeps no mana reserve, in words for the first line (<see cref="TravelLeg.NoReserveWords"/>, or the host's own).</param>
    internal IEnumerable<ActionHandle?> Run(string leg, bool retreating, string reserveWhy)
    {
        FoughtBack++;
        _fireSeconds = 0;
        using var recovery = FightScenario.RecoveryFor(Context, Account, WarBoltPick.FightChance(S.State), _attackers, Picker);
        recovery.ExcludeSpells(_permanentRefusals);
        using var swings = BeginSwings();
        _drain = recovery.AttackDrain;
        _heals = recovery.AttackHeals;
        (_lineSeconds, _lineWhy) = (0, string.Empty);
        _lineSteppedFor.Clear();
        _serverNoLine.Clear(); // the server's word on a line holds for the place she had it from
        _lineGaveUp = 0; // a line's verdict holds for the one cast it was read for
        var started = S.Clock.Now;
        var casts = 0;
        var kills = 0;
        host.Watch?.BeginTally(); // M6 14 retreat attackers (rule 3): the hits this fight-back sees are the line's floor
        Log(string.Create(CultureInfo.InvariantCulture, $"fight-back {FoughtBack} on the {leg} leg{(retreating ? " (retreating)" : string.Empty)}: the walk is stopped; health {VitalWord(MageTemplate.MaxHealth)}, mana {VitalWord(MageTemplate.MaxMana)}; the way out's reserve {reserveWhy} (M5 D88: always fight back an attacker)"));
        if (swings is not null)
        {
            foreach (var h in EndEarlierSwings(swings))
            {
                yield return h;
            }
        }

        foreach (var h in host.FightStance())
        {
            yield return h;
        }

        using var pending = new PendingShots(this);
        var attempt = new CastAttempt(S.Actions, S.State, Context.Log, Context.Spells);
        uint target = 0, selected = 0;
        var tallies = new Dictionary<uint, (double Since, double Fire, int Casts)>(); // M6 14 the hovering Zefir: each target's first frame, the excused seconds then (the dance's and the steps for a line), and the casts at it (the decision window)
        var onTheRun = host.OnTheRun; // M6 14 caught on the run (rule 2): the run past named the set; when it is spent, the run past judges again here
        var rejudged = false;

        void Killed(uint guid, string name)
        {
            kills++;
            Kills++;
            host.Counted(SkirmishTally.Kill);
            Log($"fight-back: '{name}' 0x{guid:X8} is dead ({casts} {Tries} in this fight-back)");
            host.Killed(guid, name);
        }

        void Swung(uint guid) // the server took a run of swings up: it stands for a cast in the counts and in the decision window
        {
            casts++;
            Casts++;
            tallies[guid] = tallies[guid] with { Casts = tallies[guid].Casts + 1 };
            host.Counted(SkirmishTally.Cast);
        }

        string? leaving = null;
        string? EndsNow(uint guid, string name) // the loop's own ends, for a run of swings or the way to its target, which outlast many of its turns
        {
            if (S.Clock.Now - started - ExcusedSeconds > FightBackSeconds)
            {
                return "the fight-back's bound";
            }

            return retreating ? null : host.EndsTheFight() ?? (leaving = host.LeaveDue(name, guid));
        }

        while (true)
        {
            pending.ClearProposal();
            var before = kills;
            if (pending.Target is { } previous)
            {
                if (previous is { Confirmed: true, RingOthers: { } others })
                {
                    for (var i = others.Count - 1; i >= 0; i--)
                    {
                        var other = others[i];
                        // A secondary target leaving view alone is not evidence of a kill.
                        if (S.State.Objects.TryGet(other.Guid, out _) && !Alive(other.Guid))
                        {
                            others.RemoveAt(i);
                            Killed(other.Guid, other.Name);
                        }
                    }
                }

                if (!Alive(previous.Guid))
                {
                    pending.Clear();
                    Killed(previous.Guid, previous.Name);
                }
            }

            if (TakeFallen() is { } fell)
            {
                Killed(fell.Guid, fell.Name);
            }

            if (kills != before)
            {
                if (!retreating && host.GivesUp() is { } gaveUp)
                {
                    host.RetreatDue(Vitals.ApproachCost.AbandonedPrefix, gaveUp);
                    yield break;
                }
            }

            if (!retreating && host.EndsTheFight() is { } ends)
            {
                Log(string.Create(CultureInfo.InvariantCulture, $"fight-back {FoughtBack} on the {leg} leg: it ends before its next {(Swings ? "swing" : "cast")}: {ends} ({casts} {Tries}, {kills} kill(s) so far)"));
                break;
            }

            if (!pending.Ready())
            {
                yield return null;
                continue;
            }

            var found = SelectAttacker(target, out var guid, out var name, out var metres);
            if (pending.Target is { } aiming && (!found || aiming.Guid != guid))
            {
                // Finish accounting for this target before handing a kill or a different aim to the route.
                yield return null;
                continue;
            }

            if (!found)
            {
                if (!onTheRun || rejudged)
                {
                    break; // none to fight (a judgement that named a set no pick then finds, in the same frame, ends it too: never a loop without a frame)
                }

                // M6 14 caught on the run (rule 2; the owner's ruling, 2026-11-15: under attack on the run she either fights or runs, never stands between): the set is spent: the run past judges the attackers present again right here, the safety lines included; while it names any to
                // fight, this fight-back goes on in the same combat mode (no peace, no new walk)
                rejudged = true;
                if (host.RunPastAgain() is not { } again)
                {
                    break;
                }

                if (host.RetreatIsDue && !retreating)
                {
                    yield break; // a safety line on the judgement set the retreat due: the walk's retreat follows
                }

                Log(string.Create(CultureInfo.InvariantCulture, $"fight-back {FoughtBack} on the {leg} leg: the attackers it was stopped for are spent, but the run past judges again and must fight on: {again}; the fight-back goes on, no peace and no new walk ({casts} {Tries}, {kills} kill(s) so far; M6 14 caught on the run)"));
                continue;
            }

            rejudged = false;
            if (S.Clock.Now - started - ExcusedSeconds > FightBackSeconds) // M6 14 fire dance: the dance's seconds are not the attacker's, nor the steps for a line
            {
                var timedOut = string.Create(CultureInfo.InvariantCulture, $"'{name}' 0x{guid:X8} still attacks after {FightBackSeconds:0} s of fight-back ({casts} {Tries}, {kills} kill(s))");
                if (!retreating && host.WayHomeShort() is { } unlasting)
                {
                    Log($"fight-back: {timedOut}, but no way home begins under it now: {unlasting}: the fight goes on, and its bound begins again");
                    started = S.Clock.Now;
                    continue;
                }

                host.Leave(guid, name, forRange: false, "given up: " + timedOut, double.PositiveInfinity); // M6 6 E: the walk back (or the walk on, retreating) does not stop for it again
                if (!retreating)
                {
                    host.RetreatDue("timeout", timedOut);
                    yield break;
                }

                Log($"fight-back (retreating): {timedOut}: left; the walk back goes on");
                started = S.Clock.Now;
                continue;
            }

            if (!retreating && host.LeaveDue(name, guid) is not null)
            {
                yield break;
            }

            target = guid;
            if (guid != selected)
            {
                selected = guid;
                S.Actions.QueryHealth(guid, ActionSource.Host); // same selection as hunting, without delaying a ready cast
                Log(string.Create(CultureInfo.InvariantCulture, $"fight-back: target '{name}' 0x{guid:X8} at {metres:0.0} m; {host.NewTarget(guid, name)}"));
            }

            if (!tallies.TryGetValue(guid, out var tally))
            {
                tallies[guid] = tally = (S.Clock.Now, ExcusedSeconds, 0);
            }

            var planar = PlanarMetres(guid, metres); // M6 14 the hovering Zefir: ACE measures a spell's range in two dimensions (Player.VerifySpellRange)
            if (tally.Casts == 0 && S.Clock.Now - tally.Since - (ExcusedSeconds - tally.Fire) > FightBackDecisionSeconds)
            {
                // M6 14 the hovering Zefir (rule 3): no cast at it in one decision window: never a fight-back that waits on an attacker it does not hit; the next attacker, or the walk goes on. It is fought again when it catches her
                // (attacks from melee reach), not for attacking from where it stood
                RunPastOutOfReach(guid, name, Vitals.RunPast.MeleeReachMetres, string.Create(CultureInfo.InvariantCulture, $"no {(Swings ? "swing" : "cast")} at it in {FightBackDecisionSeconds:0} s of this fight-back ({planar:0.0} m off)"));
                continue;
            }

            if (swings is not null)
            {
                foreach (var h in SwingAt(swings, guid, name, leg, retreating, tally.Since, EndsNow, Swung))
                {
                    yield return h;
                }

                if (leaving is not null)
                {
                    yield break;
                }

                if (_askedAfresh)
                {
                    (_askedAfresh, tallies[guid]) = (false, (S.Clock.Now, ExcusedSeconds, 0)); // the wait for a server that did not answer is not the window of the next try
                }

                yield return null; // every turn gives the frame back
                continue;
            }

            var wcid = S.State.Objects.TryGet(guid, out var targetObject) ? targetObject.Weenie.WeenieClassId : 0u;
            var noLine = TakeLineGaveUp(guid); // the line just read gave this cast's bolt up: Life Magic takes this cast only, and the line is read again before the next (Skirmish.Line.cs)
            _lineShots.RecheckRange(guid, ShotPosition(guid), FightScenario.ShotDropMovedMetres);
            var lifeStrike = noLine || _lineShots.BoltsGivenUp(guid); // M6 14 the Zefir: its bolts came to nothing: Harm Other, which no wall stops (Vitals/LifeStrike.cs)
            FightSnapshot snapshot = default;
            var move = FightMoveKind.Bolt;
            SpellInfo? spell;
            string bolt;
            BoltLack lack;
            if (lifeStrike)
            {
                var spent = LifeSpent(guid);
                if (spent || LifeStrikeAt(recovery, guid, wcid, planar) is not { } pick)
                {
                    var bolts = noLine ? "her bolt has no line from here" : $"its bolts came to nothing {ShotLedger.WastedBeforeDrop} times in a row";
                    var none = spent
                        ? $"{bolts} and its life casts came to nothing {LifeTries} times"
                        : $"{bolts} and no life spell answers it ({_lifeWhy})";
                    if (!spent && LifeReach() is var lifeReach && lifeReach > 0 && planar > lifeReach)
                    {
                        RunPastOutOfReach(guid, name, lifeReach, none); // M6 14 the hovering Zefir: beyond every Harm Other's range: fought again with Life Magic if it attacks her from within it
                        continue;
                    }

                    if (noLine)
                    {
                        // the line belongs to the places it was read from: left until it catches her, where the line is read again (never for good)
                        RunPastOutOfReach(guid, name, Vitals.RunPast.MeleeReachMetres, none);
                        continue;
                    }

                    host.Leave(guid, name, forRange: false, "given up: " + none, double.PositiveInfinity);
                    Log(string.Create(CultureInfo.InvariantCulture, $"fight-back: '{name}' 0x{guid:X8}: {none}: left; the walk goes on (its hits are still read by the safety lines; {host.LastAttackWord()})"));
                    continue;
                }

                (spell, bolt, lack) = (pick.Spell, pick.Why, BoltLack.None);
                Log(noLine
                    ? $"fight-back: Life Magic at '{name}' 0x{guid:X8} ({planar:0.0} m) for this cast, her bolt having no line from here: {pick.Why}"
                    : $"fight-back: Life Magic at '{name}' 0x{guid:X8} ({planar:0.0} m), its bolts having come to nothing: {pick.Why}");
            }
            else
            {
                spell = Bolt(wcid, out bolt, out lack);
                if (spell is not null)
                {
                    spell = PickAttack(recovery, guid, name, wcid, planar, pending.Incoming, spell, ref bolt, out move, out var anchor, out snapshot);
                    if (anchor != guid)
                    {
                        var aim = _attackers.First(a => a.Guid == anchor);
                        (guid, name, metres, wcid) = (aim.Guid, aim.Name, aim.Metres, aim.Wcid);
                        planar = PlanarMetres(guid, metres);
                        selected = guid;
                        S.Actions.QueryHealth(guid, ActionSource.Host);
                        Log($"fight-back: ring anchor 0x{guid:X8} ({name}), the fullest in reach with a line; {host.NewTarget(guid, name)}");
                        if (!tallies.TryGetValue(guid, out tally))
                        {
                            tallies[guid] = tally = (S.Clock.Now, ExcusedSeconds, 0);
                        }
                    }
                }

                if (spell is not null && SpellReach(spell) is var reach && planar > reach)
                {
                    // M6 14 the hovering Zefir (rule 1): ACE refuses a targeted spell beyond its range (Player.VerifySpellRange, Player_Magic.cs:481-506 @95ef426d): the bolt is not cast. Life Magic when a Harm Other reaches it (rule 2),
                    // else she runs past it (rule 3)
                    var beyond = string.Create(CultureInfo.InvariantCulture, $"it stands {planar:0.0} m off (planar, as ACE measures), beyond {spell.Name}'s range {reach:0.#} m");
                    if (!LifeSpent(guid) && LifeStrikeAt(recovery, guid, wcid, planar) is { } far)
                    {
                        (spell, bolt, lifeStrike) = (far.Spell, far.Why, true);
                        Log($"fight-back: Life Magic at '{name}' 0x{guid:X8}: {beyond}; {far.Why}");
                    }
                    else
                    {
                        // fought again from within the bolt's range, or a Harm Other's when that reaches farther and only the distance kept it from her
                        var lifeReach = LifeSpent(guid) ? 0f : LifeReach();
                        RunPastOutOfReach(guid, name, planar > lifeReach ? Math.Max(reach, lifeReach) : reach, string.Create(CultureInfo.InvariantCulture, $"{beyond}, and no life spell answers it ({(LifeSpent(guid) ? $"its life casts came to nothing {LifeTries} times" : _lifeWhy)})"));
                        continue;
                    }
                }
            }

            if (lifeStrike)
            {
                move = spell is not null && DrainPicker.Ids.Contains(spell.Id) ? FightMoveKind.DrainHealth : FightMoveKind.Bolt;
                snapshot = default;
            }

            if (pending.Target is not null && (lifeStrike || spell is null))
            {
                yield return null;
                continue;
            }

            if (spell is null && lack == BoltLack.NoComponents)
            {
                // M6 6 R1F: every bolt the book holds lacks a component (the pack's check before, or ACE's 0x0400 on this leg): the fifth why, retreat at once; the walk back leaves such an attacker.
                var lacking = $"no War Magic bolt can be cast at '{name}' 0x{guid:X8}: {bolt}";
                if (!retreating)
                {
                    host.RetreatDue("no-components", lacking);
                    yield break;
                }

                host.Leave(guid, name, forRange: false, "given up: " + lacking, double.PositiveInfinity);
                Log($"fight-back (retreating): {lacking}: left; the walk back goes on");
                continue;
            }

            if (spell is null)
            {
                // M6 6 R1F (E's m6-fight-back-war-spell reworded as the rule): a book without a War Magic projectile cannot answer an attacker (M5 D88), so the leg stops by name rather than walk on under attack.
                host.Fail($"fight-back:{leg}:no-war-spell", "the spellbook holds no War Magic projectile to fight back with: the leg stops by name (the rule: no bolt, no fight-back, no walk on under attack)");
            }

            var checkedFrom = S.State.Self.Position;
            var checkedAt = S.Clock.Now;
            // The live clock advances even inside a single Step. Only a yield lets the session
            // receive a new position or impact. Retrying on elapsed time spins until shot expiry.
            var yieldedSinceCheck = false;
            var projectile = !lifeStrike && move is FightMoveKind.Bolt or FightMoveKind.War;
            if (projectile && LineBlocked(guid, name, spell!))
            {
                if (pending.Target is not null)
                {
                    yield return null;
                    continue;
                }

                foreach (var h in AnswerNoLine(guid, name, wcid, spell!, retreating))
                {
                    yield return h;
                }

                continue; // check, act, check: the attacker, the lines and the bolt are read again (Skirmish.Line.cs)
            }

            // Pay for the actual shot, including a cheaper finisher or Life Magic substitution.
            // A retreat has already committed to movement. It cannot start a recovery cycle.
            if (spell is null)
            {
                continue;
            }

            if (snapshot.TargetGuid != guid || recovery.SpellId != spell.Id)
            {
                recovery.ReadRecovery(S, guid, spell, in snapshot, _boltsRefused);
            }

            var mana = ManaNow();
            if (!retreating && mana is { } held)
            {
                if (recovery.RecoveryEnabled && recovery.BoltNeedsMana(S, S.Clock.Now))
                {
                    foreach (var h in Recover(recovery, spell!, held))
                    {
                        yieldedSinceCheck = true;
                        yield return h;
                    }

                    if (recovery.AffordableBolt is var cheaper and not 0 && Context.Spells.TryGetValue(cheaper, out var lower))
                    {
                        // Recheck reach and line on the new spell before sending it.
                        if (planar > SpellReach(lower) || LineBlocked(guid, name, lower))
                        {
                            foreach (var h in AnswerNoLine(guid, name, wcid, lower, retreating)) { yield return h; }
                            continue;
                        }

                        spell = lower;
                        snapshot = default;
                        bolt = "affordable level under fire";
                    }
                    else if (!recovery.RecoveryWaiting)
                    {
                        yield return null;
                        continue; // Re-read every attacker and the price of the next shot.
                    }

                    mana = ManaNow();
                }
            }

            if (mana is { } available && (retreating ? available < spell!.BaseMana : !recovery.CanPay(available)))
            {
                if (pending.Target is not null)
                {
                    yield return null; // A shot can still land. Keep the target until that answer before leaving it.
                    continue;
                }

                var lacking = string.Create(CultureInfo.InvariantCulture, $"mana {available} is under {spell!.Name}'s {spell.BaseMana} with '{name}' 0x{guid:X8} attacking");
                if (!retreating && host.WaitsForMana(guid, spell, lacking, recovery.LastOrder))
                {
                    yield break; // the host's own wait for the mana, then its fight again: no retreat is set due
                }

                // No fight path leaves on a mana line (docs/autopilot-rules.md, "Staying alive"): the creature is left for the host's lifetime and the host goes on; its health line and the survival layer, which still read the
                // creature's hits, decide any leave
                host.Leave(guid, name, forRange: false, "given up: " + lacking, double.PositiveInfinity);
                Log(retreating
                    ? $"fight-back (retreating): {lacking}: left; the walk back goes on"
                    : string.Create(CultureInfo.InvariantCulture, $"fight-back: {lacking}: no dance pays and no spare drink is held: left; the walk goes on (no fight path leaves on a mana line; the safety lines and the survival layer still read its hits; health {VitalWord(MageTemplate.MaxHealth)}; {host.LastAttackWord()})"));
                continue;
            }

            if (!retreating && !lifeStrike && S.State.Self.Position is { } here
                && recovery.PriorityDrain(S, S.Clock.Now, in here, guid))
            {
                foreach (var h in Recover(recovery, spell, mana ?? 0)) { yield return h; }
                yield return null;
                continue;
            }

            if (projectile && move == FightMoveKind.Bolt && snapshot.TargetGuid == guid)
            {
                pending.Propose(in snapshot, spell!);
            }

            // M6 6 R1F: the check before each cast: the magic mode (check, act, check; a refused cast left the climber out of it in live round 1); not reached is the named stop.
            foreach (var h in WarBoltPick.MagicBeforeCast(S, TravelLeg.ModeSeconds, Log))
            {
                yieldedSinceCheck = true;
                yield return h;
            }

            if (S.State.Self.Qualities.CombatMode != CombatModes.Magic)
            {
                host.Fail($"fight-back:{leg}:no-magic-mode", string.Create(CultureInfo.InvariantCulture, $"the magic mode was not reached within {TravelLeg.ModeSeconds:0} s before a bolt at '{name}' 0x{guid:X8} (the mode is {S.State.Self.Qualities.CombatMode})"));
            }

            // The walk can release Run while the body is still coasting. Never spend
            // the first ranged bolt on the line from before the stop.
            if (projectile && tally.Casts == 0 && planar > Vitals.RunPast.MeleeReachMetres && checkedFrom is { } from)
            {
                var sample = from;
                while (S.Clock.Now - checkedAt < 0.35)
                {
                    yieldedSinceCheck = true;
                    yield return null;
                    if (S.State.Self.Position is not { } current ||
                        (S.Actions.Move.IsStandingStill && current.ToGlobal().DistanceTo(sample.ToGlobal()) < 0.01))
                    {
                        break;
                    }

                    sample = current;
                }
            }

            if (!Alive(guid) || (pending.Target is not null && yieldedSinceCheck))
            {
                continue; // changing mode or stepping took time, so read the target and its incoming damage again
            }

            // Either body can move while settling or changing mode, even if our own position is unchanged.
            if (projectile && yieldedSinceCheck && LineBlocked(guid, name, spell))
            {
                foreach (var h in AnswerNoLine(guid, name, wcid, spell, retreating)) { yield return h; }
                continue;
            }

            var request = recovery.AttackRequest(S, guid, spell, move, projectile);
            var mark = (int)Math.Min(S.State.Chat.Total, int.MaxValue);
            var shot = pending.Begin(guid, name, spell, lifeStrike, metres, move);
            var end = attempt.Start(request, S.Clock.Now);
            while (end == CastEnd.Running)
            {
                yield return null;
                var tries = attempt.Report.Tries;
                var retryMark = (int)Math.Min(S.State.Chat.Total, int.MaxValue);
                end = attempt.Step(S.Clock.Now);
                if (attempt.Report.Tries > tries)
                {
                    // The final try owns the projectile and any damage, including a lower level after a fizzle.
                    mark = retryMark;
                    pending.Cancel(shot);
                    spell = Context.Spells[attempt.Report.SpellId];
                    shot = pending.Begin(guid, name, spell, lifeStrike, metres, move);
                }
            }

            if (end is CastEnd.LineBlocked or CastEnd.TargetDied || attempt.Handle is not { } handle)
            {
                pending.Cancel(shot);
                if (end is CastEnd.Cancelled or CastEnd.DryRun or CastEnd.InTheAir)
                {
                    host.Fail("fight-back:cast", attempt.Report.Why ?? end.Name());
                    yield break;
                }

                yield return null;
                continue;
            }

            casts++;
            tallies[guid] = tallies[guid] with { Casts = tallies[guid].Casts + 1 };
            Casts++; // M6 14 the crowded passage: the walk's stops read each fight-back's casts and kills
            host.Counted(SkirmishTally.Cast); // M6 14 approach cost (rule 2): the crossing's casts
            Log(string.Create(CultureInfo.InvariantCulture, $"fight-back: cast {spell.Name} ({bolt}) at '{name}' 0x{guid:X8} ({metres:0.0} m): {ScriptLeg.Describe(handle)}; health {VitalWord(MageTemplate.MaxHealth)}, mana {VitalWord(MageTemplate.MaxMana)}"));
            if (WarBoltPick.IsComponentRefusal(handle, host.RefusalSince(mark)))
            {
                _boltsRefused.Add(spell.Id); // M6 6 R1F: never cast again on this leg; the next pick follows at once
                pending.Cancel(shot);
                Log($"fight-back: {spell.Name} was refused for a missing component (0x0400): dropped for this leg; the next bolt is picked");
                continue;
            }

            var report = attempt.Report;
            if (projectile)
            {
                recovery.NoteProjectileResult(in report);
                if (end == CastEnd.ServerError && recovery.RefusedForGood(S, in report))
                {
                    _permanentRefusals.Add(spell.Id);
                    recovery.ExcludeSpells(_permanentRefusals);
                    pending.Cancel(shot);
                    Log($"fight-back: {spell.Name} repeatedly refused (0x{report.Code:X4}), dropped for this leg");
                    continue;
                }
            }

            recovery.RecoveryCastResult(in report);
            if (move == FightMoveKind.Debuff)
            {
                var retry = recovery.RetryOpener(S, guid, end, attempt.Report.Tries - attempt.Report.ManaRefusals);
                if (retry)
                {
                    pending.Cancel(shot);
                    yield return null;
                    continue;
                }

                _opened.Add(guid);
            }

            if (end is CastEnd.ManaShort or CastEnd.Busy or CastEnd.Fizzled)
            {
                pending.Cancel(shot); // Nothing was released. Never wait for an impact or count a wall hit.
                yield return null;
                continue;
            }

            pending.Confirm(shot, handle, wcid);
            if (projectile && shot.Answer is null && ServerStoppedBolt(handle, guid))
            {
                // ACE made no projectile it let fly: the launch test met the world first (WorldEntryCollision, or IsProjectileVisible false and OnCollideEnvironment; WorldObject_Magic.CreateSpellProjectiles,
                // WorldObject_Magic.cs:1828-1838 @95ef426d). Live sprint 18 22:16:28-22:17:03 UTC: six Crushing Shames at a Dark Wisp 0x8000306A, each "Clear" by the shot check and ended so, each waited 2 s for a line
                pending.Cancel(shot);
                _serverNoLine.Add(guid);
                Log(string.Create(CultureInfo.InvariantCulture, $"fight-back: the server let no bolt fly at '{name}' 0x{guid:X8} from here ({ScriptLeg.Describe(handle)}): there is no line from where she stands; no bolt is cast at it from here again"));
                continue; // check, act, check: the line is read again, the server's word first (Skirmish.Line.cs)
            }
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"fight-back {FoughtBack} on the {leg} leg: done: {host.EndWhy(onTheRun)}; casts={casts} kills={kills} s={S.Clock.Now - started:0.0}; health {VitalWord(MageTemplate.MaxHealth)}, mana {VitalWord(MageTemplate.MaxMana)}"));
        pending.ClearProposal();
        KeepClearOfStanding(leg);
        foreach (var h in host.PeaceNow())
        {
            yield return h;
        }
    }

    /// <summary>The fight-back's bolt now (<see cref="Bolt"/>: castable, its components held) and its base mana, or 0 with the reason: a term of a recharge's floor.</summary>
    /// <param name="why">The pick in words.</param>
    internal uint BoltMana(out string why)
    {
        var spell = Bolt(0, out why, out _); // no target: the old pick (the highest castable)
        return spell?.BaseMana ?? 0;
    }

    /// <summary>
    /// The fight-back's own test before a bolt, asked ahead of it: her mana now pays the bolt it would cast at a creature of <paramref name="wcid"/> (<see cref="BoltFor"/>; mana under the bolt's base mana is its no-mana branch).
    /// False with the shortfall in <paramref name="why"/>; true when it pays, when no bolt is picked (the fight-back names that itself) or when her mana is not read.
    /// </summary>
    /// <param name="wcid">The creature's weenie class, or 0.</param>
    /// <param name="why">The shortfall in words, when false.</param>
    internal bool BoltPaid(uint wcid, out string why)
    {
        why = string.Empty;
        if (BoltFor(wcid, out var pick, out _) is not { } spell || ManaNow() is not { } mana || mana >= spell.BaseMana)
        {
            return true;
        }

        why = string.Create(CultureInfo.InvariantCulture, $"mana {mana} is under {spell.Name}'s {spell.BaseMana} ({pick})");
        return false;
    }

    /// <summary>M6 16 Q8: the bolt this skirmish would cast at a creature of <paramref name="wcid"/> now (<see cref="Bolt"/>: castable, its components held, the bolts refused for its host left out; 0: no target), for a host's check before it.</summary>
    /// <param name="wcid">The creature's weenie class, or 0.</param>
    /// <param name="why">The pick in words.</param>
    /// <param name="lack">Why a null pick is null.</param>
    internal SpellInfo? BoltFor(uint wcid, out string why, out BoltLack lack) => Bolt(wcid, out why, out lack);

    private bool Alive(uint guid) =>
        guid != 0 && S.State.Objects.TryGet(guid, out var o) && o.Health is not <= 0f && o.Motion is not { Forward: WorldObjectTable.DeadMotionLowWord };

    /// <summary>
    /// The end of a fight-back: every hostile creature still standing within <see cref="NpcBodies.RouteMetres"/> of her (the reach in which the walk's plan stamps a body) is a body the next plans keep clear of
    /// (<see cref="WalkAwareness.KeepClearOf"/>, read by <see cref="NpcBodyFeed"/>), one line naming each. Live sprint 18 22:17:04-22:17:10 UTC, the Crater Pathway 0x01A7: the walk planned after fight-back 8 ran into the Dark Wisp
    /// 0x8000306A it had left 1.7 m off (the body touched it at 22:17:10.540).
    /// </summary>
    private void KeepClearOfStanding(string leg)
    {
        var board = S.State.Objects.WalkAwareness;
        if (host.WhereSheStands() is not { } here)
        {
            board.ClearKeptClear();
            Log($"fight-back {FoughtBack} on the {leg} leg: her place is not read, so no creature still standing is kept clear of on the next plan");
            return;
        }

        var c = CultureInfo.InvariantCulture;
        var at = here.ToGlobal();
        var self = S.State.Self.Guid;
        List<uint> standing = [];
        List<string> words = [];
        foreach (var o in S.State.Objects.All)
        {
            if (!HostileCreatureFeed.IsHostile(o, self) || (S.Live.At(o) ?? o.Position) is not { } p)
            {
                continue;
            }

            var g = p.ToGlobal();
            var metres = Math.Sqrt(((g.X - at.X) * (g.X - at.X)) + ((g.Y - at.Y) * (g.Y - at.Y)));
            if (metres <= NpcBodies.RouteMetres)
            {
                standing.Add(o.Guid);
                words.Add(string.Create(c, $"'{o.Name}' 0x{o.Guid:X8} at {metres:0.0} m"));
            }
        }

        board.KeepClearOf(standing);
        Log(standing.Count == 0
            ? string.Create(c, $"fight-back {FoughtBack} on the {leg} leg: no hostile creature stands within {NpcBodies.RouteMetres:0} m of her: the next plan keeps clear of none")
            : string.Create(c, $"fight-back {FoughtBack} on the {leg} leg: the next plan keeps clear of the {standing.Count} creature(s) still standing within {NpcBodies.RouteMetres:0} m, each a body on it: {string.Join(", ", words)}"));
    }

    private string VitalWord(uint id) => S.State.Self.Qualities.TryGetVitalLevels(id, out var cur, out var max) ? string.Create(CultureInfo.InvariantCulture, $"{cur}/{max}") : "unread";

    /// <summary>The mana held, or null when unread.</summary>
    private uint? ManaNow() => S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) ? mana : null;

    /// <summary>
    /// Choose a bolt for this creature within the job's cap, using the live skill and the
    /// account's component formula. Exclude permanent refusals before diagnosing missing stock.
    /// </summary>
    private SpellInfo? Bolt(uint wcid, out string why, out BoltLack lack)
    {
        var skill = GearCasts.TryCurrentSkill(S.State.Self.Qualities, MageTemplate.WarMagic, out var current, out var skillWhy) ? current : (uint?)null;
        var held = LevelFloor.HeldForAccount(S.State, MagicSchool.WarMagic, Account);
        var cap = BoltCap;
        var known = S.State.Self.Spellbook.Spells.Keys.Where(id => !_permanentRefusals.Contains(id) && (!WarSpellData.TryGet(id, out var row) || row.Level <= cap));
        var spell = WarBoltPick.ChooseCastableFor(Context.Spells, known, skill, WarBoltPick.FightChance(S.State), held, Account, _boltsRefused, wcid, out why, out lack, CasterWar.Held(S.State)); // M6 14: the line that hits this creature hardest (BoltElement), as the hunting fight's
        if (skill is null && spell is not null)
        {
            why += " (" + skillWhy + ")";
        }

        return spell;
    }
}
