using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// One war spell of hers (<see cref="BoltLine"/>) against one creature kind, with or without a vulnerability of its element on the target first. Of one who swings, a bolt is a strike of his swing (<see cref="SwingLine"/>): it lands
/// when it is not evaded, it takes no mana, and the swing's own figures stand beside it.
/// </summary>
/// <param name="Bolt">The bolt.</param>
/// <param name="Vulnerable">True when the line opens with a vulnerability of the bolt's element.</param>
/// <param name="Resist">ACE's <c>resistanceMod</c> on the target: its own resistance times the stronger of the vulnerability and the caster's cleaving.</param>
/// <param name="LandChance">The chance a cast that leaves her hand is not resisted (<see cref="ResistRoll.LandChance"/>).</param>
/// <param name="MeanHit">The mean of a hit that lands, the critical in it.</param>
/// <param name="HitVariance">The variance of a hit that lands.</param>
/// <param name="CastsToKill">The bolts a kill takes (<see cref="KindRating.HitsToKill"/> over the chance a cast lands), fizzles and resists counted; infinite when the bolt does nothing.</param>
/// <param name="SecondsPerKill">The seconds of those casts and of the opener.</param>
/// <param name="ManaPerKill">Their mana.</param>
/// <param name="XpPerKill">The experience of the kill on her modifier, 0 when the bestiary holds none.</param>
public readonly record struct BoltRating(BoltLine Bolt, bool Vulnerable, double Resist, double LandChance, double MeanHit, double HitVariance, double CastsToKill, double SecondsPerKill, double ManaPerKill, double XpPerKill)
{
    /// <summary>The chance a cast is made at all (<see cref="BoltLine.CastChance"/>).</summary>
    public double CastChance => Bolt.CastChance;

    /// <summary>
    /// The variance of the kill's seconds: her casts until the hits that land have taken its health. Each hit waits a geometric number of casts for one that is made and not resisted, and the hits a kill
    /// takes spread with their sizes (<see cref="KindRating.HitsAndSpread"/>); the opener waits the same way for its first cast that lands.
    /// </summary>
    public double SecondsVariance { get; init; }

    /// <summary>The third cumulant of the kill's seconds, from the same waits.</summary>
    public double SecondsThird { get; init; }

    /// <summary>The stamina a kill's swings take; 0 for a bolt.</summary>
    public double StaminaPerKill { get; init; }

    /// <summary>Of a swing's <see cref="SecondsPerKill"/>, those from the strike that kills to the end of that swing and its bar; 0 for a bolt.</summary>
    public double AfterSeconds { get; init; }

    /// <summary>The health a second his swings take without stamina; 0 for a bolt.</summary>
    public double SpentPerSecond { get; init; }

    public bool Kills => double.IsFinite(SecondsPerKill) && SecondsPerKill > 0;

    public double XpPerSecond => Kills ? XpPerKill / SecondsPerKill : 0;

    /// <summary>Her mean damage a second on the target while she casts this bolt, the opener not counted.</summary>
    public double DamagePerSecond(double loopSeconds) => Bolt.CastSeconds + loopSeconds > 0 ? MeanHit * LandChance * CastChance / (Bolt.CastSeconds + loopSeconds) : 0;
}

