using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Rating;

/// <summary>One side of a creature's damage on her: its strikes, or its spells.</summary>
/// <param name="PerSecond">The mean health a second.</param>
/// <param name="HitsPerSecond">The hits that land a second.</param>
/// <param name="MeanHit">The mean size of a hit that lands.</param>
/// <param name="SecondMoment">The mean square of a hit that lands.</param>
/// <param name="LargestHit">The largest hit that can land.</param>
public readonly record struct HitSide(double PerSecond, double HitsPerSecond, double MeanHit, double SecondMoment, double LargestHit)
{
    /// <summary>The variance of the size of a hit that lands.</summary>
    public double Variance => Math.Max(0, SecondMoment - (MeanHit * MeanHit));

    /// <summary>The mean cube of a hit that lands: what the skew of a burst is read from (<see cref="TailMath.SkewedTail"/>).</summary>
    public double ThirdMoment { get; init; }
}

/// <summary>The fight a kind's debuffs are rated over (<see cref="Incoming.Laid"/>).</summary>
/// <param name="Seconds">The fight's seconds: the kills of every creature in it, one after another.</param>
/// <param name="Casters">How many of the kind cast at her.</param>
public readonly record struct FightExposure(double Seconds, int Casters)
{
    /// <summary>A fight's first instant: no debuff has landed yet. What a sample of its attacks on her as she stands is compared with.</summary>
    public static FightExposure Opening => new(1e-12, 1);
}

