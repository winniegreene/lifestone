using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Magic;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// The drain rule of the fight (M5 7 F7, the owner's D88): the soak's level-80 mage has no Melee Defense and soaks the damage. When its health is under <c>--fight-drain-under</c> (50%) and a living target is in line and range it casts
/// Drain Health Other on the target instead of a bolt, at the level <see cref="DrainPicker"/> judges best at that moment, and goes on until its health is at <c>--fight-drain-until</c> (75%); then the bolts begin again. With no target in
/// reach it casts Heal Self at the highest level the pack's scarabs pay (the keeper's heal, <see cref="VitalsMeans.HealSelf"/>). A rule of the fight for any ground (D46): the numbers are options; the targets' health and Magic Defense are the
/// ground profile's (<see cref="GroundTarget.MaxHealth"/>, <see cref="GroundTarget.MagicDefence"/>) and, for a creature its list gives none for, the bestiary's (M6 16 E1b, <see cref="TargetStatsOf"/>).
/// </summary>
/// <remarks>
/// <para><b>What the fight did before.</b> Nothing in the fight itself: it cast bolts whatever its health, and only the vitals keeper (<c>VitalsKeeper</c>, <c>VitalsMeans</c>) healed it between fights (Heal Self, kits, potions) and
/// <c>HarmHealScript</c> is the gate's test script; the rest step at 25% mana (<c>RestStep</c>) watches the health only to end a rest.</para>
/// <para><b>Mana.</b> A drain costs the level's mana, so each level has the bolt's kind of floor (<see cref="ManaOrder.FloorOf"/> at the Mana Conversion read now, plus the D88 reserve for one Stamina to Mana press and one Revitalize Self
/// press): the picker offers a level only when the mana held is at or over its floor. With no level paid the fight casts the bolt it would have (the bolt's own order has already funded it). The stamina order of D88 runs as before; the drain
/// never starts while the stamina or mana order is deciding, because it is a step of <c>Choose</c>, after <c>BoltNeedsMana</c>.</para>
/// <para><b>Landing.</b> ACE writes "You gain N points of health due to casting &lt;spell&gt; on &lt;name&gt;" (<c>WorldObject_Magic.cs</c> 853 @95ef426d), which <see cref="CastChatProof"/> reads as the proof. A resist ("&lt;name&gt; resists your spell") is no failure of the
/// rule: the next pick decides again at the live numbers. Any other end that did not land sets the rule aside for <see cref="FightDrain.AsideSeconds"/> (named), and <see cref="FightDrain.MaxInARow"/> drains in a row that did not bring the health
/// to the safe line do the same, so a lost vital update cannot empty the mana.</para>
/// </remarks>
public sealed partial class FightScenario
{
    private readonly FightDrain _drain;
    private DrainWhy _drainNoted = DrainWhy.Best;
    private bool _drainUnknownNoted;
    private string? _noDrainSourceNoted;
    private readonly uint[] _drainFloors = new uint[FightDrain.MaxLevels];
    private readonly Dictionary<uint, (int MaxHealth, int Defence)> _bestiaryStats = []; // M6 16 E1b: the bestiary's facts of each class the ground's list does not give both numbers for, read once a class (TargetStatsOf)

    /// <summary>The Drain Health Other casts that landed (<c>drains=</c>, report-only).</summary>
    public int Drains => _drain.Drains;

    /// <summary>The Heal Self casts of the rule that landed (<c>heals=</c>, report-only).</summary>
    public int Heals => _drain.Heals;

    /// <summary>The lowest health the fight saw (<c>health_min=</c>, report-only), or null before it saw any.</summary>
    public uint? HealthMin => _drain.HealthMin;

    /// <summary>The fields of the drain rule on the verdict line: <c>drains= heals= health_min=</c> (report-only).</summary>
    public string DrainFields => _drain.Fields;

    /// <summary>The drain levels the book holds and the pack pays for (a test reads it).</summary>
    internal int DrainLevelCount => _drain.Count;

    /// <summary>Reads the drain's and the heal's levels again (at the fight's start, when the level's signature changes and after each cast of the rule, which used scarabs): allocates, it reads the pack.</summary>
    private void ReadDrain(IGameSessionView session)
    {
        if (_options.ArenaHere || (_drain.UnderPercent <= 0 && !_options.LifeThrough))
        {
            return;
        }

        var self = session.State.Self;
        var held = LevelFloor.HeldForAccount(session.State, DatReaderWriter.Enums.MagicSchool.LifeMagic, _buffOptions.AccountName); // M6 1 h1: the account's formula for a school without its focus (FightRefill.Payable reads it)
        if (_drain.UnderPercent > 0)
        {
            _drain.Fill(self.Qualities, self.Spellbook, held, _buffOptions.CastChance, _refill, _buffOptions.AccountName);
        }

        if (_options.LifeThrough)
        {
            _drain.FillHarm(self.Qualities, self.Spellbook, held, _buffOptions.CastChance, _buffOptions.AccountName, SharedFightAnswers?.Invoke() ?? Autopilot.SharedFightAnswersMode.Off, line => _log.Info(LogCategory, line)); // M6 14 (m6-life-through): the Harm Other level, by the Heal Self level's rule
        }
    }

    /// <summary>
    /// M5 7 F15 (7-F3): true while D88's drain rule holds (the health under the drain line and not yet at the safe line, not set aside, a drain level known) with a target picked. The drain comes first then: the stamina refill, the
    /// pre-emptive transfer and the refill branches of the mana order wait (a Revitalize Self taking 7 s while a Slave hits a mage with 45% health is the order the owner did not ask for); the drain's own mana floors still decide.
    /// </summary>
    private bool DrainFirst(IGameSessionView session, double clock)
    {
        if (_drain.UnderPercent <= 0 || _drain.Count == 0 || _options.ArenaHere || _target == 0)
        {
            return false;
        }

        if (session.State.Objects.TryGet(_target, out var target) && DrainResist.Of(target.Weenie.WeenieClassId) <= 0)
        {
            return false; // its kind lets no drain through (an Armored Tusker's ResistHealthDrain is 0): no drain comes first, so the press and the refill stay open
        }

        return HealLineWanted(session, clock, out _, out _);
    }

