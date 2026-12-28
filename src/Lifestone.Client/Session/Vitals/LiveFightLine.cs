using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Vitals;

/// <summary>A creature attacking her or in reach, as the line from the attackers present reads it (M6 14 retreat attackers).</summary>
/// <param name="Guid">Its guid.</param>
/// <param name="Wcid">Its weenie class id (its facts are looked up by it, <see cref="CreatureFacts"/>).</param>
/// <param name="Name">Its name.</param>
/// <param name="Metres">Its distance, centre to centre.</param>
public readonly record struct PresentAttacker(uint Guid, uint Wcid, string Name, double Metres);

/// <summary>One outcome of a creature's arms on her (<see cref="LiveFightLine.ArmedOn"/>).</summary>
/// <param name="Attack">What it holds and the attack ACE makes with it.</param>
/// <param name="Timing">Its attack times with that in its hands.</param>
/// <param name="Factor">What reaches her of the hit: her armour and resistance against its damage type.</param>
/// <param name="PerSecond">The damage a second of a spawn that holds it.</param>
public readonly record struct ArmedOutcome(ArmedAttack Attack, AttackTiming Timing, double Factor, double PerSecond);

/// <summary>A creature's damage on her over the outcomes of its arms, each at its chance (<see cref="LiveFightLine.ArmedOn"/>).</summary>
/// <param name="PerSecond">The mean damage a second over the outcomes.</param>
/// <param name="LargestHit">The largest hit of any outcome: a critical of its hit through what reaches her, or its largest spell.</param>
/// <param name="Outcomes">Each outcome's read.</param>
public sealed record ArmedOnHer(double PerSecond, double LargestHit, IReadOnlyList<ArmedOutcome> Outcomes)
{
    /// <summary>See <see cref="KindOnHer.AtNone"/>.</summary>
    public double AtNone { get; init; }

    /// <summary>See <see cref="KindOnHer.StaminaPerSecond"/>.</summary>
    public double StaminaPerSecond { get; init; }

    /// <summary>See <see cref="KindOnHer.InPeace"/>.</summary>
    public BlowsInPeace InPeace { get; init; }

    /// <summary>The read in words: each outcome's chance, what it holds, its hit, factor and timing.</summary>
    public string Words()
    {
        var c = CultureInfo.InvariantCulture;
        var parts = Outcomes.Select(o => string.Create(
            c,
            $"{o.Attack.Chance:0.###} {o.Attack.Attack?.Kind ?? "nothing that attacks"}: {o.PerSecond:0.##}/s (hit {o.Attack.Attack?.Hitter.Hit ?? 0}, factor {o.Factor:0.####}, {o.Timing.Short()})"));
        return string.Create(c, $"over its arms (creature-arms.json): {string.Join("; ", parts)}: {PerSecond:0.##}/s, largest hit {LargestHit:0.#}");
    }
}

/// <summary>A creature's derived damage on her (<see cref="LiveFightLine.DerivedOn"/>).</summary>
/// <param name="PerSecond">Its damage a second.</param>
/// <param name="LargestHit">Its largest hit: a critical through what reaches her (over its arms, its largest spell too).</param>
/// <param name="Timing">Its one timing, or null when it is read over its arms.</param>
/// <param name="Factor">What reaches her of its hit with its one timing; NaN over its arms.</param>
/// <param name="Armed">Its read over its arms, or null.</param>
public readonly record struct KindOnHer(double PerSecond, double LargestHit, AttackTiming? Timing, double Factor, ArmedOnHer? Armed)
{
    /// <summary>Its damage a second on one who swings while he has no stamina, whom every attack hits; 0 for a role that casts its attack.</summary>
    public double AtNone { get; init; }

    /// <summary>What its attacks take of the stamina of one who swings a second (<c>Player.TakeDamage</c>, <c>OnEvade</c>); 0 for a role that casts its attack.</summary>
    public double StaminaPerSecond { get; init; }

    /// <summary>What it does to one who swings while he stands in peace mode; nothing for a role that casts its attack.</summary>
    public BlowsInPeace InPeace { get; init; }

    /// <summary>How it was read, in words.</summary>
    public string Words() => Armed is { } armed
        ? armed.Words()
        : string.Create(CultureInfo.InvariantCulture, $"{Timing?.Short()}, factor {Factor:0.####}");

    /// <summary>The mean seconds between two attacks of one of it: its timing's, or over its arms each outcome's at its chance; NaN when neither is read.</summary>
    public double AttackSeconds
    {
        get
        {
            if (Armed is { } armed)
            {
                var (weight, sum) = (0.0, 0.0);
                foreach (var o in armed.Outcomes)
                {
                    if (o.Attack.Chance > 0 && o.Timing.Seconds > 0)
                    {
                        (weight, sum) = (weight + o.Attack.Chance, sum + (o.Attack.Chance * o.Timing.Seconds));
                    }
                }

                return weight > 0 ? sum / weight : double.NaN;
            }

            return Timing is { Seconds: > 0 } timing ? timing.Seconds : double.NaN;
        }
    }

    /// <summary>True when one of it can attack her from past melee reach: a missile or a spell in its timing, or in any outcome of its arms; true when its timing is not read or not derived, the safe side.</summary>
    public bool Afar
    {
        get
        {
            if (Armed is { } armed)
            {
                foreach (var o in armed.Outcomes)
                {
                    if (o.Attack.Chance > 0 && FromAfar(o.Timing))
                    {
                        return true;
                    }
                }

                return false;
            }

            return Timing is not { } timing || FromAfar(timing);
        }
    }

    private static bool FromAfar(AttackTiming t) => !t.Derived || t.Ranged || (!t.Spells.IsDefaultOrEmpty && t.Spells.Any(s => s.Share > 0));
}

