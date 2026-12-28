using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Tools;
using Lifestone.Data.Magic;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M6 16 Q8 (docs/automation-engine.md section 2, "one combat entry"; the one fight-back, part 2): the quest steps are a host of the skirmish (<see cref="Skirmish"/>, the travel leg's fight-back moved out of it in Q7). The kill of a step
/// and the defence on a quest walk keep their own seek-and-walk; the casting and the staying alive are the skirmish's:
/// <list type="bullet">
/// <item><b>What the step keeps</b> (<see cref="KillBySkirmish"/>): the step's creature found near the go step's point (or the respawn waited for), the walk into
/// <see cref="CastRange"/>, the victim's last place for the loot, and the kill's own bound (<see cref="KillSeconds"/>, the survival layer's holds
/// excluded).</item>
/// <item><b>What the skirmish decides</b>: the bolt for each target by its element, the reach of each spell (Life Magic beyond the bolt's, else a run past), bolts that come to nothing given way to Harm Other, the dance under fire
/// and a spare drink when her mana is short, the components refused, the magic mode before each cast, the follow-up while a bolt travels, and its own bound.</item>
/// <item><b>Its way out on a quest step</b>: the step has no walk back, so a way out the skirmish sets due (no components, its timeout) ends the step at once by name (<c>kill: no components</c>, <c>kill: timeout</c>; on a walk,
/// <c>go: walk-fight: ...</c>, the errand's walk rule).</item>
/// <item><b>Short of mana</b>: none of these ways out is for mana (docs/autopilot-rules.md, "Staying alive"). Short of a cast's mana with no dance and no spare drink to pay it, the skirmish hands the creature back for the fight's one
/// rest where nothing attacks her (<c>recovery=rest-for-mana</c>, QuestStepLeg.Lane.cs); with that rest taken or refused it leaves the creature, and the walk, the defence or the fight in the lane goes on
/// (<see cref="ISkirmishHost.WaitsForMana"/>). The step's own creature is never left for mana: its kill keeps its wait (a held drink, the one rest) and, still short, ends the step <c>kill: no mana</c>.</item>
/// </list>
/// The session threat board provides incoming damage and the full group of attackers during combat.
/// </summary>
public abstract partial class QuestStepLeg : ISkirmishHost
{
    /// <summary>The quest steps' word in the skirmish's lines and in its failure names (<c>fight-back:quest:no-war-spell</c>).</summary>
    public const string SkirmishLeg = "quest";

    private readonly Dictionary<uint, LeftByFight> _left = [];
    private readonly List<uint> _released = [];

    private Skirmish? _skirmish;
    private uint _armed; // the step's creature, handed to the skirmish after the step's walk (0: none, a defence)
    private uint _killWcid; // the step's kind while a kill runs (0: a defence)
    private Victim? _victim;
    private string? _retreatWhy;
    private string _retreatDetail = string.Empty;
    private ManaRest? _fightRest; // the one rest for mana of the kill, defence or fight in the lane running the skirmish (none in a pull)
    private ShortOfMana? _short; // the creature the skirmish handed back short of its cast's mana

    /// <summary>A creature the skirmish left: for good, or (<c>ForRange</c>) until it attacks her again from within <c>Reach</c>.</summary>
    private readonly record struct LeftByFight(string Name, string Why, bool ForRange, double At, double Reach, int Attacks);

    /// <summary>A creature the skirmish handed back short of the mana for <c>Spell</c> (<see cref="ISkirmishHost.WaitsForMana"/>).</summary>
    private readonly record struct ShortOfMana(uint Guid, SpellInfo Spell, string Lacking, FightScenario.RecoveryOrder Order);

    /// <summary>The leg's skirmish, made at its first use; what it learns (the bolts refused, the targets whose bolts came to nothing) is the leg's.</summary>
    private Skirmish Skirmish => _skirmish ??= new Skirmish(this);

    IGameSessionView ISkirmishHost.Session => S;

    JourneyContext ISkirmishHost.Context => Context;

    AttackWatch? ISkirmishHost.Watch => null; // no travel leg tally

    LegKindRead ISkirmishHost.Kinds => Kinds;

    ShotLedger ISkirmishHost.Shots => _shots; // one ledger a leg: the step's checks, drops and the skirmish's counts


    bool ISkirmishHost.OnTheRun => false;

    bool ISkirmishHost.RetreatIsDue => _retreatWhy is not null;

    void ISkirmishHost.Log(string text) => Log(text);

    double ISkirmishHost.HeldSeconds => HeldSeconds;

    IEnumerable<ActionHandle?> ISkirmishHost.Until(Func<bool> done, double max) => Until(done, max);

    uint ISkirmishHost.RefusalSince(int mark) => ChatRefusalSince(mark);

    IEnumerable<ActionHandle?> ISkirmishHost.MagicNow() => ReadyMagic();

    IEnumerable<ActionHandle?> ISkirmishHost.FightStance() => ReadyToFight();

    void ISkirmishHost.Say(string sentence) => Say(sentence);

    IEnumerable<ActionHandle?> ISkirmishHost.PeaceNow() => []; // the kill goes to peace after its loot (KillAndLoot) and the defence after its fight (DefendIfAttacked), as before

    void ISkirmishHost.Fail(string name, string detail) => Require(Verify(false, name + ": " + detail), name);

    IEnumerable<ActionHandle?> ISkirmishHost.StepForLine(CellFrame spot, string why, double maxSeconds, LineStepResult result, Func<bool>? doneWhen) =>
        Skirmish.WalkForLine(S, Context.Travel, Log, Destination("a spot with a line", spot.CellId, spot.Frame.Origin), why, maxSeconds, result, doneWhen);

    CellFrame? ISkirmishHost.WhereSheStands() => S.State.Self.Position; // the steps' own reads measure her where the server last put her (Distance)

    bool ISkirmishHost.NextAttacker(out uint guid, out string name, out double metres) => NextToFight(out guid, out name, out metres);

    void ISkirmishHost.GatherAttackers(List<Threat.ThreatStander> into)
    {
        var query = Threat.ThreatQuery.OnHer(HostileReach.DefaultMetres, ForgetSeconds) with { Skip = _setAside ??= SetAside };
        Threat.ThreatBoard.For(S).Gather(S, in query, S.Clock.Now, into);
    }

    void ISkirmishHost.Leave(uint guid, string name, bool forRange, string why, double reach)
    {
        _left[guid] = new LeftByFight(name, why, forRange, S.Clock.Now, reach, Threat.ThreatBoard.For(S).Find(name)?.Attacks ?? 0);
        if (guid == _armed)
        {
            _armed = 0;
        }
    }

    string ISkirmishHost.NewTarget(uint guid, string name)
    {
        if (_victim is { } victim && StepsCreature(guid) && S.State.Objects.TryGet(guid, out var o) && o.Position is { } at)
        {
            (victim.Guid, victim.Name, victim.LastSeen) = (guid, o.Name ?? name, at);
        }

        return string.Create(CultureInfo.InvariantCulture, $"health {KnownHealthOf(guid)}; {(_armedSeen && guid == _armed ? "in reach (the quest's hunt)" : guid == _laneTarget ? "in her way: it stands where the walk's plan cannot go round" : StepsCreature(guid) ? "the step's creature" : PulledNow(guid) ? "of the group she pulls (M6 aggro reach)" : "an attacker (M5 D88)")}");
    }

    Autopilot.FightCause ISkirmishHost.StopsFor(uint guid) =>
        guid == _laneTarget || PulledNow(guid) ? Autopilot.FightCause.InTheWay
        : _armedSeen && guid == _armed ? Autopilot.FightCause.InSight
        : StepsCreature(guid) ? Autopilot.FightCause.TheQuest
        : Autopilot.FightCause.Attacked;

    string ISkirmishHost.LastAttackWord() => LastAttackWord();

    string ISkirmishHost.EndWhy(bool onTheRun) => "no attacker left in reach, no hostile in melee reach and no step's creature handed over (" + LastAttackWord() + ")";

    string? ISkirmishHost.RunPastAgain() => null;

    void ISkirmishHost.RetreatDue(string why, string detail)
    {
        _retreatWhy = why;
        _retreatDetail = detail;
        Log($"kill: the skirmish's way out is due: why={why}: {detail}");
    }

    bool ISkirmishHost.WaitsForMana(uint guid, SpellInfo spell, string lacking, FightScenario.RecoveryOrder order)
    {
        var own = KillsForTheStep(guid);
        var refused = _fightRest is { } rest ? RestRefusedNow(rest) : "this fight takes no rest for the mana";
        if (!own && refused is not null)
        {
            Log($"kill: recovery=rest-for-mana not taken: {refused}");
            return false; // the skirmish leaves it and she goes on
        }

        _short = new ShortOfMana(guid, spell, lacking, order);
        Log(own
            ? $"kill: {lacking}: the step's own creature is never left for mana: the kill's own wait for it ({refused ?? "the fight's one rest"})"
            : $"kill: {lacking}: nothing attacks her: the fight's one rest for the mana first, then the fight goes on; still short after it, the creature is left and she goes on");
        return true;
    }

    void ISkirmishHost.Counted(SkirmishTally what, double netted)
    {
        switch (what)
        {
            case SkirmishTally.Cast:
                Casts++;
                break;
            case SkirmishTally.Kill:
                Kills++;
                break;
            case SkirmishTally.DanceCast:
                DanceCasts++;
                break;
        }
    }

    string? ISkirmishHost.GivesUp() => null;

    /// <summary>True for the step's creature: the one handed over, or (a kill running) any of the step's kind (an attacker of the step's own kind is the step's creature, as before).</summary>
    private bool StepsCreature(uint guid) => guid != 0 && (guid == _armed || (_killWcid != 0 && WcidOf(guid) == _killWcid));

    /// <summary>True for the kill step's own creature, which is never left for mana; false in a defence, the fight in the lane and a pull, whose creature handed over is no kill's.</summary>
    private bool KillsForTheStep(uint guid) => _killWcid != 0 && StepsCreature(guid);

    /// <summary>The last attack heard on her, in words (the steps' list: each name's last notice within <see cref="ForgetSeconds"/>).</summary>
    private string LastAttackWord()
    {
        var (who, at) = (string.Empty, double.NegativeInfinity);
        foreach (var (name, heard) in _attackers)
        {
            if (heard.When > at)
            {
                (who, at) = (name, heard.When);
            }
        }

        return double.IsNegativeInfinity(at) ? "no attack heard on her in the last " + ForgetSeconds.ToString("0", CultureInfo.InvariantCulture) + " s" : string.Create(CultureInfo.InvariantCulture, $"the last attack heard on her: '{who}' {S.Clock.Now - at:0.0} s ago");
    }

    /// <summary>
    /// The next creature the skirmish fights: an attacker first (M5 D88, the steps' own list: <see cref="LiveAttacker"/>, the ones left, run past and dropped set aside), else the step's creature once the step handed it over. The step's
    /// creature's last place is kept for the loot while it is fought.
    /// </summary>
    private bool NextToFight(out uint guid, out string name, out double metres)
    {
        ReleaseLeft();
        guid = LiveAttacker();
        if (guid == 0 && _armed != 0 && (!_armedSeen || !HuntComplete) && Alive(_armed) && !PassedBy(_armed) && !_shots.IsDropped(_armed, S.Clock.Now))
        {
            guid = _armed;
        }

        if (guid == 0)
        {
            guid = PullTargetNow(); // a pull's waker while it sleeps, then each of its group chasing her (QuestStepLeg.WakeReach.cs)
        }

        if (guid == 0)
        {
            (name, metres) = (string.Empty, double.NaN);
            return false;
        }

        name = NameOf(guid);
        // The quest interaction distance is local to one landblock. A pull can
        // cross its edge, so use the same world distance as NearestAttacker.
        metres = S.State.Self.Position is { } here && S.State.Objects.TryGet(guid, out var o) && S.Live.At(o) is { } at
            ? PositionAgreement.DistanceMetres(in here, in at) : double.NaN;
        return true;
    }

    /// <summary>
    /// M6 14 caught on the run, the travel leg's rule: a creature left for its distance whose name is heard attacking her again after it was left, from within the reach it was left with (or from where she cannot read it), is no
    /// longer left; one line each. A creature given up stays left for the leg.
    /// </summary>
    private void ReleaseLeft() =>
        LeftRelease.Release(_left, _released,
            left => (left.ForRange, _attackers.TryGetValue(left.Name, out var heard)
                && LeftRelease.AttackedAgain(left.At, left.Attacks, heard.When, Threat.ThreatBoard.For(S).Find(left.Name)?.Attacks ?? 0), left.Reach),
            Skirmish.MetresToLeft,
            (guid, left) => Log(string.Create(CultureInfo.InvariantCulture, $"kill: '{left.Name}' 0x{guid:X8} was left {S.Clock.Now - left.At:0.0} s ago ({left.Why}) but attacked her again from within {left.Reach:0.#} m: it is no longer left (M6 14 caught on the run)")),
            new SharedRelease<LeftByFight>(left => left.Name, guid => S.State.Objects.TryGet(guid, out var o) && HostileReach.Names(o.Motion, S.State.Self.Guid)));

    /// <summary>
    /// <see cref="ReleaseLeft"/> for a role that swings, wherever a step looks for its attacker: one he ran past that comes into his reach and hits him stops his walk, as on a trip. For a caster only a fight-back asks it
    /// (<see cref="NextToFight"/>).
    /// </summary>
    private void ReleaseSwingable()
    {
        if (_left.Count > 0 && S.State.Policy.Role.Attack == RoleAttack.Swing)
        {
            ReleaseLeft();
        }
    }

    /// <summary>The step's failure for a way out the skirmish set due (see the class).</summary>
    private static string KillFailure(string why) => why switch
    {
        "no-components" => "kill: no components",
        "timeout" => "kill: timeout",
        _ => "kill: " + why,
    };

    /// <summary>
    /// The kill of one creature of <paramref name="wcid"/> near the go step's point, or (wcid 0) the defence against the attackers only, with the skirmish casting (see the class). Each turn: an attacker on her is fought first; else
    /// the step's creature is found, walked to and handed over for the shot check; the skirmish fights until none is left to fight or its way out is due (the step's failure by name).
    /// </summary>
    private IEnumerable<ActionHandle?> KillBySkirmish(uint wcid, string name, uint cell, Vector3 near, Victim victim, double seconds, bool waits)
    {
        foreach (var h in ReadyToFight()) { yield return h; }

        if (S.State.Policy.Role.Attack == RoleAttack.Swing)
        {
            Log($"kill: the hands hold {RoleHands.Names(S.State)}; the skirmish swings (the swing is chosen again for each target)");
        }
        else
        {
            var spell = Skirmish.BoltFor(wcid, out var bolt, out var lack);
            Require(Verify(lack != BoltLack.NoComponents, $"kill: no-components: {bolt}"), "kill: no components");
            Require(Verify(spell is not null, "kill: the spellbook holds no War Magic projectile (TODO(m6-academy-war-spell))"), "kill: no war spell");
            Log($"kill: the war spell is {spell!.Name} ({spell.Id}): {bolt}; the skirmish casts (M6 16 Q8; the bolt is chosen again for each target)");
        }

        var deadline = S.Clock.Now + seconds;
        var heldAtStart = HeldSeconds; // M6 8 (m6-survival-kill-clock): a hold by the survival layer does not count against the kill's bound
        var restedForMana = new ManaRest(); // the one rest for mana this kill or defence may take
        (_killWcid, _victim, _armed, _fightRest) = (wcid, wcid == 0 ? null : victim, 0, restedForMana);
        try
        {
            var turned = false;
            while (S.Clock.Now - (HeldSeconds - heldAtStart) < deadline)
            {
                if (turned)
                {
                    yield return null; // M6 8 L: every turn gives the frame back
                }

                turned = true;
                var (fight, inSight) = DefenceTarget(allowHunt: wcid == 0);
                var seeking = fight == 0;
                if (seeking)
                {
                    if (wcid == 0)
                    {
                        Log(Hunting ? "defend: no living attacker left and none in reach" : "defend: no living attacker left");
                        yield break;
                    }

                    var target = NearestLiving(wcid, cell, near);
                    if (target == 0)
                    {
                        if (!waits)
                        {
                            Log($"kill: no living {name} ({wcid}) stands within {SearchMetres:0} m of the point: the kill is over");
                            yield break;
                        }

                        Log($"kill: no living {name} ({wcid}) within {SearchMetres:0} m of the point; waiting up to {RespawnSeconds:0} s for one");
                        foreach (var h in Until(() => NearestLiving(wcid, cell, near) != 0 || LiveAttacker() != 0, RespawnSeconds)) { yield return h; }

                        if (NearestLiving(wcid, cell, near) == 0 && LiveAttacker() == 0)
                        {
                            Require(Verify(false, $"kill: no living {name} ({wcid}) near the point within {RespawnSeconds:0} s"), "kill: nothing to kill");
                        }

                        continue;
                    }

                    if (S.State.Objects.TryGet(target, out var seen) && seen.Position is { } pos)
                    {
                        (victim.Guid, victim.Name, victim.LastSeen) = (target, seen.Name ?? name, pos);
                    }

                    fight = target;
                }

                // M6 8 L: the mana comes before the walk (and before a defence): the stamina dance pays it, then a held drink or the fight's one rest. Still short, the step's own creature ends the step now by name (its kill's
                // wait, M6 16 Q8); any other goes to the skirmish, which leaves it short of the bolt: no fight path leaves on a mana line (docs/autopilot-rules.md, "Staying alive")
                if (inSight)
                {
                    ArmSeen(fight);
                }
                else if (seeking)
                {
                    // The step owns the approach into range.
                    if (Distance(fight) > CastRange)
                    {
                        foreach (var h in WalkTo(fight, NameOf(fight), CastRange - 3)) { yield return h; }

                        continue;
                    }

                    var aimName = NameOf(fight);
                    // The shared line check can reposition, use a non-projectile spell or leave the target.
                    _armed = fight;
                    Log($"kill: target {aimName} (0x{fight:X8}, wcid {WcidOf(fight)}) at {Distance(fight):0.0} m, health {KnownHealthOf(fight)}: handed to the skirmish (M6 16 Q8)");
                }

                (_retreatWhy, _retreatDetail, _short) = (null, string.Empty, null);
                foreach (var h in Skirmish.Run(SkirmishLeg, retreating: false, TravelLeg.NoReserveWords)) { yield return h; }

                (_armed, _armedSeen) = (0, false);
                if (_short is { } handedBack)
                {
                    // handed back short of its cast's mana (WaitsForMana): a held drink or the fight's one rest, until that cast is paid, then the fight goes on. The step's own creature still short ends the step by name; any
                    // other is left by the skirmish at its next shortfall, its rest taken
                    _short = null;
                    foreach (var h in RestForMana(handedBack, restedForMana)) { yield return h; }

                    if (!restedForMana.Recovered && KillsForTheStep(handedBack.Guid))
                    {
                        Require(Verify(false, $"kill: {handedBack.Lacking}: the step's own creature is still short after the kill's wait for the mana ({restedForMana.Why}): the step ends now"), "kill: no mana");
                    }

                    continue;
                }

                if (_retreatWhy is { } why)
                {
                    Require(Verify(false, $"kill: the skirmish's way out is due (why={why}): {_retreatDetail}"), KillFailure(why));
                }

                if (inSight && !Alive(fight))
                {
                    (deadline, heldAtStart) = (S.Clock.Now + KillSeconds, HeldSeconds); // each creature she hunts in reach has its own bound
                }

                if (wcid != 0 && victim.Guid != 0 && !Alive(victim.Guid))
                {
                    _shots.NoteDamage(victim.Guid);
                    Log($"kill: {victim.Name} (0x{victim.Guid:X8}) is dead after {Casts} cast(s) in all");
                    yield break;
                }
            }

            Require(Verify(false, $"kill: {name} not killed within {KillSeconds:0} s"), "kill: timeout");
        }
        finally
        {
            (_killWcid, _victim, _armed, _armedSeen, _fightRest, _short) = (0, null, 0, false, null, null);
        }
    }
}