    /// <summary>The drain's one test of the health line: true while the drain rule holds (the health under the line, or not yet back at its until line). The drain, the heal and the refresh's floor all ask it.</summary>
    private bool HealLineWanted(IGameSessionView session, double clock, out uint health, out uint healthMax)
    {
        (health, healthMax) = (0, 0);
        return _drain.UnderPercent > 0 && session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out health, out healthMax) && _drain.Wanted(health, healthMax, clock);
    }

    /// <summary>True when the line from <paramref name="here"/> to <paramref name="pick"/> is clear, or the fight ignores lines: the one line test of every drain pick.</summary>
    private bool DrainLineOpen(IGameSessionView session, in CellFrame here, uint pick) => _options.IgnoreLine || LineIsClear(session, in here, pick);

    /// <summary>
    /// The rule's hook in <c>Choose</c>, with a target picked and the bolt's mana order passed: true when the fight cast (or began to cast) a drain at <paramref name="guid"/> and the phase is now the drain's. Everything it reads is read
    /// now: the health, the mana, Life Magic, Mana Conversion, the target's health and the distance. False leaves the bolt to go.
    /// </summary>
    private bool DrainDecideOwn(IGameSessionView session, double clock, in CellFrame here, uint guid) // M6 16 E3.0: the old DrainDecide, unchanged; the name is now its wrapper (FightScenario.SurvivalShadow.cs)
    {
        var q = session.State.Self.Qualities;
        if (!HealLineWanted(session, clock, out var health, out var healthMax) || _drain.Count == 0)
        {
            return false;
        }

        var objects = session.State.Objects;
        if (!q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) || !GearCasts.TryCurrentSkill(q, MageTemplate.LifeMagic, out var life, out _) || !q.TryGetSkill(MageTemplate.LifeMagic, out var lifeSkill) || !objects.TryGet(guid, out var target) || target.Position is not { } at)
        {
            return false;
        }

        if (FullestDrainTarget(session, in here, q, guid, out _) is var fullest && fullest != guid && objects.TryGet(fullest, out var fuller) && StandsAt(session, fuller) is { } fullerAt)
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: drain target: {fuller.Name ?? "creature"} 0x{fullest:X8} is the fullest in reach, not the picked 0x{guid:X8}"));
            (guid, target, at) = (fullest, fuller, fullerAt); // M6 7 AN (the owner): from the fullest target in reach
        }

        var resist = DrainResistOf(target.Weenie.WeenieClassId, target.Name);
        if (resist <= 0)
        {
            // M6 14 drain resistance: a drain on this kind gives nothing (and FullestDrainTarget found no other in reach): as with no target in reach, Heal Self (HealDecide's mana and way-out checks)
            return HealDecide(session, clock, "with no target in reach that a drain takes from (the target resists drains wholly)");
        }

        ManaOrder.TryManaConversion(q, out var conversion); // read now, not at the build (allocates; the rule runs only while the health is low)
        var (maxHealth, defence) = TargetStatsOf(target.Weenie.WeenieClassId);
        if (_live.DrainOff(guid, out var offWhy))
        {
            if (offWhy != _drainOffNoted)
            {
                _drainOffNoted = offWhy;
                _log.Info(LogCategory, $"health: {health} of {healthMax} but no drain: {offWhy}"); // M5 7 F20: the measured yield gate
            }

            return false;
        }

        var fraction = 1f;
        var known = maxHealth > 0 && ReadHealth(objects, guid, clock, out fraction, out _, out _, Threat.HealthReader.FightDrain); // the one live model: the server's push or answer, less what our own casts took (M5 7 F20)
        if (!known)
        {
            fraction = 1f; // TODO(f20-floor-unknown-health): a target never told its health and with nothing dealt is assumed unhurt here, as before; the choice waited up to 1 s for the answer (HealthWait) and the yield gate bounds the harm
        }

        if ((maxHealth == 0 || defence == 0) && !_drainUnknownNoted)
        {
            _drainUnknownNoted = true;
            _log.Warn(LogCategory, $"health: the ground profile gives no {(maxHealth == 0 ? "max_health" : "magic_defence")} for target wcid {target.Weenie.WeenieClassId}; the drain pick assumes a large target where the health is unknown, and rolls a Magic Defense of 0 as ACE does, the 0.03 curve of her Life Magic alone (TODO(engine-bestiary-unknown-kind))");
        }

        // A target of unknown size is taken as far larger than the caps (the caps decide); of unknown health, as unhurt.
        var targetHealth = maxHealth > 0 ? (uint)Math.Round(maxHealth * Math.Clamp(fraction, 0f, 1f)) : 10_000u;
        var s = new DrainSituation(health, healthMax, mana, life, lifeSkill.Init + lifeSkill.Ranks, targetHealth, (uint)defence, at.ToGlobal().DistanceTo(here.ToGlobal()), resist);
        FitHeal(session, clock, mana); // the Heal Self the drain is weighed against and cast in its place
        _drain.Floors(conversion, _options.Mana, _manaReserve, _drainFloors);
        var choice = DrainPicker.Pick(_drain.Levels, _drainFloors.AsSpan(0, _drain.Count), in s);
        if (choice.Index < 0)
        {
            if (choice.Why != _drainNoted)
            {
                _drainNoted = choice.Why;
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: {health} of {healthMax} but no drain: {DrainPicker.Name(choice.Why)} (mana {mana}, Life Magic {life}, target health {targetHealth}{(known ? string.Empty : " assumed")})"));
            }

            return false;
        }

        _drainNoted = DrainWhy.Best;
        var level = _drain.Levels[choice.Index];
        if (!DrainBeatsHealSelf("health", in level, in s, guid, out _, out _))
        {
            // M5 7 F21 (D92, the owner): a drain is cast only when it would help more than Heal Self; otherwise Heal Self (a tie goes to it).
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: heal: {_drain.HealName} instead of {level.Info.Name} on 0x{guid:X8} at health {health} of {healthMax}, mana {mana}"));
            _drain.StartHeal(session, clock);
            NoteDrainStart(session, clock);
            _phase = Phase.Drain;
            return true;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: drain pick: {level.Info.Name} ({level.Info.Id}), expected heal {choice.ExpectedHeal:0.#} ({choice.HealIfLanded} if it lands), chance {choice.Chance:0.000} at Life Magic {life} against Magic Defense {(defence == 0 ? "unknown" : defence.ToString(CultureInfo.InvariantCulture))}, mana {choice.Mana} of {mana} held, target health {targetHealth}: {DrainPicker.Name(choice.Why)}"));
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: drain: {level.Info.Name} on 0x{guid:X8} at health {health} of {healthMax}"));
        _killMark = _tally.Kills;
        _targetKillMark = _tally.TargetKills;
        BeginYield(session, choice.Index, guid, clock);
        _drain.Start(session, choice.Index, guid, clock);
        _phase = Phase.Drain;
        return true;
    }

    /// <summary>
    /// The rule's hook in <c>Choose</c> when no target is in reach: Heal Self at the highest level the pack pays for and the mana allows while the health is under the safe line. True when the cast began.
    /// </summary>
    private bool HealDecideOwn(IGameSessionView session, double clock, string why) // M6 16 E3.0: the old HealDecide, unchanged; the name is now its wrapper (FightScenario.SurvivalShadow.cs)
    {
        var q = session.State.Self.Qualities;
        if (!HealLineWanted(session, clock, out var health, out var healthMax) || !_drain.HasHeal)
        {
            return false;
        }

        if (!q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) || !FitHeal(session, clock, mana))
        {
            return false; // the walk goes on; the mana comes back with the walk or the next bolt's order
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: heal: {_drain.HealName} {why} at health {health} of {healthMax}, mana {mana}"));
        _drain.StartHeal(session, clock);
        _phase = Phase.Drain;
        return true;
    }

    /// <summary>The Heal Self level for the mana held now, by <see cref="FightDrain.FitHeal"/>'s rule: true when it is payable now.</summary>
    private bool FitHeal(IGameSessionView session, double clock, uint mana) => _drain.FitHeal(mana, (PotionsInUse(session) || OrderCanPress(session, clock)) && !OrderPaidNothing(session, clock));

    /// <summary>The drain's or the heal's cast ends: counted, the scarabs it used read again, and the fight chooses again.</summary>
    private ScenarioStatus DrainStep(IGameSessionView session, double clock)
    {
        var cast = _drain.Cast!;
        var end = cast.Step(clock);
        if (end == CastEnd.Running)
        {
            return ScenarioStatus.Running;
        }

        var report = cast.Report;
        _castTally.Add(in report);
        if (end is CastEnd.Cancelled or CastEnd.DryRun)
        {
            return Fail(session, "fight: the " + (_drain.IsHeal ? "Heal Self" : _drain.IsHarm ? "Harm Other" : "Drain Health Other") + " cast was not carried out: " + (cast.LastOutcome is { } stopped ? Describe(stopped) : end + ": " + report.Why));
        }

        if (StanceRefused(session, clock, end, cast.LastOutcome, "the " + (_drain.IsHeal ? "Heal Self" : _drain.IsHarm ? "Harm Other" : "Drain Health Other") + (_emergencyCasting ? " of the emergency" : string.Empty)))
        {
            (_emergencyCasting, _lifeCasting) = (false, false); // M6 sprint (m6-stance-every-cast): no miss for the emergency, no set-aside of the drain rule
            return ScenarioStatus.Running;
        }

        var q = session.State.Self.Qualities;
        q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var healthMax);
        var targetGone = !_drain.IsHeal && TargetGone(session.State.Objects, _drain.TargetGuid);
        var emergency = _emergencyCasting; // M5 7 F16 (D91): the emergency drain never sets the drain rule aside and never walks away
        _emergencyCasting = false;
        if (emergency)
        {
            EmergencyEnded(end, clock);
        }

        if (end == CastEnd.TargetDied)
        {
            _tally.NoteTargetDiedMidCast(); // M5 7 D124: 0x042C on a drain is the bolt's case: counted apart, never a miss
        }

        var through = _lifeCasting; // M6 14 (m6-life-through): its casts have their own bounds and their own lines; they never set the drain rule aside
        _lifeCasting = false;
        if (through)
        {
            _drain.EndedThrough(end);
        }
        else
        {
            _drain.Ended(end, targetGone, health, healthMax, report.Why ?? string.Empty, clock, emergency);
        }

        NoteDrainEnded(session, clock, end.Succeeded()); // M5 7 F10: the heal's measured seconds a health point
        ReadDrain(session);
        if (through && LifeThroughEnded(session, clock, end, report.Why ?? string.Empty, targetGone))
        {
            return ScenarioStatus.Running; // the kill notice came with the cast: settled as the bolt's kill is (FightScenario.LifeThrough.cs)
        }

        if (targetGone)
        {
            _deadSince = clock;
            _log.Info(LogCategory, $"the target 0x{_target:X8} is dead or gone; waiting for the kill notice");
            _phase = Phase.DeadWait;
        }
        else
        {
            _phase = Phase.Choose;
        }

        return ScenarioStatus.Running;
    }

    /// <summary>
    /// The fullest creature in reach of the drain's longest level (the emergency's reading, <see cref="EmergencyTarget"/>), or 0 when none is: Life Magic unread, or no creature within that reach.
    /// <paramref name="picked"/> is not a fallback: a drain cast past its range is refused by ACE (Player_Magic.cs 485-505 @95ef426d: init plus ranks, the spell's range constant and mod).
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="here">Where she stands.</param>
    /// <param name="q">Her qualities.</param>
    /// <param name="picked">The fight's target, named in the log when it is not the one returned.</param>
    /// <param name="metres">The distance to the creature returned, or 0.</param>
    private uint FullestDrainTarget(IGameSessionView session, in CellFrame here, PlayerQualities q, uint picked, out float metres)
    {
        metres = 0;
        if (!q.TryGetSkill(MageTemplate.LifeMagic, out var lifeSkill))
        {
            NoteNoDrainSource($"health: no drain source: Life Magic is not read (the target 0x{picked:X8} is not drained blind)");
            return 0;
        }

        var reach = 0f;
        foreach (ref readonly var level in _drain.Levels)
        {
            reach = Math.Max(reach, CastRange(level.Info, lifeSkill.Init + lifeSkill.Ranks));
        }

        var best = EmergencyTarget(session, in here, reach, out _, out metres);
        if (best == 0)
        {
            NoteNoDrainSource(string.Create(CultureInfo.InvariantCulture, $"health: no drain source: no creature a drain takes from within the drain's reach {reach:0.#} m (the target 0x{picked:X8} is not one)"));
        }

        return best;
    }

    /// <summary>Logs why no drain source was found, once until the reason changes.</summary>
    private void NoteNoDrainSource(string why)
    {
        if (!string.Equals(_noDrainSourceNoted, why, StringComparison.Ordinal))
        {
            _noDrainSourceNoted = why;
            _log.Info(LogCategory, why);
        }
    }

    /// <summary>
    /// The maximum health and Magic Defense of creature class <paramref name="wcid"/>: the fight's one read of a target's facts. M6 16 E1b (docs/automation-engine.md stage E1, m6-plan.md D139; the owner, 2026-11-15: a creature's
    /// numbers are known data, never assumed): each of the two in this order. The maximum health: the ground profile's target row (<see cref="GroundTarget.MaxHealth"/>), else the class's appraisal when the picker has read it
    /// (<see cref="WireMaxHealth"/>, M6 7 AN), else the bestiary's (<see cref="Bestiary.Find"/>: a profile's <c>max_health</c> first, then the world database's creature table). The Magic Defense: the ground profile's target row
    /// (<see cref="GroundTarget.MagicDefence"/>), else the bestiary's (the table's, as ACE computes it). A row that does not say one of the two (the den's avoided kinds carry neither) is read on as a class with no row is.
    /// </summary>
    /// <remarks>
    /// <para>0 is left only for what none of them holds: a weenie class the bestiary does not hold at all (no creature weenie of the pinned world database's tables; M6 16 E1e took the belt's cattle in) keeps the answer
    /// the fight gave before (the appraisal's health or 0, Magic Defense 0), and <see cref="BestiaryStatsOf"/> names it once, loudly.</para>
    /// <para>Allocation-free: a class whose row says both costs the list's scan as before; any other costs two dictionary reads (the appraisal's and the facts kept at the class's first read).</para>
    /// </remarks>
    private (int MaxHealth, int Defence) TargetStatsOf(uint wcid)
    {
        var (health, defence, listed) = (0, 0, false);
        var targets = _ground.Targets;
        for (var i = 0; i < targets.Count; i++)
        {
            if (targets[i].Wcid == wcid)
            {
                (health, defence, listed) = (targets[i].MaxHealth, targets[i].MagicDefence, true);
                break;
            }
        }

        var rowHealth = health;
        if (health <= 0 && _wireMaxHealth.TryGetValue(wcid, out var wire))
        {
            health = wire;
        }

        if ((health > 0 && defence > 0) || wcid == 0)
        {
            return (health, defence); // the ground's row says both, as before (class 0 is no creature: the policy asks it of a ground with no target and no pick)
        }

        if (!_bestiaryStats.TryGetValue(wcid, out var kind))
        {
            kind = BestiaryStatsOf(wcid, listed, rowHealth, defence, health);
        }

        return (health > 0 ? health : kind.MaxHealth, defence > 0 ? defence : kind.Defence);
    }

    /// <summary>M6 16 E1b: the fight's read of a creature class's maximum health and Magic Defense (<see cref="TargetStatsOf"/>; a test reads it).</summary>
    internal (int MaxHealth, int Defence) TargetFacts(uint wcid) => TargetStatsOf(wcid);

    /// <summary>
    /// M6 16 E1b: the bestiary's maximum health and Magic Defense of class <paramref name="wcid"/>, read once a class a fight and kept (0 for what the bestiary does not hold). One line the first time: the kind's name, its class and
    /// the two numbers "from the bestiary", so a live log shows where a creature outside the ground's list gets its facts; a class the bestiary does not hold at all is the loud stub, <c>TODO(engine-bestiary-unknown-kind)</c>, named once.
    /// Allocates (the line and the kept entry): only at a class's first read.
    /// </summary>
    private (int MaxHealth, int Defence) BestiaryStatsOf(uint wcid, bool listed, int rowHealth, int rowDefence, int heldHealth)
    {
        var why = !listed ? "does not list it"
            : rowHealth <= 0 && rowDefence <= 0 ? "lists it with no max_health and no magic_defence"
            : rowHealth <= 0 ? "lists it with no max_health"
            : "lists it with no magic_defence";
        (int MaxHealth, int Defence) stats;
        var numbers = KindNumbers.Of(wcid); // M6 16 E1e: the bestiary's two numbers and their words, shared with the legs' read (LegKindRead)
        if (numbers.Kind is { } kind)
        {
            stats = (numbers.MaxHealth ?? 0, Math.Max(0, numbers.MagicDefence ?? 0));
            var health = numbers.HealthWords("its appraisal's when the picker has read one, else assumed as an unknown kind's");
            var defence = numbers.DefenceWords;
            var line = string.Create(CultureInfo.InvariantCulture, $"target facts: {kind.Identity.Name} (class {wcid}): {health}, {defence}, from the bestiary; the ground {_ground.Key} {why}{(rowHealth > 0 ? string.Create(CultureInfo.InvariantCulture, $" (its row's max_health {rowHealth} stands)") : heldHealth > 0 ? string.Create(CultureInfo.InvariantCulture, $" (the class's appraisal, {heldHealth}, stands for the health)") : string.Empty)}{(rowDefence > 0 ? string.Create(CultureInfo.InvariantCulture, $" (its row's magic_defence {rowDefence} stands)") : string.Empty)}");
            if (!numbers.Complete)
            {
                _log.Warn(LogCategory, line);
            }
            else
            {
                _log.Info(LogCategory, line);
            }
        }
        else
        {
            if (_view is null)
            {
                return (0, 0); // before the fight sees the world its class cannot be named: the first read in the fight names it
            }

            stats = (0, 0);
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"TODO(engine-bestiary-unknown-kind): {numbers.NotHeldWords(ClassName(wcid))} and the ground {_ground.Key} {why}: its maximum health is its appraisal's when the picker has read one, else unknown (the emergency then takes {EmergencyUnknownTargetHealth}, the drain pick and the life casts a large target), and its Magic Defense is taken as 0 (unknown: rolled as ACE rolls a Magic Defense of 0, the 0.03 curve of her skill alone, for a drain and a bolt alike); named once"));
        }

        _bestiaryStats[wcid] = stats;
        return stats;
    }

    /// <summary>The name of the first object of class <paramref name="wcid"/> the world holds, for a line written once a class.</summary>
    private string ClassName(uint wcid)
    {
        foreach (var o in _view!.State.Objects.All)
        {
            if (o.Weenie.WeenieClassId == wcid && !string.IsNullOrEmpty(o.Name))
            {
                return o.Name;
            }
        }

        return "a creature";
    }
}