/// <summary>
/// M6 14 holding safety (the owner, 2026-11-13: every number about how she fights is computed at run time from her live state and the creatures' facts): the derived fight line (<see cref="FightLines.Derive"/>) read on her live state, one
/// reader a run or a leg. The autopilot's retreat line and health floor and the travel legs' retreat ask it; a <see cref="DerivedLine.Derived"/> line wins over the profile's hand-sized <c>fight.retreat_health_percent</c> (the reader's caller
/// logs that the profile's value is ignored); a place whose targets carry no attack facts is not derived and the caller's own line stands, named.
/// <list type="bullet">
/// <item><b>The place:</b> its hardest hitter (<see cref="HuntingGround.HardestHitter"/>: a target's <c>d_val</c>, <c>d_var</c> and Strength, each with its source) and the pack the ladder's survey names for it (<c>health.pack</c> of the rung
/// whose ground it is, else 1, <c>TODO(m6-pack-past-the-cave)</c>).</item>
/// <item><b>Her armour:</b> the worn pieces' appraisals (<see cref="ArmorReport.Read(IReadOnlyList{WornPiece}, uint, out int)"/>, each piece's protection against the hit's own damage type; a piece not appraised is left out, the safe side, and counted),
/// the body armour of her registry (<see cref="FightLines.BodyArmour"/>), and the Impenetrability and that type's bane the session's <see cref="ArmourBuffLedger"/> holds on every worn piece (the lowest across them). Read once each
/// <see cref="ArmourReadSeconds"/> a type, and at once when her registry changes.</item>
/// <item><b>Her resistance:</b> her registry's multipliers against the hit's own damage type (<see cref="FightLines.ResistanceMod"/>), read again whenever the registry changes: a landed Tusker's Gift (ResistBludgeon x2.85, 240 s) raises the line
/// at the next read and its removal lowers it.</item>
/// <item><b>The fight's measure:</b> the damage a second and the biggest recent hit the caller's <see cref="RecentHits"/> reads.</item>
/// </list>
/// M6 14 retreat attackers (live 2026-11-14 10:59:18 UTC, the climber's death on the Holding's approach: the run leg's line was the Holding's Rampager, bludgeon, under the bot's bludgeon protection, 10%, while two Infected Assailers, acid,
/// were on her): <see cref="ReadAttackers"/> derives the line from the creatures actually attacking or in reach, each by its own facts looked up by weenie class across every profile (<see cref="CreatureFacts"/>), its own damage type, her armour
/// and her live resistance to that type; a creature with no facts gives the general fallback (<see cref="FightLines.GeneralFallbackPercent"/>), named; the measured hits are its floor. <see cref="FactorFor"/> is the same read for one damage
/// type, the approach check's (<see cref="ApproachCheck"/>).
/// </summary>
public sealed class LiveFightLine
{
    /// <summary>Seconds between two reads of the worn pieces and the item lines (Lifestone's own: they change with an equip, an appraisal or a cast, never inside a second; the resistance and the health are read on every call).</summary>
    public const double ArmourReadSeconds = 1;

    /// <summary>The armour line names of the session's ledger (<see cref="ArmourBuffLedger"/>; the buff profile's names).</summary>
    private const string ImpenetrabilityLine = "Impenetrability";