/// <summary>
/// What her bolts do to one creature kind, in closed form from ACE's <c>SpellProjectile.CalculateDamage</c> (docs/rating.md, "Her bolt on it"). The creature's facts come from the bestiary alone. Rating a kind allocates
/// nothing: the game, the walk and the fight ask it many times a second, and the dungeon ranking over every kind.
/// </summary>
/// <param name="Wcid">The kind.</param>
/// <param name="Health">Its maximum health.</param>
/// <param name="Best">Her line on it (<see cref="Of"/>); default when none is rated.</param>
/// <param name="Lines">How many lines her sheet holds on it (<see cref="AllLines"/>).</param>
/// <param name="Unrated">Why the kind is not rated (a named TODO), or null.</param>
public readonly record struct KindRating(uint Wcid, int Health, BoltRating Best, int Lines, string? Unrated)
{
    public const string HealthTodo = "TODO(m6-creature-health): the bestiary holds no maximum health above 0 for the kind";

    public const string DefenceTodo = "TODO(rating-kind-defence): the bestiary holds no Magic Defense for the kind";

    public const string NoBoltTodo = "TODO(rating-no-bolt): her sheet holds no bolt she can cast";

    /// <summary>The enchantments already on a target are not read. A kind that casts a protection on itself is rated with it by <see cref="With"/>, and without it by <see cref="Of"/>.</summary>
    public const string TargetEnchantmentsTodo = "TODO(rating-target-enchantments): the target's own protections and the enchantments already on it are not read";

    /// <summary>The most lines a sheet can hold: every war spell of one projectile (<see cref="WarProjectileRows.Count"/>), plain and opened by each of the seven levels of its element's vulnerability.</summary>
    public const int MostLines = WarProjectileRows.Count * 8;

    public bool Rated => Unrated is null && Best.Kills;

    /// <summary>
    /// Compare each available spell with and without its matching vulnerabilities. Damage per second alone
    /// can discard the fastest finisher or an equally fast spell that costs less mana.
    /// </summary>
    public static KindRating Of(HerSheet her, CreatureCapabilities kind) => Rate(her, kind, default, default, null);

    /// <summary>
    /// The kind rated with what it casts on itself (<see cref="TargetMagic"/>): its heals are health she must take too, and her bolts meet its own protection and its raised Magic Defense for the share of
    /// the kill they stand (<see cref="TargetMagic.Standing"/> over <paramref name="fight"/>; all of it with no fight given).
    /// </summary>
    public static KindRating With(HerSheet her, CreatureCapabilities kind, in TargetMagic magic, FightExposure? fight = null) => Rate(her, kind, default, in magic, fight);

    /// <summary>Every line she holds on the kind into <paramref name="lines"/> (at least <see cref="MostLines"/> long holds any sheet); returns how many were written.</summary>
    public static int AllLines(HerSheet her, CreatureCapabilities kind, Span<BoltRating> lines) => Rate(her, kind, lines, default, null).Lines;

    internal readonly record struct HuntLine(BoltLine Bolt, VulnerabilityLine? Opener);

    internal HuntLine? Attack { get; init; }

    internal static KindRating Hunt(HerSheet her, CreatureCapabilities kind, in TargetMagic magic, HuntLine attack, FightExposure? fight = null) =>
        Rate(her, kind, default, in magic, fight, attack) with { Attack = attack };

    private static KindRating Rate(HerSheet her, CreatureCapabilities kind, Span<BoltRating> into, in TargetMagic magic, FightExposure? fight, HuntLine? attack = null)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(kind);
        var numbers = KindNumbers.For(kind.Wcid, kind);
        if (numbers.MaxHealth is not { } health)
        {
            return new KindRating(kind.Wcid, 0, default, 0, HealthTodo);
        }

        if (her.Swing is { } his)
        {
            return Swung(her, his, kind, health, into, in magic, fight);
        }

        if (numbers.MagicDefence is not { } defence)
        {
            return new KindRating(kind.Wcid, health, default, 0, DefenceTodo);
        }

        // Once the picker has committed to a move, cost exactly that move, including when a ward changes exposure.
        if (attack is { } chosen)
        {
            var selected = chosen.Bolt;
            if (selected.SpellId == 0)
            {
                return new KindRating(kind.Wcid, health, default, 0, NoBoltTodo);
            }

            var line = LineWith(her, kind, health, defence, in selected, chosen.Opener, in magic, magic.Standing(fight, selected.Element));
            return new KindRating(kind.Wcid, health, line, 1, null);
        }

        var best = default(BoltRating);
        var count = 0;
        foreach (ref readonly var bolt in her.Bolts.AsSpan())
        {
            var standing = magic.Standing(fight, bolt.Element);
            var plain = LineWith(her, kind, health, defence, in bolt, null, in magic, standing);
            if (count == 0)
            {
                best = plain;
            }

            Better(in plain, ref best);
            Write(in plain, into, ref count);
            foreach (var v in her.Vulnerabilities)
            {
                if (v.Element != bolt.Element)
                {
                    continue;
                }

                var opened = LineWith(her, kind, health, defence, in bolt, v, in magic, standing);
                Better(in opened, ref best);
                Write(in opened, into, ref count);
            }
        }

        return new KindRating(kind.Wcid, health, best, count, count == 0 ? NoBoltTodo : null);
    }

    /// <summary>His swing at the kind: one line, the swing his fight sends (<see cref="SwingBook"/>).</summary>
    private static KindRating Swung(HerSheet her, SheetSwing his, CreatureCapabilities kind, int health, Span<BoltRating> into, in TargetMagic magic, FightExposure? fight)
    {
        if (his.Book?.On(kind) is not { Unrated: null } line)
        {
            return new KindRating(kind.Wcid, health, default, 0, his.Book?.On(kind).Unrated ?? SheetSwing.NoSwingTodo);
        }

        var swung = line.Rating(in magic, fight) with { XpPerKill = (kind.Reward.Xp ?? 0) * her.XpModifier };
        var count = 0;
        Write(in swung, into, ref count);
        return new KindRating(kind.Wcid, health, swung, count, null);
    }

    /// <summary>Keeps the line that kills in fewer seconds, the less mana on a tie; a line that kills over one that does not.</summary>
    private static void Better(in BoltRating line, ref BoltRating best)
    {
        if (line.Kills && (!best.Kills || line.SecondsPerKill < best.SecondsPerKill || (line.SecondsPerKill == best.SecondsPerKill && line.ManaPerKill < best.ManaPerKill)))
        {
            best = line;
        }
    }

    private static void Write(in BoltRating line, Span<BoltRating> into, ref int at)
    {
        if (at < into.Length)
        {
            into[at] = line;
        }

        at++;
    }

    /// <summary>One bolt on the kind, opened by <paramref name="vulnerability"/> when given.</summary>
    public static BoltRating Line(HerSheet her, CreatureCapabilities kind, int health, int magicDefence, in BoltLine bolt, VulnerabilityLine? vulnerability) =>
        LineWith(her, kind, health, magicDefence, in bolt, vulnerability, default, 0);

    /// <summary>
    /// One bolt on the kind with what it casts on itself: its heals in what it regenerates, and its own protection and raised Magic Defense for the share <paramref name="standing"/> of the kill. The
    /// kill's numbers are the two kills', with and without its enchantments, at those shares.
    /// </summary>
    public static BoltRating LineWith(HerSheet her, CreatureCapabilities kind, int health, int magicDefence, in BoltLine bolt, VulnerabilityLine? vulnerability, in TargetMagic magic, double standing)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(kind);
        var plain = Kill(her, kind, health, magicDefence, in bolt, vulnerability, magic.HealPerSecond, 1.0, 1.0, 0);
        if (!(standing > 0) || !magic.Wards)
        {
            return plain;
        }

        var warded = Kill(her, kind, health, magicDefence, in bolt, vulnerability, magic.HealPerSecond, magic.RegenFactor, magic.Protection(bolt.Element), magic.MagicDefenceAdd);
        return Mixed(in plain, in warded, standing);
    }

    /// <summary>The kill whose target has its own enchantments on it for the share <paramref name="standing"/> of it: the numbers of the two kills, without and with them, at those shares.</summary>
    internal static BoltRating Mixed(in BoltRating plain, in BoltRating warded, double standing)
    {
        var s = Math.Min(1.0, standing);
        static double Mix(double a, double b, double share) => share >= 1 ? b : ((1 - share) * a) + (share * b);
        var apart = double.IsFinite(warded.SecondsPerKill) && double.IsFinite(plain.SecondsPerKill) ? warded.SecondsPerKill - plain.SecondsPerKill : 0;
        return plain with
        {
            Resist = Mix(plain.Resist, warded.Resist, s),
            LandChance = Mix(plain.LandChance, warded.LandChance, s),
            MeanHit = Mix(plain.MeanHit, warded.MeanHit, s),
            HitVariance = Mix(plain.HitVariance, warded.HitVariance, s),
            CastsToKill = Mix(plain.CastsToKill, warded.CastsToKill, s),
            SecondsPerKill = Mix(plain.SecondsPerKill, warded.SecondsPerKill, s),
            ManaPerKill = Mix(plain.ManaPerKill, warded.ManaPerKill, s),
            SecondsVariance = Mix(plain.SecondsVariance, warded.SecondsVariance, s) + (s * (1 - s) * apart * apart),
            SecondsThird = Mix(plain.SecondsThird, warded.SecondsThird, s),
            StaminaPerKill = Mix(plain.StaminaPerKill, warded.StaminaPerKill, s),
            AfterSeconds = Mix(plain.AfterSeconds, warded.AfterSeconds, s),
            SpentPerSecond = plain.SpentPerSecond > 0 ? 1 / Mix(1 / plain.SpentPerSecond, 1 / warded.SpentPerSecond, s) : 0,
        };
    }

    /// <summary>
    /// The variance and the third cumulant of the seconds until so many hits have landed: each hit waits a geometric number of casts for one that lands (mean 1 / q, variance (1 - q) / q^2, third cumulant (1 - q)(2 - q) / q^3), summed
    /// over a random number of hits.
    /// </summary>
    /// <param name="hits">The mean number of hits.</param>
    /// <param name="hitsVariance">Its variance.</param>
    /// <param name="lands">The chance q that a cast lands.</param>
    /// <param name="cycle">The seconds of a cast.</param>
    internal static (double Variance, double Third) WaitsSpread(double hits, double hitsVariance, double lands, double cycle)
    {
        var (wait, waitThird) = ((1 - lands) / (lands * lands), (1 - lands) * (2 - lands) / (lands * lands * lands));
        return (((hits * wait) + (hitsVariance / (lands * lands))) * cycle * cycle, ((hits * waitThird) + (3 * hitsVariance * wait / lands)) * cycle * cycle * cycle);
    }

    private static BoltRating Kill(HerSheet her, CreatureCapabilities kind, int health, int magicDefence, in BoltLine bolt, VulnerabilityLine? vulnerability, double healPerSecond, double regenFactor, double protection, double defenceAdd)
    {
        var defence = (uint)Math.Max(0, Math.Round(magicDefence + defenceAdd));

        // Creature.GetResistanceMod (Creature_Properties.cs:100-152, 185-205 @95ef426d): the kind's own resistance times its protection and the vulnerability on it, which is the life spell's or the weapon's cleaving, whichever is stronger
        var cleave = her.Cleave[bolt.Element];
        var resist = RatingElements.ResistOf(kind.Wcid, bolt.Element) * protection * Math.Max(vulnerability?.Magnitude ?? 1.0, cleave);
        var factor = her.Elemental[bolt.Element] * resist * her.DamageRating;
        var (mean, variance) = Hit(in bolt, her.WarMagic, her.CritChance, factor);
        var land = ResistRoll.LandChance(her.WarMagic, defence);
        var cycle = bolt.CastSeconds + her.LoopSeconds;
        var lands = land * bolt.CastChance;
        var perCast = mean * lands;

        // what the kind regenerates and heals itself while she casts is health she must take too (its heartbeat's rate, Creature_Vitals.cs:102-236): the kill's health scaled by the share of each cast it gives back
        var regenerated = (((kind.Vitals.HealthPerSecond ?? 0) * regenFactor) + healPerSecond) * cycle;
        var toTake = perCast > regenerated ? health * perCast / (perCast - regenerated) : double.PositiveInfinity;
        var hitsVariance = 0.0;
        var hits = perCast > regenerated ? HitsAndSpread(toTake, mean, variance, OneHitUnder(in bolt, her.WarMagic, her.CritChance, factor, toTake), out hitsVariance) : double.PositiveInfinity;
        var casts = hits / lands;
        var (seconds, mana) = (casts * cycle, casts * bolt.Mana);

        var (spread, third) = double.IsFinite(casts) && lands > 0 ? WaitsSpread(hits, hitsVariance, lands, cycle) : (0.0, 0.0);

        if (vulnerability is { } v)
        {
            // the opener: her vulnerability cast until it lands (the cast's chance, then ACE's resist roll on her Life Magic, WorldObject_Magic.cs:104-168)
            var opens = v.CastChance * ResistRoll.LandChance(her.LifeMagic, defence);
            var tries = opens > 0 ? 1.0 / opens : double.PositiveInfinity;
            var opener = v.CastSeconds + her.LoopSeconds;
            (seconds, mana) = (seconds + (tries * opener), mana + (tries * v.Mana));
            if (opens > 0)
            {
                spread += (1 - opens) / (opens * opens) * opener * opener;
                third += (1 - opens) * (2 - opens) / (opens * opens * opens) * opener * opener * opener;
            }
        }

        return new BoltRating(bolt, vulnerability is not null, resist, land, mean, variance, casts, seconds, mana, (kind.Reward.Xp ?? 0) * her.XpModifier) { SecondsVariance = spread, SecondsThird = third };
    }

    /// <summary>Over this many hits a kill, the sum of <see cref="HitsToKill"/> gives way to the renewal form it converges to (<see cref="VitalsPolicy.BoltsToKill"/>). A numerical bound, not a game number: <c>KindRatingTests</c> shows the two within 1 % there.</summary>
    public const double RenewalFromHits = 64;

    /// <summary>
    /// The mean number of hits that take <paramref name="health"/>: the sum over n of the chance n hits have not yet taken it. No hit has taken it at n = 0; one hit's chance is exact (<paramref name="oneHitUnder"/>, the roll's own
    /// spread); from two hits on the sum of the hits is taken as normal. The fight's own form (<see cref="VitalsPolicy.BoltsToKill"/>: health over the mean plus the mean overshoot) is the limit of this sum for many hits and is
    /// used past <see cref="RenewalFromHits"/>; for a kill of one to three bolts it overstates (2.17 against the simulator's 2.05 for the fixture's two-bolt kill, where this sum gives 2.08).
    /// </summary>
    /// <param name="health">The health to take.</param>
    /// <param name="mean">The mean of a hit that lands.</param>
    /// <param name="variance">Its variance.</param>
    /// <param name="oneHitUnder">The chance one hit that lands is under <paramref name="health"/> (<see cref="OneHitUnder"/>).</param>
    public static double HitsToKill(double health, double mean, double variance, double oneHitUnder) => HitsAndSpread(health, mean, variance, oneHitUnder, out _);

    /// <summary>
    /// <see cref="HitsToKill"/> with the variance of the number of hits into <paramref name="hitsVariance"/>: from the same chances, the mean square is the sum over n of
    /// (2n + 1) times the chance n hits have not yet taken the health. Past <see cref="RenewalFromHits"/> it is the renewal form's, health x variance / mean cubed.
    /// </summary>
    public static double HitsAndSpread(double health, double mean, double variance, double oneHitUnder, out double hitsVariance)
    {
        hitsVariance = 0;
        if (health <= 0)
        {
            return 0;
        }

        if (mean <= 0 || double.IsPositiveInfinity(health))
        {
            return double.PositiveInfinity;
        }

        if (health / mean > RenewalFromHits)
        {
            hitsVariance = health * Math.Max(0, variance) / (mean * mean * mean);
            return VitalsPolicy.BoltsToKill(new VitalsPolicyFacts { BoltMeanDamage = mean, BoltSpread = 2 * Math.Sqrt(3 * variance), BoltLandChance = 1 }, health);
        }

        var one = Math.Clamp(oneHitUnder, 0, 1);
        var (hits, square) = (1.0 + one, 1.0 + (3 * one));
        var deviation = Math.Sqrt(Math.Max(0, variance));
        for (var n = 2; ; n++)
        {
            var over = (n * mean) - health;
            var under = deviation > 0 ? RatingMath.UpperTail(over / (deviation * Math.Sqrt(n))) : over < 0 ? 1.0 : 0.0;
            hits += under;
            square += ((2 * n) + 1) * under;
            if (over > 0 && under < SumEnd)
            {
                hitsVariance = Math.Max(0, square - (hits * hits));
                return hits;
            }
        }
    }

    /// <summary>The term under which the sum of <see cref="HitsToKill"/> ends. Not a game number.</summary>
    private const double SumEnd = 1e-9;

    /// <summary>The chance one hit of <paramref name="bolt"/> that lands does less than <paramref name="health"/>: the share of ACE's whole-number roll under it, with and without the critical's add (see <see cref="Hit"/>).</summary>
    public static double OneHitUnder(in BoltLine bolt, uint warMagic, double critChance, double factor, double health)
    {
        if (factor <= 0)
        {
            return 1;
        }

        var (min, max) = ((double)bolt.MinDamage, (double)bolt.MaxDamage);
        var width = max - min + 1;
        var skillBonus = warMagic > bolt.Power ? min * ((warMagic - bolt.Power) / 1000.0) : 0.0;
        var roll = (health / factor) - skillBonus; // the roll a plain hit needs to reach the health
        var p = Math.Clamp(critChance, 0, 1);
        double Under(double needed) => Math.Clamp((Math.Ceiling(needed) - min) / width, 0, 1);
        return ((1 - p) * Under(roll)) + (p * Under(roll - (0.5 * max)));
    }

    /// <summary>
    /// The mean and the variance of a war bolt's hit that lands, from ACE's <c>SpellProjectile.CalculateDamage</c> (SpellProjectile.cs:378-560 @95ef426d):
    /// <list type="bullet">
    /// <item>the roll: an integer drawn evenly from <c>MinDamage</c> to <c>MaxDamage</c>, both ends in (<c>ThreadSafeRandom.Next(int, int)</c>, line 537): mean <c>(min + max) / 2</c>, variance <c>((max - min + 1)² - 1) / 12</c>;</item>
    /// <item>the skill bonus: <c>MinDamage x (skill - Power) / 1000</c> when her skill is over the spell's power (lines 526-536), a constant;</item>
    /// <item>the critical: at <paramref name="critChance"/> (<c>GetWeaponMagicCritFrequency</c>, WorldObject_Weapon.cs:329-354) half of <c>MaxDamage</c> is added (lines 493-521; ACE's default critical multiplier 1);</item>
    /// <item><paramref name="factor"/> multiplies the sum: the caster's elemental modifier, the target's resistance (line 557) and the damage rating <c>DamageTarget</c> applies (lines 729-761).</item>
    /// </list>
    /// ACE rounds the damage to a whole number as it takes it from the target's health (<c>DamageTarget</c>, line 779); the rounding is not in the variance.
    /// </summary>
    public static (double Mean, double Variance) Hit(in BoltLine bolt, uint warMagic, double critChance, double factor)
    {
        var (min, max) = ((double)bolt.MinDamage, (double)bolt.MaxDamage);
        var width = max - min + 1;
        var skillBonus = warMagic > bolt.Power ? min * ((warMagic - bolt.Power) / 1000.0) : 0.0;
        var critical = 0.5 * max;
        var p = Math.Clamp(critChance, 0, 1);
        var mean = ((min + max) / 2.0) + skillBonus + (p * critical);
        var variance = (((width * width) - 1) / 12.0) + (p * (1 - p) * critical * critical);
        return (mean * factor, variance * factor * factor);
    }
}