/// <summary>
/// The drain rule's state (M5 7 F7): the levels of Drain Health Other the book holds and the pack pays for, the Heal Self level, the hysteresis between the two health lines, the cast in flight and the counts. Allocation-free except
/// <see cref="Fill"/>, which reads the pack, and the strings of the log lines.
/// </summary>
internal sealed class FightDrain
{
    /// <summary>The levels offered at most (<see cref="DrainPicker.Ids"/>).</summary>
    public const int MaxLevels = 7;

    /// <summary>The seconds the rule is set aside after a cast that did not land or a run of drains that did not bring the health to the safe line (Lifestone's own, as the refill's <see cref="FightRefill.AsideSeconds"/>).</summary>
    public const double AsideSeconds = FightScenario.RestAsideSeconds;

    /// <summary>The drains and heals in a row, none of them ending the low state, after which the rule is set aside: Lifestone's own bound, a few times what a run from half the health to three quarters needs.</summary>
    public const int MaxInARow = 8;

    /// <summary>Lifestone's own cast time for every level until the cast times are measured (<c>TODO(m5-drain-cast-time)</c>): equal across the line, so the score compares expected heals.</summary>
    public const double CastSeconds = 1.0;

    private static readonly CastRules Rules = CastRules.Utility(3);

    private readonly IReadOnlyDictionary<uint, SpellInfo> _spells;
    private readonly ILogSink _log;
    private readonly DrainLevel[] _levels = new DrainLevel[MaxLevels];
    private readonly int[] _index = new int[MaxLevels];
    private int _count;
    private SpellInfo? _heal;
    private int _healIndex = -1;
    private SpellInfo? _harm;
    private int _harmIndex = -1;
    private CastAttempt? _cast;
    private CastChatProof? _proof;
    private bool _active;
    private double _asideUntil = double.NegativeInfinity;
    private int _inARow;
    private uint _healthMin = uint.MaxValue;