    private const string BludgeonBaneLine = "Bludgeon Bane";

    private static readonly uint[] TypeBits = [0x1, 0x2, 0x4, 0x8, 0x10, 0x20, 0x40];

    private HuntingGround? _ground;
    private LadderHitter? _hitter;
    private uint _types;
    private int _pack = 1;
    private ImmutableArray<EnchantmentDesc> _enchantments;
    private double _body;
    // the armour by type, four times over (Worst): as she stands, with no armour magic on her pieces, with no body armour, with neither
    private readonly double[] _armourAt = [.. Enumerable.Repeat(double.NegativeInfinity, 4 * TypeBits.Length)];
    private readonly ArmourRead[] _armour = [.. Enumerable.Repeat(new ArmourRead(double.NaN, 0, 0, 0, 0, null), 4 * TypeBits.Length)];
    private readonly Func<uint, double> _spellResistance;
    private readonly Func<uint, double> _standing;

    /// <summary>A reader with no timings until its owner gives them (<see cref="Times"/>).</summary>
    public LiveFightLine() => (_spellResistance, _standing) = (bits => Resistance(_enchantments, bits), bits => Vulnerability(_enchantments, bits));

    /// <summary>
    /// M6 14 attack timing: the creatures' attack timings the lines read (<see cref="CreatureAttackTimes.For"/> of the session's dats, set by the reader's owner); <see cref="CreatureAttackTimes.None"/> until then, each creature's line then
    /// the named 2.75 s fallback.
    /// </summary>
    public CreatureAttackTimes Times { get; set; } = CreatureAttackTimes.None;

    /// <summary>M6 14 attack timing: her resistance against a spell of the DamageType bits given (her registry's, as last read; a spell takes no armour).</summary>
    public Func<uint, double> SpellResistance => _spellResistance;

    /// <summary>The vulnerability on her now against a spell of the DamageType bits given (her registry's, as last read), for <see cref="AttackTiming.Laid"/>.</summary>
    public Func<uint, double> SpellVulnerability => _standing;