/// <summary>
/// What one creature of a kind does to her, in closed form (docs/rating.md, "Its damage on her"): its strikes a second through ACE's evade roll, her armour by body part and her resistance; its spells a second through ACE's
/// resist roll and her resistance; the sizes of the hits that land; its pace and how near it wakes. The rates are <see cref="AttackTiming"/>'s, asked with her sheet.
/// </summary>
/// <param name="Wcid">The kind.</param>
/// <param name="Melee">Its strikes (a missile's when it attacks from range).</param>
/// <param name="Spells">Its spells that deal health damage.</param>
/// <param name="P95Hit">The size 95 hits in 100 that land stay at or under, strikes and spells together.</param>
/// <param name="DamageType">The DamageType bit its strikes were read against: the one of its types her armour and resistance leave most of.</param>
/// <param name="PaceMetresPerSecond">Its run speed (<see cref="CreaturePace.Speed"/>), or null when its Run, its motion table or the dats are not at hand.</param>
/// <param name="WakeMetres">How near it notices her by its own range (<see cref="Bestiary.OwnAwarenessMetres"/>).</param>
/// <param name="Derived">False when its attack times are not derived from the dats (<see cref="AttackTiming.Derived"/>): the rates are the underived fallback's.</param>
/// <param name="Todo">What the read leaves out (the attack timing's own named TODOs), or null.</param>
public readonly record struct Incoming(uint Wcid, HitSide Melee, HitSide Spells, double P95Hit, uint DamageType, double? PaceMetresPerSecond, double WakeMetres, bool Derived, string? Todo)
{
    /// <summary>The mean health a second it takes from her.</summary>
    public double PerSecond => Melee.PerSecond + Spells.PerSecond;

    public double HitsPerSecond => Melee.HitsPerSecond + Spells.HitsPerSecond;

    public double LargestHit => Math.Max(Melee.LargestHit, Spells.LargestHit);

    /// <summary>
    /// The variance a second of the health it takes, on its cadence (<see cref="Cadence"/>): each of its tries a second adds the variance of what one try takes, and the spread of the seconds between two tries
    /// adds that spread times the square of a try's mean. Hits that came as they would (a Poisson stream) add the hits' rate times their mean square, which is this at a spread of 1: what a read
    /// built from its two sides alone, with no timing, gives.
    /// </summary>
    public double VariancePerSecond
    {
        get => _variance ?? ((Melee.HitsPerSecond * Melee.SecondMoment) + (Spells.HitsPerSecond * Spells.SecondMoment));
        init => _variance = value;
    }

    /// <summary>The third cumulant a second of the health it takes, on the same cadence; the hits' rate times their mean cube for a read with no timing.</summary>
    public double ThirdPerSecond
    {
        get => _third ?? ((Melee.HitsPerSecond * Melee.ThirdMoment) + (Spells.HitsPerSecond * Spells.ThirdMoment));
        init => _third = value;
    }

    private readonly double? _variance;

    private readonly double? _third;

    /// <summary>
    /// The health its swing at the fight's first second takes beyond <see cref="PerSecond"/> times the fight's seconds. A creature in reach attacks at once (its NextAttackTime has passed: <c>Creature.MeleeReady</c>,
    /// Monster_Melee.cs:36-39 @95ef426d), so over T seconds it makes T / m + (1 + c) / 2 tries, m the mean seconds between two and c their spread (the renewal count of a stream begun with an arrival): this is
    /// (1 + c) / 2 tries at a try's mean. Of one who swings it is less by the seconds its hit comes after the attack's start (<see cref="AttackTiming.HitDelaySeconds"/>).
    /// </summary>
    public double OpeningLoss { get; init; }

    /// <summary>
    /// How the spread of its hits is read. ACE's monster swings on a cadence (<see cref="AttackTiming.PeriodSpread"/>) and each try lands or not by a chance: a strike by the evade roll, a spell by the resist roll.
    /// With y what one try takes (nothing when it does not land), l tries a second, c the spread of the seconds between two tries and k their skew (<see cref="AttackTiming.PeriodSkew"/>), the sum over a
    /// window has, a second: variance l (Var y + c E[y]^2) and third cumulant l (k3(y) + 3 c E[y] Var y + (3 c^2 - k) E[y]^3), the cumulants of a sum over a renewal count. A strike of several hits counts each
    /// hit as a try.
    /// </summary>
    public const string Cadence = "its hits come on its attack cadence, each landing by its chance";

    /// <summary>The health a second with every hit that lands at the p95 size: what <see cref="Trivial"/> judges by, so a rare big hit is not hidden in the mean.</summary>
    public double AtP95PerSecond => HitsPerSecond * P95Hit;

    /// <summary>True when it keeps up with her at <paramref name="herSpeed"/> (<see cref="RunPast.KeepsPace"/>); null when its pace is not known.</summary>
    public bool? KeepsPace(double herSpeed) => PaceMetresPerSecond is { } pace ? RunPast.KeepsPace(pace, herSpeed) : null;

    private readonly record struct Piece(double Low, double High, double Rate);

    /// <summary>Its physical attacks a second, landed or not: with several outcomes of its arms, their mean by chance.</summary>
    public double AttacksPerSecond { get; init; }

    /// <summary>True when its book holds a debuff the rating reads (<see cref="Laid"/>): its damage on her depends on the fight it is rated over.</summary>
    public bool Lays { get; init; }

    /// <summary>
    /// <see cref="PerSecond"/> with every debuff it lays standing from the first second, on a read made over a fight (<see cref="RatedSpotHer.ForFight"/>); 0 on any other. A fight played cast by cast
    /// (<see cref="HealedFight"/>) reads it: the share of a fight a debuff stands for is a mean, and her last casts meet all of it.
    /// </summary>
    public double LaidPerSecond { get; init; }

    /// <summary><see cref="LargestHit"/> with every debuff it lays standing, on a read made over a fight; 0 on any other.</summary>
    public double LaidLargestHit { get; init; }

    /// <summary>
    /// The variance of <see cref="PerSecond"/> from one spawn to the next: a spawn holds one outcome of its arms for the whole fight, so a pack's loss spreads with what its spawns rolled. 0 for a kind
    /// of one outcome. <see cref="VariancePerSecond"/> is the spread of the hits within a fight; this one does not average out over a fight's seconds.
    /// </summary>
    public double SpawnVariance { get; init; }

    /// <summary>The third central moment of <see cref="PerSecond"/> over the spawns.</summary>
    public double SpawnThird { get; init; }

    /// <summary><see cref="PerSecond"/> of the worst armed spawn over the kind's; 0 for a kind of one outcome.</summary>
    internal double WorstSpawn { get; init; }

    /// <summary><see cref="PerSecond"/> on one who swings once his stamina is gone, when his Melee and his Missile Defense are 0; 0 for one who casts.</summary>
    public double SpentPerSecond { get; init; }

    /// <summary>The stamina a second its attacks take of one who swings (<see cref="SwingDefence.StaminaTaken"/>); 0 for one who casts, whose fights stamina does not limit.</summary>
    public double StaminaPerSecond { get; init; }

    /// <summary>
    /// One creature of <paramref name="kind"/> on her. <paramref name="times"/> and <paramref name="paces"/> are the dats' joins; with none at hand the rates are the underived fallback's and the pace is null.
    /// A kind that holds arms (<see cref="CreatureArms"/>) is rated over every outcome of them, each at its chance: a spawn's rates, sizes and damage type are those of what it holds, and the kind's are their
    /// mean by chance. <see cref="CreatureAttackTimes.Of"/> allocates a closure of 40 bytes a call; a caller that asks many times a second keeps the kind's timing and asks the other overload.
    /// </summary>
    /// <param name="her">Her sheet.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="times">The dats' attack times.</param>
    /// <param name="paces">The dats' paces.</param>
    /// <param name="fight">The fight its debuffs are rated over.</param>
    /// <param name="spent">True for one whose stamina is gone: his Melee and his Missile Defense are read as 0 (<see cref="DefenceRead.Spent"/>).</param>
    public static Incoming Of(HerSheet her, CreatureCapabilities kind, CreatureAttackTimes times, CreaturePaces paces, FightExposure? fight = null, bool spent = false)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(times);
        ArgumentNullException.ThrowIfNull(paces);
        var armed = times.ArmedOf(kind);
        if (armed.IsDefaultOrEmpty)
        {
            return Of(her, kind, times.Of(kind.Wcid, kind.Identity.Name), paces, fight, spent);
        }

        var most = 0;
        foreach (var (_, timing) in armed)
        {
            most += PiecesOf(timing);
        }

        var pieces = new Piece[most];
        var (count, tally, type, derived, todo) = (0, default(Tally), -1, true, (string?)null);
        var (weights, first, second, third, worst) = (0.0, 0.0, 0.0, 0.0, 0.0); // the moments of one spawn's damage a second over the outcomes, and the most of them
        foreach (var (attack, timing) in armed)
        {
            var hitter = attack.Attack?.Hitter ?? new LadderHitter(kind.Identity.Name, kind.Wcid, 0, 0, 0);
            var before = tally.PerSecond;
            var held = Add(her, kind, hitter, attack.Attack?.DamageType ?? 0, timing, attack.Chance, ref tally, pieces, ref count, attack, fight, spent, out var outcomeTodo);
            (type, derived) = (type < 0 ? held : type, derived && timing.Derived);
            todo ??= Todos(timing.Todo, outcomeTodo);
            if (attack.Chance > 0)
            {
                var spawn = (tally.PerSecond - before) / attack.Chance;
                (weights, first, second, third) = (weights + attack.Chance, first + (attack.Chance * spawn), second + (attack.Chance * spawn * spawn), third + (attack.Chance * spawn * spawn * spawn));
                worst = Math.Max(worst, spawn);
            }
        }

        var rated = tally.Incoming(kind, pieces.AsSpan(0, count), type, paces, derived, todo);
        rated = her.Swing is null || spent ? rated : rated with { SpentPerSecond = Of(her, kind, times, paces, fight, spent: true).PerSecond };
        if (weights <= 0)
        {
            return rated;
        }

        var (m1, m2, m3) = (first / weights, second / weights, third / weights);
        return rated with { SpawnVariance = Math.Max(0, m2 - (m1 * m1)), SpawnThird = m3 - (3 * m1 * m2) + (2 * m1 * m1 * m1), WorstSpawn = m1 > 0 ? worst / m1 : 1 };
    }

    /// <summary>One creature of <paramref name="kind"/> on her, its attacks timed as <paramref name="timing"/> and made with the kind's own hitter (<see cref="CreatureOffence.Hitter"/>). Allocates nothing.</summary>
    public static Incoming Of(HerSheet her, CreatureCapabilities kind, AttackTiming timing, CreaturePaces paces, FightExposure? fight = null, bool spent = false)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(timing);
        ArgumentNullException.ThrowIfNull(paces);
        Span<Piece> pieces = stackalloc Piece[PiecesOf(timing)];
        var (count, tally) = (0, default(Tally));
        var type = Add(her, kind, kind.Offence.Hitter, kind.Offence.DamageTypes, timing, 1.0, ref tally, pieces, ref count, null, fight, spent, out var todo);
        var rated = tally.Incoming(kind, pieces[..count], type, paces, timing.Derived, Todos(timing.Todo, todo));
        return her.Swing is null || spent ? rated : rated with { SpentPerSecond = Of(her, kind, timing, paces, fight, spent: true).PerSecond };
    }

    private static int PiecesOf(AttackTiming timing) => (2 * ArmorReport.HitShares.Count) + (2 * Math.Min(timing.Spells.IsDefault ? 0 : timing.Spells.Length, MostSpells));

    /// <summary>The sums of the hits of every outcome of a kind's arms, each at its chance.</summary>
    private struct Tally
    {
        private double _attempts;
        private bool _lays;

        public void Lays() => _lays = true;

        private double _strikes;
        private double _strikeMean;
        private double _strikeSecond;
        private double _strikeThird;
        private double _strikeLargest;
        private double _spells;
        private double _spellMean;
        private double _spellSecond;
        private double _spellThird;
        private double _spellLargest;

        public void Attempts(double rate) => _attempts += rate;

        private double _stamina;

        public void Stamina(double rate) => _stamina += rate;

        private double _variance;
        private double _third;
        private double _opening;

        /// <summary>The mean squares and the mean cubes a second summed so far: what hits that came as they would add to the variance and the third cumulant.</summary>
        public readonly double Squares => _strikeSecond + _spellSecond;

        public readonly double Cubes => _strikeThird + _spellThird;

        public void Cadence(double variance, double third, double opening) => (_variance, _third, _opening) = (_variance + variance, _third + third, _opening + opening);

        /// <summary>The health a second summed so far.</summary>
        public readonly double PerSecond => _strikeMean + _spellMean;

        public void Strike(double rate, double mean, double second, double third, double largest)
        {
            _strikes += rate;
            _strikeMean += rate * mean;
            _strikeSecond += rate * second;
            _strikeThird += rate * third;
            _strikeLargest = rate > 0 ? Math.Max(_strikeLargest, largest) : _strikeLargest;
        }

        public void Spell(double rate, double mean, double second, double third, double largest)
        {
            _spells += rate;
            _spellMean += rate * mean;
            _spellSecond += rate * second;
            _spellThird += rate * third;
            _spellLargest = rate > 0 ? Math.Max(_spellLargest, largest) : _spellLargest;
        }

        public readonly Incoming Incoming(CreatureCapabilities kind, ReadOnlySpan<Piece> pieces, int type, CreaturePaces paces, bool derived, string? todo)
        {
            var melee = _strikes > 0
                ? new HitSide(_strikeMean, _strikes, _strikeMean / _strikes, _strikeSecond / _strikes, _strikeLargest) { ThirdMoment = _strikeThird / _strikes }
                : default;
            var spells = _spells > 0
                ? new HitSide(_spellMean, _spells, _spellMean / _spells, _spellSecond / _spells, _spellLargest) { ThirdMoment = _spellThird / _spells }
                : default;
            return new Incoming(kind.Wcid, melee, spells, Quantile(pieces, P95), RatingElements.BitOf(Math.Max(0, type)), Pace(kind, paces), Bestiary.OwnAwarenessMetres(kind.Wcid), derived, todo)
            {
                AttacksPerSecond = _attempts,
                StaminaPerSecond = _stamina,
                Lays = _lays,
                VariancePerSecond = _variance,
                ThirdPerSecond = _third,
                OpeningLoss = _opening,
            };
        }
    }

    /// <summary>
    /// Adds one outcome's hits at <paramref name="weight"/>: the strikes of <paramref name="hitter"/> of <paramref name="damageTypes"/> and the spells, at <paramref name="timing"/>'s rates. Returns the
    /// DamageType index the strikes were read against. <paramref name="arms"/>: the outcome of its arms the spawn holds, or null for the kind's own hitter.
    /// </summary>
    private static int Add(HerSheet her, CreatureCapabilities kind, LadderHitter hitter, uint damageTypes, AttackTiming timing, double weight, ref Tally tally, Span<Piece> pieces, ref int count, ArmedAttack? arms, FightExposure? fight, bool spent, out string? todo)
    {
        var (meanBefore, squaresBefore, cubesBefore) = (tally.PerSecond, tally.Squares, tally.Cubes);
        var armed = arms?.Armed == true;
        var spells = timing.Spells.IsDefault ? [] : timing.Spells;
        var parts = ArmorReport.HitShares;

        // ACE rounds the defence the evade roll reads to a whole number (Creature.GetEffectiveDefenseSkill, Creature_Combat.cs:495 @95ef426d)
        var defence = new DefenceRead(her.EffectiveMeleeDefence is { } melee0 ? Math.Round(melee0) : null, her.Defence.Missile, her.Defence.Magic);
        defence = spent ? defence.Spent : defence;

        // ---- what it lays on her (Laid): the share of the fight each debuff of its book stands on her. A debuff of her Magic Defense is read first: the others land through it
        Span<double> vulnerable = stackalloc double[RatingElements.Count]; // the share of the fight a vulnerability to each damage type is on her
        Span<double> vulnerability = stackalloc double[RatingElements.Count]; // and its multiplier
        Span<double> vulnerableRate = stackalloc double[RatingElements.Count]; // its casts that land a second
        var (imperilled, imperil, yielding, yield, exposed, exposure) = (0.0, 0.0, 0.0, 0.0, 0.0, 0.0);
        var (imperilRate, yieldRate, exposedRate) = (0.0, 0.0, 0.0);
        var defenceSkill = timing.Ranged ? MissileDefenseSkill : MeleeDefenseSkill;
        var casts = timing.Seconds > 0 ? 1.0 / timing.Seconds : 0;
        for (var i = 0; i < spells.Length && i < MostSpells; i++)
        {
            if (spells[i].Share > 0 && CreatureArms.SpellFactOf(spells[i].Id) is { } fact && fact.Lowers(MagicDefenseSkill))
            {
                var through = fact.Resistable ? spells[i].LandsOn(defence.Magic) : 1.0;
                (yielding, yield, yieldRate) = (1 - ((1 - yielding) * (1 - through)), Math.Min(yield, fact.StatModValue), yieldRate + (spells[i].Share * casts * through));
            }
        }

        yielding = Standing(yielding, yieldRate, fight);

        for (var i = 0; i < spells.Length && i < MostSpells; i++)
        {
            if (spells[i].Share <= 0 || CreatureArms.SpellFactOf(spells[i].Id) is not { } fact)
            {
                continue;
            }

            var lands = fact.Resistable ? Lands(spells[i], defence.Magic, yielding, yield) : 1.0;
            if (fact.IsVulnerability && RatingElements.IndexOfBits(fact.VulnerableBit) is var e and >= 0)
            {
                (vulnerable[e], vulnerability[e], vulnerableRate[e]) = (1 - ((1 - vulnerable[e]) * (1 - lands)), Math.Max(vulnerability[e], fact.StatModValue), vulnerableRate[e] + (spells[i].Share * casts * lands));
            }
            else if (fact.IsImperil)
            {
                (imperilled, imperil, imperilRate) = (1 - ((1 - imperilled) * (1 - lands)), Math.Min(imperil, fact.StatModValue), imperilRate + (spells[i].Share * casts * lands));
            }
            else if (fact.Lowers(defenceSkill))
            {
                (exposed, exposure, exposedRate) = (1 - ((1 - exposed) * (1 - lands)), Math.Min(exposure, fact.StatModValue), exposedRate + (spells[i].Share * casts * lands));
            }
        }

        (imperilled, exposed) = (Standing(imperilled, imperilRate, fight), Standing(exposed, exposedRate, fight));
        var lays = yielding > 0 || imperilled > 0 || exposed > 0;
        for (var e = 0; e < RatingElements.Count; e++)
        {
            vulnerable[e] = Standing(vulnerable[e], vulnerableRate[e], fight);
            lays |= vulnerable[e] > 0;
        }

        if (lays)
        {
            tally.Lays();
        }

        // ---- its strikes: DamageEvent.DoCalculateDamage (DamageEvent.cs:164 @95ef426d) on a player
        // a kind whose attacks pass her life magic meets no resistance of hers (Creature.GetResistanceMod returns the weapon's modifier alone, Creature_Properties.cs:100-107 @95ef426d) and no body armour of
        // hers (Monster_Melee.cs:428-439), and one whose attacks pass her armour's magic meets her pieces with no Impenetrability and no bane (Monster_Melee.cs:501-516): HerSheet.ArmourOn
        // ACE reads the two flags of the creature or of the weapon it strikes with (Creature_Properties.cs:102, Monster_Melee.cs:427-428): the Lugians' weapons and rocks state both
        var weapon = arms?.Weapon;
        var ratings = CreatureArms.RatingsOf(kind.Wcid);
        var passLife = kind.Defence.IgnoresMagicResist == true || weapon?.IgnoresMagicResist == true;
        var (passResist, passArmour) = (passLife, kind.Defence.IgnoresMagicArmour == true || weapon?.IgnoresMagicArmour == true);

        // a damage type outside the seven her protections name (nether, 0x400): no protection of hers answers it (EnchantmentManager.GetProtectionResistanceMod), so her resistance is 1; her armour against it is not in her
        // sheet, and the weakest of the seven stands in (UntypedTodo)
        var foreign = damageTypes != 0 && (damageTypes & SevenTypes) == 0;
        passResist |= foreign;
        var shield = her.Swing is { } his ? (On: his, Meets: SwingDefence.Meets(kind.Wcid, weapon)) : default; // the share of his shield's level this attack meets; no shield for one who casts
        var type = WorstType(her, foreign ? SevenTypes : damageTypes, passResist, passArmour, passLife, shield);

        // what a rending or cleaving weapon leaves of her armour level: an armour rending by the base of its attack skill (SwingMath.ArmourRending);
        // an IgnoreArmor on the weapon or on the creature leaves 1 - (0.1 + 0.05 x the level of its spells) (GetArmorCleavingMod, 777-797); the lesser stands (DamageEvent.cs:292-298)
        var keep = 1.0;
        if (weapon is not null && (weapon.Imbued & CreatureArms.ArmourRending) != 0 && timing.AttackSkill is { } rend)
        {
            keep = SwingMath.ArmourRending(rend, timing.Ranged);
        }

        keep = weapon is { CleavesArmour: true } ? Math.Min(keep, 1.0 - (0.1 + (weapon.SpellLevel * 0.05))) : keep;
        keep = ratings.CleavesArmour ? Math.Min(keep, 1.0 - (0.1 + (ratings.SpellLevel * 0.05))) : keep;
        var noArmour = weapon is not null && (weapon.Imbued & CreatureArms.IgnoreAllArmour) != 0; // DamageEvent.cs:326-327

        // the weapon's own cut through her resistance (GetWeaponResistanceModifier, WorldObject_Weapon.cs:461-487): 1 + its ResistanceModifier against its ResistanceModifierType, or the rending of its element
        // (SwingMath.Rending). It stands in place of a vulnerability on her when it is the larger (Creature.GetResistanceMod, Creature_Properties.cs:134-135); her sheet holds none
        var cut = 1.0;
        if (weapon is not null)
        {
            var bit = RatingElements.BitOf(type);
            cut = weapon.ResistanceModifierType == bit ? 1.0 + (weapon.ResistanceModifier < 0 ? 1.0 : weapon.ResistanceModifier) : cut;
            if ((weapon.Imbued & SwingMath.RendingOf(bit)) != 0 && timing.AttackSkill is { } rends)
            {
                cut = Math.Max(cut, SwingMath.Rending(rends, timing.Ranged));
            }
        }

        // a vulnerability on her stands unless the weapon's own cut is the larger (Creature_Properties.cs:134-135); an attack that passes her life magic reads neither her protection nor the vulnerability
        var resistance = passResist ? cut : her.Resistance[type] * (((1 - vulnerable[type]) * cut) + (vulnerable[type] * Math.Max(vulnerability[type], cut)));
        resistance *= Shielded(type, passArmour, shield); // it multiplies the hit as her resistance does (DamageEvent.cs:365)

        // a hit of no damage type (ACE's DamageType.Undef): a weapon that states none, or a body part of d_Type 0. None of her pieces and no protection answers it (HerSheet.UntypedArmour). ACE picks the body
        // part by the swing (Monster_Melee.GetAttackPart); the rating reads the untyped part when it leaves more of its hit than the hardest typed one: the safe side
        var untyped = armed && damageTypes == 0;
        if (!armed && CreatureArms.UntypedPartOf(kind.Wcid) is var (untypedVal, untypedVar))
        {
            var through = 0.0;
            for (var j = 0; j < parts.Count; j++)
            {
                through += parts[j].Share * (((1 - imperilled) * her.ArmourOn(type, j, passArmour, passLife, 0, keep)) + (imperilled * her.ArmourOn(type, j, passArmour, passLife, imperil, keep))) * resistance;
            }

            var part = hitter with { DVal = untypedVal, DVar = untypedVar };
            if (damageTypes == 0 || FightLines.MaxHit(part) * (((1 - imperilled) * her.UntypedArmour(passLife, 0, keep)) + (imperilled * her.UntypedArmour(passLife, imperil, keep))) > FightLines.MaxHit(hitter) * through)
            {
                (hitter, untyped) = (part, true);
            }
        }

        // the creature's own ratings: every hit times (100 + DamageRating) / 100, a critical's rating with its CritDamageRating added (DamageEvent.cs:231-236, 277-280), and a hundredth of its CritRating on
        // its chance of a critical (WorldObject_Weapon.cs:307-308)
        var (rated, ratedCritical) = ((100.0 + ratings.Damage) / 100.0, (100.0 + ratings.Damage + ratings.CritDamage) / 100.0);
        var (low, high, critical, crit) = (
            FightLines.MaxHit(hitter) * (1 - hitter.DVar) * rated,
            FightLines.MaxHit(hitter) * rated,
            FightLines.CriticalHit(hitter) * ratedCritical,
            Math.Clamp(hitter.CriticalChance + (ratings.Crit / 100.0), 0, 1));
        var evaded = timing.Ranged ? defence.Missile : defence.Melee;
        var land = ((1 - exposed) * timing.StrikesLand(evaded)) + (exposed * timing.StrikesLand(evaded + exposure));
        var strikes = weight * timing.HitsPerSecond * land;
        tally.Attempts(weight * timing.HitsPerSecond);
        if (shield.On is { } sparing)
        {
            tally.Stamina(SwingDefence.StaminaTaken(weight * timing.HitsPerSecond, land, timing.Ranged ? sparing.SparedMissile : sparing.SparedMelee));
        }

        var (mean, second, third, largest) = (0.0, 0.0, 0.0, 0.0);
        for (var j = 0; j < parts.Count; j++)
        {
            // an imperil on her takes from her body armour (EnchantmentManager.GetBodyArmorMod); ArmourOn leaves it out for an attack that passes her life magic
            var factor = untyped
                ? ((1 - imperilled) * her.UntypedArmour(passLife, 0, keep)) + (imperilled * her.UntypedArmour(passLife, imperil, keep))
                : (noArmour ? 1.0 : ((1 - imperilled) * her.ArmourOn(type, j, passArmour, passLife, 0, keep)) + (imperilled * her.ArmourOn(type, j, passArmour, passLife, imperil, keep))) * resistance;
            var share = parts[j].Share;
            var plain = RoundedMean(low * factor, high * factor);
            var width = (high - low) * factor;
            var rare = Math.Round(critical * factor);
            mean += share * (((1 - crit) * plain) + (crit * rare));
            second += share * (((1 - crit) * ((plain * plain) + (width * width / 12.0) + RoundingVariance)) + (crit * rare * rare));
            third += share * (((1 - crit) * UniformCube(low * factor, high * factor)) + (crit * rare * rare * rare));
            largest = Math.Max(largest, rare);
            pieces[count++] = new Piece(Math.Round(low * factor), Math.Round(high * factor), strikes * share * (1 - crit));
            pieces[count++] = new Piece(rare, rare, strikes * share * crit);
        }

        tally.Strike(strikes, mean, second, third, largest);

        // ---- its spells: a cast that lands is one hit of the spell's range through her resistance (SpellProjectile.CalculateDamage, the critical at ACE's 5 % adding half the top)
        for (var i = 0; i < spells.Length && i < MostSpells; i++)
        {
            var s = spells[i];
            if (s.Share <= 0 || timing.Seconds <= 0)
            {
                continue;
            }

            CreatureSpell? entry = null;
            var book = kind.Offence.Spells;
            for (var k = 0; k < book.Count; k++)
            {
                if (book[k].Id == s.Id)
                {
                    entry = book[k];
                    break;
                }
            }

            // a spell the dats do not mark Resistable always lands (WorldObject.TryResistSpell, WorldObject_Magic.cs:119-124 @95ef426d); one it casts on itself is no hit on her
            var cast = CreatureArms.SpellFactOf(s.Id);
            if (cast is { Self: true })
            {
                continue;
            }

            var rate = weight * s.Share / timing.Seconds * (cast is { Resistable: false } ? 1.0 : Lands(s, defence.Magic, yielding, yield));
            if (s.MeanDamage <= 0)
            {
                // a life spell on her health. A harm takes a whole number drawn evenly from its Boost to its Boost plus BoostVariance (WorldObject_Magic.HandleCastSpell_Boost, WorldObject_Magic.cs:485-491
                // @95ef426d). A health drain takes its Proportion of her health as it stands, to its TransferCap (HandleCastSpell_Transfer, 719-727): her full health is read, the most it takes. Both pass
                // her health-drain resistance, which for a player with no rating is her natural resistance (Creature.GetResistanceMod(ResistanceType.HealthDrain), Creature_Properties.cs:207-208)
                var natural = HerSheet.NaturalResistance(her.StrengthBase, her.EnduranceBase);
                var (least, most) = (0.0, 0.0);
                if (entry is { Boost: < 0, DamageType: HealthDamage } harm)
                {
                    (least, most) = (Math.Round(Math.Min(-harm.Boost, -(harm.Boost + harm.BoostVariance)) * natural), Math.Round(Math.Max(-harm.Boost, -(harm.Boost + harm.BoostVariance)) * natural));
                }
                else if (entry is { TransferSource: HealthVital } && cast is { Proportion: > 0, TakesFromTarget: true } drain)
                {
                    // a transfer whose source is its target's health: a drain, which her drain resistance answers, or a Health to Mana Other, which moves her health into her own mana, which
                    // nothing answers and which the dats do not mark Resistable. ACE takes no more than fills what the destination lacks (WorldObject_Magic.cs:735-747): the destination's whole
                    // pool is read, as if it were empty, the most a cast takes
                    double? pool = drain.Destination switch
                    {
                        ManaVital => drain.GivesToCaster ? kind.Vitals.MaxMana : her.ManaMax,
                        StaminaVital => drain.GivesToCaster ? kind.Vitals.MaxStamina : her.StaminaMax,
                        _ => null,
                    };
                    var fills = pool is { } room && drain.LossPercent < 1 ? room / (1 - Math.Max(0, drain.LossPercent)) : double.MaxValue;
                    least = most = Math.Min(Math.Min(Math.Round(her.HealthMax * drain.Proportion * (drain.IsDrain ? natural : 1.0)), drain.TransferCap > 0 ? drain.TransferCap : double.MaxValue), Math.Round(fills));
                }
                else if (entry is { Element: HealthDamage } && cast is { DrainPercentage: > 0, DamageRatio: > 0 } life)
                {
                    // a life projectile (Martyr's Hecatomb): the caster gives its DrainPercentage of the health it has, and the projectile carries that times its DamageRatio (WorldObject_Magic.cs:1822,
                    // SpellProjectile.cs:465-488 @95ef426d) through her health-drain resistance. Its full health is read, the most a cast carries; ACE's critical adds half
                    least = Math.Round((kind.Vitals.MaxHealth ?? 0) * life.DrainPercentage * life.DamageRatio * natural);
                    most = Math.Round(least * (1 + AttackTimings.MagicCriticalAdd));
                    if (most > 0)
                    {
                        var pcl = AttackTimings.MagicCriticalChance;
                        tally.Spell(rate, ((1 - pcl) * least) + (pcl * most), ((1 - pcl) * least * least) + (pcl * most * most), ((1 - pcl) * least * least * least) + (pcl * most * most * most), most);
                        pieces[count++] = new Piece(least, least, rate * (1 - pcl));
                        pieces[count++] = new Piece(most, most, rate * pcl);
                    }

                    continue;
                }

                if (most > 0)
                {
                    var middle = (least + most) / 2;
                    tally.Spell(rate, middle, (middle * middle) + ((most - least) * (most - least) / 12.0), UniformCube(least, most), most);
                    pieces[count++] = new Piece(least, most, rate);
                }

                continue;
            }

            // one projectile of a cast strikes her (OneProjectile); a vulnerability it laid on her multiplies her resistance to the element
            var element = RatingElements.IndexOfBits(s.Element);
            var mod = her.SpellResistance(s.Element) * (element >= 0 ? 1 + (vulnerable[element] * (vulnerability[element] - 1)) : 1.0);
            var bottom = entry?.BaseIntensity ?? s.LargestDamage;
            // its DamageRating is on its spells too, and its CritDamageRating on a critical (SpellProjectile.cs:738-748 @95ef426d)
            var (lo, hi) = (bottom * mod * rated, s.LargestDamage * mod * rated);
            var add = (((AttackTimings.MagicCriticalAdd * s.LargestDamage * mod) + ((lo + hi) / 2 / rated)) * ratedCritical) - ((lo + hi) / 2);
            var pc = AttackTimings.MagicCriticalChance;
            var m = (lo + hi) / 2;
            var v = (hi - lo) * (hi - lo) / 12.0;
            tally.Spell(
                rate,
                m + (pc * add),
                ((1 - pc) * ((m * m) + v)) + (pc * (((m + add) * (m + add)) + v)),
                ((1 - pc) * UniformCube(lo, hi)) + (pc * UniformCube(lo + add, hi + add)),
                hi + add);
            pieces[count++] = new Piece(lo, hi, rate * (1 - pc));
            pieces[count++] = new Piece(lo + add, hi + add, rate * pc);
        }

        // ---- the spread of this outcome's hits, on its cadence (Cadence): every strike and every cast is a try
        var tries = timing.Seconds > 0 ? ((timing.PhysicalShare * timing.StrikesPerPhysical) + (1 - timing.PhysicalShare)) / timing.Seconds : 0;
        if (weight > 0 && tries > 0)
        {
            var (m, e2, e3) = ((tally.PerSecond - meanBefore) / weight / tries, (tally.Squares - squaresBefore) / weight / tries, (tally.Cubes - cubesBefore) / weight / tries);
            var (spread, skew) = (Math.Max(0, timing.PeriodSpread), timing.PeriodSkew);
            var (v, k3) = (Math.Max(0, e2 - (m * m)), e3 - (3 * e2 * m) + (2 * m * m * m));

            // his fights are short, so it counts when the first hit lands: its animation's strike frame after the attack's start, and an attack of several strikes has them all.
            // TODO(rating-first-hit): hers still reads one strike, landing as the attack starts
            var opening = her.Swing is null
                ? weight * (1 + spread) / 2 * m
                : weight * Math.Max(0, ((1 + spread) / 2) - (timing.HitDelaySeconds / timing.Seconds)) * tries * timing.Seconds * m;

            tally.Cadence(
                weight * tries * (v + (spread * m * m)),
                weight * tries * (k3 + (3 * spread * m * v) + (((3 * spread * spread) - skew) * m * m * m)),
                opening);
        }

        todo = foreign ? UntypedTodo : (passResist || passArmour) && her.ArmourLevels.IsDefaultOrEmpty ? PassTodo : null;
        return type;
    }

    /// <summary>
    /// Of a spell that throws several projectiles, one strikes her. ACE lays the projectiles out around the caster (<c>WorldObject.CalculateProjectileOrigins</c>, WorldObject_Magic.cs:1569-1672 @95ef426d) and aims the first
    /// at her (<c>CalculateProjectileVelocity</c> from <c>origins[0]</c>, 1521). With a spread angle each of the others flies turned by its own step of the angle (1796-1801), away from her. With none they fly side by side,
    /// a projectile's width and the spell's padding apart: at least 0.5 m of padding in every such spell of a creature's book (SELECT min(padding_Origin_X) FROM spell WHERE num_Projectiles &gt; 1 AND spread_Angle = 0, over
    /// the creature weenies' spell books: 76 spells, and 1 m in the 7 whose spread angle is not stated), wider than her body's 0.48 m (<c>NavCreatures.PlayerRadiusMetres</c>). The simulator counts one too (<c>TODO(fight-sim-volley-geometry)</c>).
    /// TODO(rating-volley-rows): 24 of those spells stack rows behind one another (dims_Origin_Y up to 8), which fly the first one's line; the bestiary holds no row count, so they are counted as one here as in the simulator.
    /// </summary>
    public const string OneProjectile = "one projectile of a cast strikes her";

    /// <summary>
    /// What is not read of a kind whose attacks pass her magic (85 creature weenies state IgnoreMagicResist and 62 IgnoreMagicArmor: SELECT type, count(*) FROM weenie_properties_bool WHERE type IN (65, 66) over the
    /// creature weenies). ACE takes her Armor Self off for the first and the Impenetrability and banes off her pieces for the second; her sheet keeps one armour table with all of them on.
    /// </summary>
    public const string PassTodo = "TODO(rating-ignore-magic-armour): this sheet holds no armour levels without its enchantments; a kind whose attacks pass her armour's magic is rated against no armour, and one that passes her life magic against her armour with her Armor Self still on";

    /// <summary>ACE's Skill ids of her three defences (ACE.Entity/Enum/Skill.cs @95ef426d), the keys a defence debuff names.</summary>
    private const uint MeleeDefenseSkill = 6, MissileDefenseSkill = 7, MagicDefenseSkill = 15;

    /// <summary>ACE's DamageType.Health (0x80), the vital a harm takes from, and vital 2, the health a drain's source names (<see cref="CreatureSpell"/>).</summary>
    private const int HealthDamage = 0x80, HealthVital = 2, StaminaVital = 4, ManaVital = 6;

    /// <summary>The chance <paramref name="spell"/> lands on her Magic Defense, a debuff of it standing at the chance <paramref name="yielding"/> and taking <paramref name="yield"/> (negative) from it.</summary>
    private static double Lands(SpellAttack spell, double? magicDefence, double yielding, double yield) =>
        yielding > 0 ? ((1 - yielding) * spell.LandsOn(magicDefence)) + (yielding * spell.LandsOn(magicDefence + yield)) : spell.LandsOn(magicDefence);

    /// <summary>
    /// The share of a fight a debuff stands on her (<see cref="Laid"/>). With no fight given: the chance one cast of it lands, <paramref name="landsOnce"/>, as if it stood from the first second. Over a
    /// fight of T seconds with n of the kind casting, each landing it <paramref name="landsPerSecond"/> times a second: the first one lands as the first arrival of that rate, so it stands at second t with
    /// the chance 1 - exp(-n r t), and over the fight for the mean of that, 1 - (1 - exp(-n r T)) / (n r T).
    /// </summary>
    private static double Standing(double landsOnce, double landsPerSecond, FightExposure? fight)
    {
        if (fight is not { } f || !double.IsFinite(f.Seconds) || f.Seconds <= 0)
        {
            return landsOnce;
        }

        var arrivals = landsPerSecond * Math.Max(1, f.Casters) * f.Seconds;
        return arrivals <= 1e-9 ? 0 : 1 - ((1 - Math.Exp(-arrivals)) / arrivals);
    }

    /// <summary>
    /// How a debuff of a creature's book is rated: by the share of the fight it stands on her (<see cref="Standing"/>), from the rate ACE's monster loop casts it at (<see cref="AttackTiming"/>) and the
    /// chance each cast lands on her Magic Defense (ACE's resist roll on the caster's skill in the spell's school). A kind rated with no fight given is rated as if each debuff stood from the first second at
    /// the chance one cast lands: the safe side. Read: a vulnerability to one of the seven damage types, an imperil, and a debuff of the defence its strikes are rolled against or of her Magic Defense. Not
    /// read: a debuff of her attributes, of her regeneration or of her own magic; what one kind's debuff does for another kind of the same pack; its mana running out before the cast.
    /// </summary>
    public const string Laid = "its debuffs stand on her for the fight at the chance they land";

    /// <summary>The DamageType bits of the seven elements her armour and her protections name (slash 0x1 to electric 0x40).</summary>
    private const uint SevenTypes = 0x7F;

    /// <summary>What is not read of a kind whose damage is of no type her sheet holds armour against.</summary>
    public const string UntypedTodo = "TODO(rating-untyped-damage): her armour against a damage type outside the seven is not in her sheet; the weakest of the seven stands in, with no resistance";

    /// <summary>The share of the hits the judged size covers (m6-plan.md D146, ruling 1: the p95 hit).</summary>
    public const double P95 = 0.95;

    /// <summary>The most spells of one kind whose sizes are kept for the p95 (the stack's bound; a book longer than this is cut, and no creature weenie's is: <c>IncomingTests</c> pins the longest).</summary>
    public const int MostSpells = 64;

    /// <summary>What rounding a hit to a whole number adds to its variance (a uniform error of one point's width).</summary>
    private const double RoundingVariance = 1.0 / 12.0;

    /// <summary>The DamageType index of <paramref name="types"/> that her armour (weighed by each part's share of the hits) and her resistance leave most of: the safe side, as <see cref="LiveFightLine"/> reads a creature of several types.</summary>
    private static int WorstType(HerSheet her, uint types, bool passResist, bool passArmour, bool passLife, (SheetSwing? On, double Meets) shield)
    {
        var mask = types == 0 ? 0x7Fu : types;
        var parts = ArmorReport.HitShares;
        var (worst, most) = (2, -1.0); // bludgeon when no bit of the seven is set
        for (var e = 0; e < RatingElements.Count; e++)
        {
            if ((mask & RatingElements.BitOf(e)) == 0)
            {
                continue;
            }

            var factor = 0.0;
            for (var j = 0; j < parts.Count; j++)
            {
                factor += parts[j].Share * her.ArmourOn(e, j, passArmour, passLife);
            }

            factor *= passResist ? 1.0 : her.Resistance[e];
            factor *= Shielded(e, passArmour, shield);
            if (factor > most)
            {
                (worst, most) = (e, factor);
            }
        }

        return worst;
    }

    /// <summary>What his shield leaves of a hit of a damage type from in front of him (<see cref="SwingDefence"/>); 1 for one who holds none.</summary>
    private static double Shielded(int element, bool passArmour, (SheetSwing? On, double Meets) shield) => shield.On is { } his ? ArmorReport.FactorOf(his.ShieldLevel(element, passArmour) * shield.Meets) : 1;

    /// <summary>
    /// The mean of a hit drawn evenly from <paramref name="low"/> to <paramref name="high"/> and rounded to a whole number, as ACE takes it from her health (<c>Player.TakeDamage</c>, Player_Combat.cs:422 @95ef426d:
    /// <c>(uint)Math.Round(amount)</c>). Rounding moves the mean of a small hit: a strike of 0.47 to 1.9 means 1.26, not 1.19.
    /// </summary>
    public static double RoundedMean(double low, double high)
    {
        (low, high) = (Math.Max(0, low), Math.Max(0, high));
        return high - low < 1e-9 ? Math.Round(high) : (RoundedIntegral(high) - RoundedIntegral(low)) / (high - low);
    }

    private static string? Todos(string? timing, string? own) => own is null ? timing : timing is null ? own : timing + "; " + own;

    /// <summary>The mean cube of a size drawn evenly from <paramref name="low"/> to <paramref name="high"/>.</summary>
    private static double UniformCube(double low, double high) => (low + high) * ((low * low) + (high * high)) / 4.0;

    /// <summary>The integral of round(t) from 0 to <paramref name="x"/>.</summary>
    private static double RoundedIntegral(double x)
    {
        var n = Math.Floor(x + 0.5);
        return (n * (n - 1) / 2) + (n * (x - n + 0.5));
    }

    /// <summary>The size the share <paramref name="q"/> of the hits stay at or under: the mixture of the pieces, each even from its low to its high at its rate.</summary>
    private static double Quantile(ReadOnlySpan<Piece> pieces, double q)
    {
        var (total, top) = (0.0, 0.0);
        foreach (var p in pieces)
        {
            total += p.Rate;
            top = p.Rate > 0 ? Math.Max(top, p.High) : top;
        }

        if (total <= 0)
        {
            return 0;
        }

        var (lo, hi) = (0.0, top);
        for (var i = 0; i < QuantileSteps; i++)
        {
            var x = (lo + hi) / 2;
            var under = 0.0;
            foreach (var p in pieces)
            {
                under += p.Rate * (x >= p.High ? 1 : x <= p.Low ? 0 : (x - p.Low) / (p.High - p.Low));
            }

            (lo, hi) = under >= q * total ? (lo, x) : (x, hi);
        }

        return hi;
    }

    /// <summary>The halvings of the p95's search: 2^-32 of the largest hit, far under a point of health. Not a game number.</summary>
    private const int QuantileSteps = 32;

    /// <summary>Its run speed from its Run skill, its motion table's run and its scale, a ground profile's facts before the tables' (<see cref="CreatureMovement"/>).</summary>
    private static double? Pace(CreatureCapabilities kind, CreaturePaces paces)
    {
        var run = kind.Movement.RunSkill ?? kind.Movement.TableRunSkill;
        var table = kind.Movement.MotionTable ?? kind.Timing?.MotionTable;
        if (run is not { } skill || table is not { } motion || motion == 0 || paces.AnimOf(motion) is not { } anim)
        {
            return null;
        }

        return CreaturePace.Speed(anim, CreaturePace.RunRate(skill), kind.Movement.Scale ?? kind.Body.Scale ?? 1.0);
    }
}