    /// <summary>The rule over the SpellTable's spells.</summary>
    /// <param name="spells">The SpellTable's spells.</param>
    /// <param name="log">Where it logs.</param>
    /// <param name="underPercent"><c>--fight-drain-under</c>: 0 is off.</param>
    /// <param name="untilPercent"><c>--fight-drain-until</c>.</param>
    public FightDrain(IReadOnlyDictionary<uint, SpellInfo> spells, ILogSink log, int underPercent, int untilPercent)
    {
        (_spells, _log, UnderPercent, UntilPercent) = (spells, log, underPercent, Math.Max(underPercent, untilPercent));
    }

    /// <summary>The health share under which the rule starts, in percent (0: off).</summary>
    public int UnderPercent { get; }

    /// <summary>The health share at which it ends, in percent.</summary>
    public int UntilPercent { get; }

    /// <summary>M6 16 E3.0: true while a run of the rule stands (started at or under <see cref="UnderPercent"/>, not yet at <see cref="UntilPercent"/>): the hysteresis as <see cref="Wanted"/> last left it. A read: it moves nothing.</summary>
    public bool Active => _active;

    /// <summary>M6 16 E3.0: how often <see cref="Fill"/> has read the levels (a reader that keeps a level of its own reads again when this moves).</summary>
    public int Fills { get; private set; }