    /// <summary>The line now on <paramref name="ground"/> for the character of <paramref name="state"/>.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="ground">The ground (its targets' facts, its profile line).</param>
    /// <param name="now">The session clock.</param>
    /// <param name="incoming">The fight's measure of the hits (default: none measured).</param>
    public DerivedLine Read(GameState state, HuntingGround ground, double now, in IncomingRead incoming)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ground);
        if (!ReferenceEquals(ground, _ground))
        {
            _ground = ground;
            _hitter = ground.HardestHitter(out _types);
            _pack = PackOf(ground);
        }

        var q = state.Self.Qualities;
        var healthMax = q.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var max) ? max : 0u;
        if (_hitter is null)
        {
            return FightLines.Derive(new FightLineInput(ground.Key, healthMax, null, _pack, double.NaN, 1, 0, 0, ground.FightRetreatHealthPercent));
        }

        Registry(q.Enchantments);
        var passes = PassesOf(_hitter.Wcid);
        var type = Worst(state, now, _types, out var armour, out var resistance, passes.Armour, passes.Life, ShieldAgainst(state, _hitter.Wcid));
        var timing = Times.Of(_hitter.Wcid, _hitter.Name);
        var input = new FightLineInput(ground.Key, healthMax, _hitter, _pack, armour.Factor, resistance, incoming.PerSecond, incoming.BiggestHit, ground.FightRetreatHealthPercent)
        {
            LeaveSeconds = RecallWayOut.SecondsOf(state.Policy.Role),
            Timing = timing,
            SpellPerSecond = timing.SpellPerSecond(_spellResistance, null, _standing),
            LargestSpellHit = timing.LargestSpellHit(_spellResistance, _standing),
            ArmourPieces = armour.Pieces,
            ArmourUnread = armour.Unread,
            BodyArmour = passes.Life ? 0 : _body,
            Impenetrability = armour.Impenetrability,
            Bane = armour.Bane,
            ArmourNote = type == 0x4 ? armour.Note : string.Create(CultureInfo.InvariantCulture, $"read against its damage 0x{type:X}{(armour.Note is null ? string.Empty : ": " + armour.Note)}"),
        };
        return FightLines.Derive(in input);
    }

    /// <summary>
    /// M6 14 retreat attackers (rule 1): the line from the creatures attacking her or in reach, <paramref name="present"/>: each one's facts by its weenie class (<paramref name="facts"/>, every profile's targets and approaches), the worst of its
    /// damage types for her (her armour against the type times her live resistance to it), summed (<see cref="FightLines.DeriveAttackers"/>); an attacker with no facts lifts the line to the general fallback (rule 2); the measured hits are
    /// its floor (rule 3).
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="present">The attackers present.</param>
    /// <param name="now">The session clock.</param>
    /// <param name="measuredPerSecond">The measured damage a second (the larger of the recent hits' rate and this fight-back's mean).</param>
    /// <param name="biggestHit">The largest hit measured.</param>
    /// <param name="facts">The facts to look the attackers up in (default: every profile of the catalog, <see cref="CreatureFacts.All"/>).</param>
    /// <param name="measure">
    /// M6 14 the walk's line: each kind's measured attacks by name (the walk's watch, <c>AttackWatch.Measure</c>), or null: none measured, the table prices every attacker whole. A kind's measured hits are split among the ones of it present
    /// (<see cref="FightLines.DeriveAttackers"/>).
    /// </param>
    public AttackersLine ReadAttackers(GameState state, IReadOnlyList<PresentAttacker> present, double now, double measuredPerSecond, double biggestHit, CreatureFacts? facts = null, Func<string, KindMeasure?>? measure = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(present);
        facts ??= CreatureFacts.All;
        var q = state.Self.Qualities;
        var healthMax = q.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var max) ? max : 0u;
        Registry(q.Enchantments);
        var reads = new AttackerRead[present.Count];
        var her = DefenceRead.Of(state); // M6 14 the derived incoming: ACE's evade and resist rolls on her defences
        for (var i = 0; i < present.Count; i++)
        {
            var p = present[i];
            if (facts.Find(p.Wcid) is { } fact)
            {
                var passes = PassesOf(p.Wcid);
                var type = Worst(state, now, fact.DamageTypes, out var armour, out var resistance, passes.Armour, passes.Life, ShieldAgainst(state, p.Wcid));
                var timing = Times.Of(p.Wcid, p.Name);
                reads[i] = new AttackerRead(p.Guid, p.Wcid, p.Name, fact, type, double.IsNaN(armour.Factor) ? 1.0 : armour.Factor, resistance)
                {
                    Timing = timing,
                    SpellPerSecond = timing.SpellPerSecond(_spellResistance, her.Magic, _standing),
                    LargestSpellHit = timing.LargestSpellHit(_spellResistance, _standing),
                    StrikesLand = timing.StrikesLand(timing.Ranged ? her.Missile : her.Melee),
                    Measure = measure?.Invoke(p.Name),
                    KindPresent = KindCount(present, p.Name),
                    Armed = ArmedOn(state, p.Wcid, now),
                };
            }
            else
            {
                reads[i] = new AttackerRead(p.Guid, p.Wcid, p.Name, null, 0, 1.0, 1.0);
            }
        }

        return FightLines.DeriveAttackers(healthMax, reads, measuredPerSecond, biggestHit, RecallWayOut.SecondsOf(state.Policy.Role));
    }

    private static int KindCount(IReadOnlyList<PresentAttacker> present, string name)
    {
        var count = 0;
        for (var i = 0; i < present.Count; i++)
        {
            count += string.Equals(present[i].Name, name, StringComparison.Ordinal) ? 1 : 0;
        }

        return Math.Max(1, count);
    }

    /// <summary>M6 14 attack timing: her resistance now against a spell of <paramref name="element"/> (her registry's multiplier, the worst of the bits; a spell takes no armour).</summary>
    /// <param name="state">The read model.</param>
    /// <param name="element">The spell's DamageType bits.</param>
    public double SpellFactorFor(GameState state, uint element)
    {
        ArgumentNullException.ThrowIfNull(state);
        Registry(state.Self.Qualities.Enchantments);
        return Resistance(_enchantments, element);
    }

    /// <summary>
    /// M6 14 retreat attackers: what reaches her now of an unarmoured hit of weenie <paramref name="wcid"/> of <paramref name="damageTypes"/> (the worst of its bits: her armour against it times her live resistance, through
    /// the creature's own IgnoreMagicArmor and IgnoreMagicResist, <see cref="PassesOf"/>), and which bit that is.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="wcid">The hitter's weenie class (0: none, its hit meets all her magic).</param>
    /// <param name="damageTypes">The DamageType bits (0: the worst of the seven).</param>
    /// <param name="now">The session clock.</param>
    /// <param name="type">The worst bit.</param>
    public double FactorFor(GameState state, uint wcid, uint damageTypes, double now, out uint type)
    {
        ArgumentNullException.ThrowIfNull(state);
        Registry(state.Self.Qualities.Enchantments);
        var passes = PassesOf(wcid);
        type = Worst(state, now, damageTypes, out var armour, out var resistance, passes.Armour, passes.Life, ShieldAgainst(state, wcid));
        return (double.IsNaN(armour.Factor) ? 1.0 : armour.Factor) * resistance;
    }

    /// <summary>
    /// The share of his shield's level that meets a blow of a creature of weenie <paramref name="wcid"/> with <paramref name="weapon"/> (<c>GetIgnoreShieldMod</c>, WorldObject_Weapon.cs:804-810, and a phantom weapon's,
    /// <c>Creature.GetShieldMod</c> @95ef426d). 0 for a role that casts its attack: it holds none.
    /// </summary>
    private static double ShieldAgainst(GameState state, uint wcid, ArmsWeapon? weapon = null) =>
        state.Policy.Role.Attack != RoleAttack.Swing || (weapon is not null && (weapon.Imbued & CreatureArms.IgnoreAllArmour) != 0) ? 0 : 1 - Math.Max(CreatureArms.RatingsOf(wcid).IgnoresShield, weapon?.IgnoresShield ?? 0);

    /// <summary>
    /// Whether weenie <paramref name="wcid"/>'s own attacks pass her armour's magic and her life magic: its IgnoreMagicArmor and IgnoreMagicResist (weenie_properties_bool 66 and 65, the bestiary's behaviour table).
    /// ACE reads both off the attacker for every hit, a bare body part's too (Monster_Melee.GetArmorMod, Monster_Melee.cs:426-427; Creature.GetResistanceMod, Creature_Properties.cs:102 @95ef426d); a weapon's own
    /// flags add to these in <see cref="ArmedOn"/>. Neither for a weenie the bestiary does not hold.
    /// </summary>
    /// <param name="wcid">The weenie class.</param>
    public static (bool Armour, bool Life) PassesOf(uint wcid) => Bestiary.Find(wcid)?.Defence is { } d ? (d.IgnoresMagicArmour == true, d.IgnoresMagicResist == true) : (false, false);

    /// <summary>
    /// One creature of weenie <paramref name="wcid"/>'s damage a second on her now over the outcomes of its arms (<see cref="CreatureArms"/>), each at its chance: the hit, damage type and attack times of what
    /// it holds (<see cref="CreatureAttackTimes.ArmedOf"/>), through ACE's evade roll on her defence and what her armour and resistance leave of that type (<see cref="Worst"/>, with the weapon's or the creature's
    /// IgnoreMagicArmor and IgnoreMagicResist). Its spells land through her Magic Defense and resistance. Null for a kind that never holds anything, or with no dats at hand: its one timing prices it.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="wcid">Its weenie class.</param>
    /// <param name="now">The session clock.</param>
    public ArmedOnHer? ArmedOn(GameState state, uint wcid, double now)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (Bestiary.Find(wcid) is not { } kind || Times.ArmedOf(kind) is not { IsDefaultOrEmpty: false } armed)
        {
            return null;
        }

        Registry(state.Self.Qualities.Enchantments);
        var her = DefenceRead.Of(state);
        var outcomes = new ArmedOutcome[armed.Length];
        var (perSecond, largest) = (0.0, 0.0);
        var (swings, atNone, stamina) = (state.Policy.Role.Attack == RoleAttack.Swing, 0.0, 0.0);
        var (inPeace, peace) = (swings ? DefenceRead.InPeace(state) : default, default(BlowsInPeace));
        var passes = PassesOf(wcid);
        for (var i = 0; i < armed.Length; i++)
        {
            var (attack, timing) = armed[i];
            var (factor, hit, critical, open) = (0.0, 0.0, 0.0, 0.0);
            if (attack.Attack is { } a)
            {
                var passLife = passes.Life || attack.Weapon?.IgnoresMagicResist == true;
                var passArmour = passes.Armour || attack.Weapon?.IgnoresMagicArmour == true;
                Worst(state, now, a.DamageType, out var armour, out var resistance, passArmour, passLife, ShieldAgainst(state, wcid, attack.Weapon));
                (factor, hit, critical) = ((double.IsNaN(armour.Factor) ? 1.0 : armour.Factor) * resistance, FightLines.MeanHit(a.Hitter), FightLines.CriticalHit(a.Hitter));
                open = swings ? Unshielded(state, now, a.DamageType, passArmour, passLife) : 0;
            }

            var rate = timing.PerSecondOn(hit, factor, _spellResistance, her, _standing);
            outcomes[i] = new ArmedOutcome(attack, timing, factor, rate);
            perSecond += attack.Chance * rate;
            atNone += swings ? attack.Chance * timing.PerSecondOn(hit, factor, _spellResistance, her.Spent, _standing) : 0;
            stamina += swings ? attack.Chance * StaminaTaken(timing, in her, state.Self.Qualities) : 0;
            largest = attack.Chance > 0 ? Math.Max(largest, Math.Max(critical * factor, timing.LargestSpellHit(_spellResistance, _standing))) : largest;
            if (swings && attack.Chance > 0)
            {
                peace = peace.Plus(InPeace(timing, hit, critical, open, in inPeace).Of(attack.Chance));
            }
        }

        return new ArmedOnHer(perSecond, largest, outcomes) { AtNone = atNone, StaminaPerSecond = stamina, InPeace = peace };
    }

    /// <summary>The stamina a creature's attacks take of him a second: each strike that hits, and each he evades that his Endurance does not spare. A spell takes none (<c>SpellProjectile.DamageTarget</c>).</summary>
    private static double StaminaTaken(AttackTiming timing, in DefenceRead his, PlayerQualities q)
    {
        var lands = timing.StrikesLand(timing.Ranged ? his.Missile : his.Melee);
        return timing.HitsPerSecond * (lands + ((1 - lands) * (1 - SwingDefence.Spared(q, timing.Ranged))));
    }

    /// <summary>
    /// One creature of weenie <paramref name="wcid"/>'s derived damage a second on her now: over the outcomes of its arms when it holds any (<see cref="ArmedOn"/>), else its one timing (<see cref="CreatureAttackTimes.Of"/>) at
    /// the mean hit of <paramref name="fact"/> through her armour and resistance against its damage types. The vitals guard's race, the walk's coming creatures and the fight's target switch read a creature by it.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="wcid">Its weenie class.</param>
    /// <param name="name">Its name.</param>
    /// <param name="fact">Its attack facts.</param>
    /// <param name="now">The session clock.</param>
    public KindOnHer DerivedOn(GameState state, uint wcid, string name, CreatureFact fact, double now)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(fact);
        if (ArmedOn(state, wcid, now) is { } armed)
        {
            return new KindOnHer(armed.PerSecond, armed.LargestHit, null, double.NaN, armed) { AtNone = armed.AtNone, StaminaPerSecond = armed.StaminaPerSecond, InPeace = armed.InPeace };
        }

        var timing = Times.Of(wcid, name);
        var factor = FactorFor(state, wcid, fact.DamageTypes, now, out _);
        var her = DefenceRead.Of(state);
        var mean = FightLines.MeanHit(fact.Hitter);
        var swings = state.Policy.Role.Attack == RoleAttack.Swing;
        var perSecond = timing.PerSecondOn(mean, factor, _spellResistance, her, _standing); // ACE's evade and resist rolls on her defences
        var (passes, inPeace) = (PassesOf(wcid), swings ? DefenceRead.InPeace(state) : default);
        return new KindOnHer(perSecond, Math.Max(FightLines.CriticalHit(fact.Hitter) * factor, timing.LargestSpellHit(_spellResistance, _standing)), timing, factor, null)
        {
            AtNone = swings ? timing.PerSecondOn(mean, factor, _spellResistance, her.Spent, _standing) : 0,
            StaminaPerSecond = swings ? StaminaTaken(timing, in her, state.Self.Qualities) : 0,
            InPeace = swings ? InPeace(timing, mean, FightLines.CriticalHit(fact.Hitter), Unshielded(state, now, fact.DamageTypes, passes.Armour, passes.Life), in inPeace) : default,
        };
    }

    private BlowsInPeace InPeace(AttackTiming timing, double hit, double critical, double reaches, in DefenceRead his) =>
        new(timing.PerSecondOn(hit, reaches, _spellResistance, his, _standing), timing.PerSecondOn(hit, reaches, _spellResistance, his.Spent, _standing), Math.Max(critical * reaches, timing.LargestSpellHit(_spellResistance, _standing)));

    /// <summary>What reaches him of a hit with no shield before him.</summary>
    private double Unshielded(GameState state, double now, uint types, bool passArmour, bool passLife)
    {
        Worst(state, now, types, out var armour, out var resistance, passArmour, passLife);
        return (double.IsNaN(armour.Factor) ? 1.0 : armour.Factor) * resistance;
    }

    /// <summary>
    /// Her resistance against <paramref name="types"/>: the largest multiplier over its bits (the hardest of the damages the hitter deals reaches her; <see cref="FightLines.ResistanceMod"/>); with no bit named (the profile gives no
    /// <c>damage_types</c>), the largest over the seven.
    /// </summary>
    /// <param name="enchantments">Her registry.</param>
    /// <param name="types">The hitter's damage type bits.</param>
    public static double Resistance(ImmutableArray<EnchantmentDesc> enchantments, uint types)
    {
        var mask = types == 0 ? 0x7Fu : types;
        var worst = 0.0;
        for (var bit = 1u; bit <= 0x40; bit <<= 1)
        {
            if ((mask & bit) != 0 && FightLines.ResistanceKey(bit) is var key and > 0)
            {
                worst = Math.Max(worst, FightLines.ResistanceMod(enchantments, key));
            }
        }

        return worst > 0 ? worst : 1.0;
    }

    /// <summary>The vulnerability on her against <paramref name="types"/>: the largest over its bits (<see cref="FightLines.VulnerabilityMod"/>), 1 with none.</summary>
    /// <param name="enchantments">Her registry.</param>
    /// <param name="types">The spell's damage type bits.</param>
    public static double Vulnerability(ImmutableArray<EnchantmentDesc> enchantments, uint types)
    {
        var mask = types == 0 ? 0x7Fu : types;
        var worst = 1.0;
        for (var bit = 1u; bit <= 0x40; bit <<= 1)
        {
            if ((mask & bit) != 0 && FightLines.ResistanceKey(bit) is var key and > 0)
            {
                worst = Math.Max(worst, FightLines.VulnerabilityMod(enchantments, key));
            }
        }

        return worst;
    }

    /// <summary>The armour line of the ledger that cuts <paramref name="type"/>: Bludgeon Bane, or one of the six (<see cref="ArmourBanes"/>), or null.</summary>
    /// <param name="type">One DamageType bit.</param>
    public static string? BaneLineOf(uint type) => type == 0x4 ? BludgeonBaneLine : ArmourBanes.Names.FirstOrDefault(n => ArmourBanes.DamageBitOf(n) == type);

    /// <summary>A new registry: the body armour is read again and every type's armour with it (the resistance is read on each call).</summary>
    private void Registry(ImmutableArray<EnchantmentDesc> enchantments)
    {
        if (_enchantments.IsDefault || enchantments != _enchantments)
        {
            _enchantments = enchantments;
            _body = FightLines.BodyArmour(enchantments);
            Array.Fill(_armourAt, double.NegativeInfinity); // the body armour may have changed with it
        }
    }

    /// <summary>
    /// The bit of <paramref name="types"/> (0: the seven) whose hit reaches her most: its armour (read each <see cref="ArmourReadSeconds"/>) times her resistance to it. A hit that passes her armour's magic
    /// (<paramref name="passArmour"/>) meets her pieces with no Impenetrability and no bane; one that passes her life magic (<paramref name="passLife"/>) meets no body armour and none of her resistance
    /// (Monster_Melee.cs:427-439 and 501-516, Creature.GetResistanceMod, Creature_Properties.cs:100-107 @95ef426d). The armour's factor has his shield's in it, by the share of its level that meets the hit (<paramref name="shield"/>, <see cref="ShieldAgainst"/>).
    /// </summary>
    private uint Worst(GameState state, double now, uint types, out ArmourRead armour, out double resistance, bool passArmour = false, bool passLife = false, double shield = 0)
    {
        var mask = types == 0 ? 0x7Fu : types;
        var (best, bestFactor) = (0u, -1.0);
        (armour, resistance) = (new ArmourRead(double.NaN, 0, 0, 0, 0, null), 1.0);
        var variant = ((passArmour ? 1 : 0) + (passLife ? 2 : 0)) * TypeBits.Length;
        for (var i = 0; i < TypeBits.Length; i++)
        {
            var bit = TypeBits[i];
            if ((mask & bit) == 0)
            {
                continue;
            }

            var at = variant + i;
            if (now - _armourAt[at] >= ArmourReadSeconds)
            {
                _armourAt[at] = now;
                _armour[at] = ReadArmour(state, now, passLife ? 0 : _body, bit, passArmour);
            }

            var read = _armour[at];
            read = shield > 0 ? read with { Factor = (double.IsNaN(read.Factor) ? 1.0 : read.Factor) * ArmorReport.FactorOf(read.Shield * shield) } : read;
            var res = passLife ? 1.0 : FightLines.ResistanceMod(_enchantments, FightLines.ResistanceKey(bit));
            var factor = (double.IsNaN(read.Factor) ? 1.0 : read.Factor) * res;
            if (factor > bestFactor)
            {
                (best, bestFactor, armour, resistance) = (bit, factor, read, res);
            }
        }

        return best;
    }

    /// <summary>The pack the ladder's survey names for the rung whose ground <paramref name="ground"/> is (<see cref="LadderHealth.Pack"/>), else 1.</summary>
    private static int PackOf(HuntingGround ground)
    {
        foreach (var rung in LadderLoader.WarMage.Rungs)
        {
            if (string.Equals(rung.GroundKey, ground.Key, StringComparison.Ordinal) && rung.Health is { } health)
            {
                return Math.Max(1, health.Pack);
            }
        }

        return 1;
    }

    /// <summary>
    /// The armour's factor against a hit of <paramref name="type"/> on what she wears now (see the class): the pieces' protection against the type, Impenetrability and that type's bane from the ledger;
    /// neither line with <paramref name="bare"/>, for a hit that passes her armour's magic.
    /// </summary>
    private static ArmourRead ReadArmour(GameState state, double now, double body, uint type, bool bare = false)
    {
        var worn = SelfEquipJudge.Worn(state);
        var pieces = ArmorReport.ReadLayers(worn, type, out var unread); // every layer over a part, underwear too, as ACE reads her armour
        var ledger = ArmourBuffLedger.For(state);
        var (impen, bane, any) = (double.MaxValue, double.MaxValue, false);
        foreach (var w in worn)
        {
            if (!ArmorReport.CoversLayer(w))
            {
                continue;
            }

            any = true;
            var (pieceImpen, pieceBane) = PieceLines(ledger, w.Guid, type, now);
            impen = Math.Min(impen, pieceImpen);
            bane = Math.Min(bane, pieceBane);
        }

        (impen, bane) = any && !bare ? (impen, bane) : (0, 0);
        return new ArmourRead(ArmorReport.ArmourFactor(pieces, body, impen, bane), pieces.Count, unread, impen, bane, null)
        {
            Shield = state.Policy.Role.Attack == RoleAttack.Swing ? SwingDefence.ShieldLevel(state, type, now, bare) : 0,
        };
    }

    /// <summary>The Impenetrability and the bane of <paramref name="type"/> the ledger holds on one piece now: the armour level each adds and what each adds to the protection, 0 for a line it holds none of or that ended.</summary>
    /// <param name="ledger">The session's armour ledger.</param>
    /// <param name="piece">The piece.</param>
    /// <param name="type">One DamageType bit.</param>
    /// <param name="now">Session-clock seconds.</param>
    public static (double Impenetrability, double Bane) PieceLines(ArmourBuffLedger ledger, uint piece, uint type, double now)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        var baneLine = BaneLineOf(type);
        return (LineValue(ledger, piece, ImpenetrabilityLine, now), baneLine is null ? 0 : LineValue(ledger, piece, baneLine, now));
    }

    /// <summary>
    /// What the line adds on the piece while the ledger holds it (its spell's row, <see cref="GearScore.StatOf"/>; for one of the six banes the level's value, <see cref="ArmorReport.BaneAt"/>, the same for every bane line), 0 when it holds none or
    /// it ended.
    /// </summary>
    private static double LineValue(ArmourBuffLedger ledger, uint piece, string line, double now)
    {
        var left = ledger.Remaining(piece, line, now);
        if (!(left > 0) && !double.IsNaN(left))
        {
            return 0;
        }

        if (!ledger.TryGet(piece, line, out var entry))
        {
            return 0;
        }

        if (GearScore.StatOf(entry.SpellId) is { } row)
        {
            return row.Value;
        }

        var level = ArmourBanes.Lines.FirstOrDefault(l => string.Equals(l.Name, line, StringComparison.Ordinal))?.Spells.FirstOrDefault(s => s.Id == entry.SpellId)?.Position ?? 0;
        return level > 0 ? ArmorReport.BaneAt(level) : 0;
    }

    private readonly record struct ArmourRead(double Factor, int Pieces, int Unread, double Impenetrability, double Bane, string? Note)
    {
        /// <summary>His shield's level against it (<see cref="SwingDefence.ShieldLevel"/>); 0 for a role that casts its attack.</summary>
        public double Shield { get; init; }
    }
}