    /// <summary>The drains that landed.</summary>
    public int Drains { get; private set; }

    /// <summary>The Heal Self casts of the rule that landed.</summary>
    public int Heals { get; private set; }

    /// <summary>The levels offered.</summary>
    public int Count => _count;

    /// <summary>The levels offered, lowest first.</summary>
    public ReadOnlySpan<DrainLevel> Levels => _levels.AsSpan(0, _count);

    /// <summary>True when a Heal Self level is known and paid for.</summary>
    public bool HasHeal => _heal is not null;

    /// <summary>The Heal Self level's name.</summary>
    public string HealName => _heal?.Name ?? "Heal Self";

    /// <summary>The Heal Self level's spell id, or 0 (M5 7 F19: its seed heal is read by level).</summary>
    public uint HealId => _heal?.Id ?? 0;

    /// <summary>The Heal Self level's power (M5 7 F21: its cast chance), or 0.</summary>
    public uint HealPower => _heal?.Power ?? 0;

    /// <summary>The most mana the Heal Self level needs.</summary>
    public uint HealCeiling => _heal is null ? 0 : GearCasts.ManaCeiling(_heal, 0);

    /// <summary>True while the cast in flight (or last) is a Heal Self.</summary>
    public bool IsHeal { get; private set; }

    /// <summary>M6 14 (<c>m6-life-through</c>): true while the cast in flight (or last) is a Harm Other.</summary>
    public bool IsHarm { get; private set; }

    /// <summary>M6 14: the Harm Other level <see cref="FillHarm"/> chose, or null: none is known, cast at the chance and paid for by the pack.</summary>
    public SpellInfo? Harm => _harm;

    /// <summary>M6 14: why <see cref="Harm"/> is null (<see cref="VitalsMeans.Pick"/>'s words: no level is known, none reaches the chance, none the pack can pay for); empty with a level.</summary>
    public string HarmWhy { get; private set; } = "Harm Other: not read yet";

    private readonly HashSet<(uint, uint)> _harmSaid = [];

    /// <summary>The spell of the cast in flight (or last).</summary>
    public string LastName { get; private set; } = "Drain Health Other";

    /// <summary>The target of the drain in flight (or last).</summary>
    public uint TargetGuid { get; private set; }

    /// <summary>The attempt, for the stop.</summary>
    public CastAttempt? Cast => _cast;

    /// <summary>The lowest health the fight saw, or null before it saw any.</summary>
    public uint? HealthMin => _healthMin == uint.MaxValue ? null : _healthMin;

    /// <summary>The fields of the verdict line: <c>drains= heals= health_min=</c> (report-only).</summary>
    public string Fields => string.Create(CultureInfo.InvariantCulture, $"drains={Drains} heals={Heals} health_min={(HealthMin is { } min ? min.ToString(CultureInfo.InvariantCulture) : "n/a")}");

    /// <summary>Notes the health held (the verdict's <c>health_min=</c>).</summary>
    /// <param name="health">The health.</param>
    public void Note(uint health)
    {
        if (health < _healthMin)
        {
            _healthMin = health;
        }
    }

    /// <summary>
    /// True while the rule holds at <paramref name="clock"/>: the health under <see cref="UnderPercent"/> starts it and it holds until the health is at <see cref="UntilPercent"/> (the hysteresis), unless it is set aside. Integer arithmetic, no allocation.
    /// </summary>
    /// <param name="health">The health.</param>
    /// <param name="max">The maximum health.</param>
    /// <param name="clock">The session clock.</param>
    public bool Wanted(uint health, uint max, double clock)
    {
        if (UnderPercent <= 0 || max == 0)
        {
            return false;
        }

        if (!_active && (ulong)health * 100 <= (ulong)max * (uint)UnderPercent) // M6 7 AN: at or below the line
        {
            _active = true;
        }
        else if (_active && (ulong)health * 100 >= (ulong)max * (uint)UntilPercent)
        {
            _active = false;
            _inARow = 0;
        }

        return _active && clock >= _asideUntil;
    }

    /// <summary>
    /// M6 14 upkeep mana: true while a cast that did not land holds the rule set aside (<see cref="AsideSeconds"/>). The vitals policy reads it: live 2026-11-14 02:04:32 UTC, a Drain Health Other out of range was chosen again every
    /// 50 ms for 1.3 s (26 casts refused 0x0550), the policy offering the levels the rule had just set aside.
    /// </summary>
    /// <param name="clock">The session clock.</param>
    public bool AsideAt(double clock) => clock < _asideUntil;

    /// <summary>
    /// Fills the levels (Drain Health Other I to VII the book knows, the SpellTable and the transfer rows hold, and the pack pays for under the level floor) and the Heal Self level (the highest known one the pack pays for whose chance at the
    /// current Life Magic reaches <paramref name="castChance"/>). The picker, not this, weighs the chance of a drain at the moment of the cast.
    /// </summary>
    /// <param name="q">The player's qualities.</param>
    /// <param name="book">The spellbook, or null (every level counts as known).</param>
    /// <param name="held">What the pack holds when the level floor applies, else null.</param>
    /// <param name="castChance">The least cast chance of the Heal Self level.</param>
    /// <param name="payable">The refill, whose <see cref="FightRefill.Payable"/> names a level the pack cannot pay for, once.</param>
    /// <param name="accountName">M6 1 w: the account's name (<see cref="BuffOptions.AccountName"/>), so the Heal Self pick judges a pack without the Life focus on the account's full formula (<see cref="VitalsMeans.Pick"/>); null: the foci formula (today's rule).</param>
    public void Fill(PlayerQualities q, Spellbook? book, IReadOnlyDictionary<uint, int>? held, double castChance, FightRefill payable, string? accountName = null)
    {
        Fills++;
        _count = 0;
        var ids = DrainPicker.Ids;
        for (var i = 0; i < ids.Count && _count < _levels.Length; i++)
        {
            if ((book is not null && !book.Knows(ids[i])) || !_spells.TryGetValue(ids[i], out var info) || DrainPicker.RowOf(ids[i]) is not { } row)
            {
                continue;
            }

            if (!payable.Payable(held, info, "Drain Health Other", i))
            {
                continue;
            }

            _index[_count] = i;
            _levels[_count++] = new DrainLevel(info, row, CastSeconds);
        }

        _heal = null;
        _healIndex = -1;
        (_fitCount, _top) = (0, null);
        if (book is not null && VitalsMeans.Pick(q, book, _spells, VitalsLine.HealSelf, castChance, out _, held, accountName) is { } heal) // M6 1 w: the guard that handed Pick the pack only when the Life focus was held is gone; Pick takes the account (h2)
        {
            _heal = heal;
            _healIndex = IndexOf(VitalsMeans.HealSelf, heal.Id);
            _top = (heal, _healIndex);
            for (var i = _healIndex; i >= 0; i--) // the levels at or under it that the book knows and the pack pays for: the emergency falls back to them when the mana is short
            {
                var id = VitalsMeans.HealSelf[i];
                if (book.Knows(id) && _spells.TryGetValue(id, out var lower) && (held is null || !LevelFloor.ShortOf(held, lower, out _, accountName)))
                {
                    _fit[_fitCount++] = (lower, i);
                }
            }
        }
    }

    private readonly (SpellInfo Info, int Index)[] _fit = new (SpellInfo, int)[VitalsMeans.HealSelf.Count];
    private int _fitCount;
    private (SpellInfo Info, int Index)? _top;

    /// <summary>The index in <paramref name="ceilings"/> (highest level first) of the first level whose mana ceiling the mana pays, or -1.</summary>
    /// <param name="ceilings">Each level's mana ceiling, highest level first.</param>
    /// <param name="mana">The mana held now.</param>
    internal static int BestPayable(ReadOnlySpan<uint> ceilings, uint mana)
    {
        for (var i = 0; i < ceilings.Length; i++)
        {
            if (mana >= ceilings[i])
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// The one rule of the Heal Self level every heal reads (the fight's emergency and normal heal, the vitals guard's pick and its race): the top level <see cref="Fill"/> offered while a held mana drink or a press can pay
    /// it, since the mana order pays for the full heal first (the owner, 2026-12-08); with neither, the highest offered level the mana held pays now. False, with the top level kept, when no offered level is payable now.
    /// </summary>
    /// <param name="mana">The mana held now.</param>
    /// <param name="manaComes">True when a held mana drink or a press can pay the top level.</param>
    public bool FitHeal(uint mana, bool manaComes)
    {
        if (_top is not { } top)
        {
            return false;
        }

        (_heal, _healIndex) = top;
        if (manaComes)
        {
            return mana >= GearCasts.ManaCeiling(top.Info, 0);
        }

        Span<uint> ceilings = stackalloc uint[_fitCount];
        for (var i = 0; i < _fitCount; i++)
        {
            ceilings[i] = GearCasts.ManaCeiling(_fit[i].Info, 0);
        }

        var at = BestPayable(ceilings, mana);
        if (at < 0)
        {
            return false;
        }

        (_heal, _healIndex) = _fit[at];
        return true;
    }

    /// <summary>
    /// M6 14 (<c>m6-life-through</c>): reads the Harm Other level: the highest the book holds whose cast chance at the current Life Magic reaches <paramref name="castChance"/> and whose components the pack pays for under the
    /// level floor, as <see cref="Fill"/> reads the Heal Self level (<see cref="VitalsMeans.Pick"/>). Allocates (the reasons are strings): called where <see cref="Fill"/> is, never per frame.
    /// </summary>
    /// <param name="q">The player's qualities.</param>
    /// <param name="book">The spellbook, or null (no level: an arena run reads none).</param>
    /// <param name="held">What the pack holds when the level floor applies, else null.</param>
    /// <param name="castChance">The least cast chance.</param>
    /// <param name="accountName">The account's name (<see cref="BuffOptions.AccountName"/>), as <see cref="Fill"/> takes it.</param>
    /// <param name="mode"><c>shared_fight_answers</c>: on reads the level by the one rule the Life Magic strike reads (<see cref="WarBoltPick.TopLevel"/> with <see cref="WarBoltPick.ComponentFloor"/>); report keeps <see cref="VitalsMeans.Pick"/> and says once where the two differ.</param>
    /// <param name="log">Where report says it.</param>
    public void FillHarm(PlayerQualities q, Spellbook? book, IReadOnlyDictionary<uint, int>? held, double castChance, string? accountName = null, Autopilot.SharedFightAnswersMode mode = Autopilot.SharedFightAnswersMode.Off, Action<string>? log = null)
    {
        (_harm, _harmIndex, HarmWhy) = (null, -1, "Harm Other: the spellbook is not read");
        if (book is null)
        {
            return;
        }

        var harm = VitalsMeans.Pick(q, book, _spells, VitalsLine.HarmOther, castChance, out var why, held, accountName);
        if (mode != Autopilot.SharedFightAnswersMode.Off && GearCasts.TryCurrentSkill(q, MageTemplate.LifeMagic, out var skill, out _))
        {
            var floor = WarBoltPick.ComponentFloor(held, accountName);
            var ids = VitalsMeans.HarmOther;
            var top = WarBoltPick.TopHarmOther(id => book.Knows(id) ? _spells.GetValueOrDefault(id) : null, skill, castChance, floor is null ? null : info => floor(info) is null);
            var shared = top >= 0 ? _spells[ids[top]] : null;
            if (mode == Autopilot.SharedFightAnswersMode.On)
            {
                harm = shared;
                why = shared is null ? "Harm Other: no known level reaches the chance with the components held" : string.Empty;
            }
            else if (shared?.Id != harm?.Id && _harmSaid.Add((shared?.Id ?? 0u, harm?.Id ?? 0u)))
            {
                log?.Invoke($"shared fight answers (report): the Harm Other level for the drain: today {harm?.Name ?? "none"}; the shared rule (the top level she can cast and holds the components for) {shared?.Name ?? "none"}");
            }
        }

        HarmWhy = why;
        if (harm is not null && HarmOtherRows.RowOf(harm.Id) is not null)
        {
            (_harm, _harmIndex) = (harm, IndexOf(VitalsMeans.HarmOther, harm.Id));
        }
    }

    /// <summary>Each offered level's mana floor at the Mana Conversion read now: the bolt's kind of floor (<see cref="ManaOrder.FloorOf"/>) plus the reserve, at most the level's ceiling.</summary>
    /// <param name="conversion">The caster's Mana Conversion now (0: untrained).</param>
    /// <param name="options">The mana order's options.</param>
    /// <param name="reserve">The mana kept for one transfer press and one Revitalize Self press (D88).</param>
    /// <param name="floors">Where the floors go, one per offered level.</param>
    public void Floors(uint conversion, ManaOrderOptions options, uint reserve, uint[] floors)
    {
        for (var i = 0; i < _count; i++)
        {
            var info = _levels[i].Info;
            var ceiling = GearCasts.ManaCeiling(info, 0);
            floors[i] = options.On ? Math.Min(ceiling, ManaOrder.FloorOf(ceiling, info.Power, ceiling, conversion, options, (info.Flags & SpellFlags.IgnoresManaConversion) != 0) + reserve) : ceiling;
        }
    }

    /// <summary>Starts the drain: level <paramref name="level"/> of the offered levels at <paramref name="guid"/>.</summary>
    /// <param name="session">The session.</param>
    /// <param name="level">The level's index among those offered.</param>
    /// <param name="guid">The target.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="attack">True for the picker's drain as an attack (M5 7 F10): it is no cast of the low-health run, so it does not count toward <see cref="MaxInARow"/>.</param>
    public void Start(IGameSessionView session, int level, uint guid, double clock, bool attack = false)
    {
        _cast ??= new CastAttempt(session.Actions, session.State, _log, _spells);
        _proof ??= new CastChatProof(session.State, _spells);
        (IsHeal, IsHarm, TargetGuid, LastName) = (false, false, guid, _levels[level].Info.Name);
        _inARow += attack ? 0 : 1;
        _cast.Start(new CastRequest { Levels = DrainPicker.Ids, Index = _index[level], Target = guid, Rules = Rules, Purpose = "fight drain", Proof = _proof }, clock);
    }

    /// <summary>Starts a Heal Self at the level <see cref="Fill"/> chose (untargeted, as the refill's Revitalize Self).</summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    public void StartHeal(IGameSessionView session, double clock)
    {
        _cast ??= new CastAttempt(session.Actions, session.State, _log, _spells);
        _proof ??= new CastChatProof(session.State, _spells);
        (IsHeal, IsHarm, TargetGuid, LastName) = (true, false, 0, HealName);
        _inARow++;
        _cast.Start(new CastRequest { Levels = VitalsMeans.HealSelf, Index = _healIndex, Rules = Rules, Purpose = "fight heal", Proof = _proof }, clock);
    }

    /// <summary>
    /// M6 14 (<c>m6-life-through</c>): starts Harm Other at the level <see cref="FillHarm"/> chose, at <paramref name="guid"/>. No cast of the low-health run: it does not count toward <see cref="MaxInARow"/>. Its proof is ACE's
    /// "With &lt;spell&gt; you drain N points of health from &lt;name&gt;." (<c>WorldObject_Magic.cs:548</c> @95ef426d), which <see cref="CastChatProof"/> reads; a resist is "&lt;name&gt; resists your spell" (<c>:192</c>).
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="guid">The target.</param>
    /// <param name="clock">The session clock.</param>
    public void StartHarm(IGameSessionView session, uint guid, double clock)
    {
        _cast ??= new CastAttempt(session.Actions, session.State, _log, _spells);
        _proof ??= new CastChatProof(session.State, _spells);
        (IsHeal, IsHarm, TargetGuid, LastName) = (false, true, guid, _harm?.Name ?? "Harm Other");
        _cast.Start(new CastRequest { Levels = VitalsMeans.HarmOther, Index = _harmIndex, Target = guid, Rules = Rules, Purpose = "fight harm", Proof = _proof }, clock);
    }

    /// <summary>
    /// M6 14 (<c>m6-life-through</c>): the end of one of its casts: a landed Drain Health Other is counted with the others (<c>drains=</c>); nothing sets the drain rule aside and nothing is logged here (the rule's own line
    /// says how it ended, and counts its Harm Other casts).
    /// </summary>
    /// <param name="end">The cast's end.</param>
    public void EndedThrough(CastEnd end)
    {
        if (end == CastEnd.Landed && !IsHarm)
        {
            Drains++;
        }
    }

    /// <summary>Notes the end of a cast: a landing is counted; a resist is the next pick's to decide on; any other end that did not land, or a run of casts that did not end the low state, sets the rule aside (named).</summary>
    /// <param name="end">The cast's end.</param>
    /// <param name="targetGone">True when the drained target died.</param>
    /// <param name="health">The health after it.</param>
    /// <param name="healthMax">The maximum health.</param>
    /// <param name="why">Why it did not land (the report's), or empty.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="emergency">True for a cast of the emergency drain (M5 7 F16): a cast that did not land is named and does not set the rule aside.</param>
    public void Ended(CastEnd end, bool targetGone, uint health, uint healthMax, string why, double clock, bool emergency = false)
    {
        var name = IsHeal ? "Heal Self" : "Drain Health Other";
        if (end == CastEnd.TargetDied)
        {
            // M5 7 D124: 0x042C, the target died during the wind-up (ACE no longer held it at the release): the cast never left the hand, so it neither landed nor missed; the next pick decides.
            _log.Info(FightScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: {name} did not leave the hand: its target died during the wind-up ({why}); not a miss, the next pick decides"));
            return;
        }

        if (end == CastEnd.InTheAir)
        {
            // M6 14 airborne: the body was in the air past the cast's bound: the moment's, not the spell's; the rule is not set aside and the next pick decides.
            _log.Info(FightScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: {name} was held in the air ({why}); not a miss and the rule is not set aside, the next pick decides"));
            return;
        }

        if (end.Succeeded() || targetGone)
        {
            if (IsHeal)
            {
                Heals++;
            }
            else
            {
                Drains++;
            }

            _log.Info(FightScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: {name} landed; health {health} of {healthMax} now"));
            if (_inARow >= MaxInARow && _active)
            {
                _asideUntil = clock + AsideSeconds;
                _inARow = 0;
                _log.Warn(FightScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: {MaxInARow} casts in a row left the health at {health} of {healthMax}; the drain rule is set aside {AsideSeconds:0} s"));
            }

            return;
        }

        if (end == CastEnd.Resisted)
        {
            _log.Info(FightScenario.LogCategory, "health: " + name + " was resisted; the next pick decides again");
            return;
        }

        if (emergency)
        {
            _log.Warn(FightScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: {name} did not land ({end.Name()}: {why}); the emergency casts again"));
            return;
        }

        _asideUntil = clock + AsideSeconds;
        _inARow = 0;
        _log.Warn(FightScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"health: {name} did not land ({end.Name()}: {why}); the drain rule is set aside {AsideSeconds:0} s: the bolts go on"));
    }

    private static int IndexOf(IReadOnlyList<uint> ids, uint id)
    {
        for (var i = 0; i < ids.Count; i++)
        {
            if (ids[i] == id)
            {
                return i;
            }
        }

        return -1;
    }
}
