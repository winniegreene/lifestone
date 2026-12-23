using System.Collections.Frozen;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Fighter;

/// <summary>A melee weapon in his hands as ACE's damage reads it, its own enchantments and his auras in.</summary>
/// <param name="Name">Its name, for a line.</param>
/// <param name="DamageType">Its DamageType bits.</param>
/// <param name="AttackType">Its AttackType bits.</param>
/// <param name="Top">The most it rolls (<c>BaseDamageMod.MaxDamage</c>).</param>
/// <param name="Variance">The share of <paramref name="Top"/> its least roll lacks (<c>BaseDamageMod.MinDamage</c>).</param>
public sealed record SwingWeapon(string Name, uint DamageType, uint AttackType, double Top, double Variance)
{
    /// <summary>ACE's critical chance of a weapon that states none (<c>WorldObject_Weapon.defaultPhysicalCritFrequency</c>).</summary>
    public const double DefaultCriticalChance = 0.1;

    /// <summary>The chance of a critical, his critical rating in (<c>WorldObject_Weapon.GetWeaponCriticalChance</c>).</summary>
    public double CriticalChance { get; init; } = DefaultCriticalChance;

    /// <summary>What a critical adds, times the top of a roll (<c>WorldObject_Weapon.GetWeaponCritDamageMod</c>).</summary>
    public double CriticalMultiplier { get; init; } = 1;

    /// <summary>The share of a target's armour that counts: less for a weapon that rends or ignores armour (<c>DamageEvent</c>'s ignoreArmorMod).</summary>
    public double ArmourLeft { get; init; } = 1;

    /// <summary>What it multiplies a target's resistance by, by DamageType bit; 1 for a type it does not hold (<c>WorldObject_Weapon.GetWeaponResistanceModifier</c>).</summary>
    public IReadOnlyDictionary<uint, double> Cuts { get; init; } = FrozenDictionary<uint, double>.Empty;
}

/// <summary>Him as a swing reads him. <see cref="SwingSheetLive"/> makes it from the live state.</summary>
/// <param name="Weapon">The weapon in his main hand.</param>
/// <param name="Stance">The stance he swings in, by what he holds.</param>
/// <param name="Attack">His attack skill, the weapon's offence in (<see cref="SwingMath.AttackSkill"/>).</param>
/// <param name="AttributeFactor">What his Strength or Coordination makes of a hit (<see cref="SwingMath.AttributeFactor"/>).</param>
/// <param name="AnimationSpeed">How fast his swings play (<see cref="SwingMath.AnimationSpeed"/>).</param>
/// <param name="Burden">The burden of what is in his two hands.</param>
/// <param name="StaminaShare">The share of a swing's stamina his Endurance leaves (<see cref="SwingMath.StaminaShare"/>).</param>
public sealed record SwingSheet(SwingWeapon Weapon, uint Stance, uint Attack, double AttributeFactor, double AnimationSpeed, int Burden, double StaminaShare)
{
    /// <summary>His damage rating, the 5 of a mastered weapon in (<c>Player.GetHeritageBonus</c>).</summary>
    public int DamageRating { get; init; }

    /// <summary>What a critical of his adds to it (<c>Creature.GetCritDamageRating</c>).</summary>
    public int CriticalDamageRating { get; init; }
}

/// <summary>A creature as a swing at it reads it.</summary>
/// <param name="Name">Its name, for a line.</param>
/// <param name="MeleeDefence">Its Melee Defense (<c>Creature.GetEffectiveDefenseSkill</c>).</param>
/// <param name="Body">Its armour and resist ratings.</param>
/// <param name="Resist">Its resistance by element, 1 for none.</param>
/// <param name="Health">Its maximum health.</param>
/// <param name="HealthPerSecond">The health it regains a second.</param>
public sealed record SwingTarget(string Name, uint MeleeDefence, CreatureArmourRow Body, Func<string, double> Resist, int Health, double HealthPerSecond)
{
    private static readonly CreatureArmourRow BareBody = new(
        0,
        [.. Enumerable.Repeat<ArmourShare[]>([new ArmourShare(1, 0)], CreatureArmourRow.HeightCount * CreatureArmourRow.SideCount)],
        ArmourSheet.DamageTypes.ToFrozenDictionary(t => t.Key, _ => 1.0),
        default,
        0,
        0,
        0,
        StruckGear.None);

    /// <summary>True for a creature of which nothing is known.</summary>
    public bool IsBare => ReferenceEquals(Body, BareBody);

    /// <summary>True when these figures are all a strike meets: the creature is known, and its build holds nothing else that a strike reads.</summary>
    public bool IsWhole => !IsBare && Body.Gear == StruckGear.None;

    /// <summary>A creature of which nothing is known: no armour, no resistance. A swing at it says what he does to bare skin and nothing of the creature.</summary>
    public static SwingTarget Bare(string name) => new(name, 0, BareBody, _ => 1, 0, 0);

    /// <summary>The creature of class <paramref name="wcid"/> as the bestiary holds it, with no enchantment on it. What it does not hold goes to <paramref name="unknown"/>; without all a swing reads it is <see cref="Bare"/>.</summary>
    public static SwingTarget Of(uint wcid, SkillTableData? skills, ICollection<string> unknown)
    {
        ArgumentNullException.ThrowIfNull(unknown);
        var kind = Bestiary.Find(wcid);
        var name = kind?.Identity.Name ?? "creature";
        if (Bestiary.ArmourOf(wcid) is not { } body || kind?.Vitals is not { MaxHealth: { } health, HealthPerSecond: { } regains } || Bestiary.MeleeDefenceOf(wcid, skills?.TryGetSkill(FighterTemplate.MeleeDefense, out var entry) == true ? entry : null) is not { } defence)
        {
            unknown.Add($"TODO(swing-creature-unknown): the bestiary lacks the armour, the health or the Melee Defense of class {wcid} ({name}): he swings at it as at bare skin");
            return Bare(name);
        }

        if (body.Gear != StruckGear.None)
        {
            unknown.Add($"TODO(swing-target-gear): class {wcid} ({name}) may hold what a strike also reads ({body.Gear}): its body alone is counted");
        }

        return new SwingTarget(name, defence, body, element => Bestiary.ResistOf(wcid, element), health, regains);
    }
}

/// <summary>What a strike of a swing does, each hit rounded to the health it takes (<c>Creature.TakeDamage</c>).</summary>
/// <param name="Element">The damage type; the first of several a weapon rolls between.</param>
/// <param name="Lands">The chance that a strike lands.</param>
/// <param name="Mean">The mean health a landed strike takes, criticals counted.</param>
/// <param name="Top">The most it takes without a critical.</param>
/// <param name="CriticalTop">The most a critical takes.</param>
/// <param name="Hits">The chance of each health loss, by its size; a strike that does not land is at 0.</param>
public sealed record SwingBlow(string Element, double Lands, double Mean, int Top, int CriticalTop, IReadOnlyList<double> Hits)
{
    /// <summary>The mean health a strike takes, evades counted.</summary>
    public double Expected => Lands * Mean;
}

/// <summary>A swing in seconds, each wait ended on a pass of the server's world (<see cref="SwingMath.OnPass"/>).</summary>
/// <param name="Strikes">When each strike falls, from the swing's start.</param>
/// <param name="Seconds">From one swing's start to the next.</param>
public sealed record SwingClock(IReadOnlyList<double> Strikes, double Seconds);

/// <summary>His mean kill with one swing and stamina to spare.</summary>
/// <param name="Swings">The swings, the killing one counted.</param>
/// <param name="Seconds">From the first swing's start to the strike that kills it.</param>
public sealed record SwingKill(double Swings, double Seconds);

/// <summary>
/// What a sword or another one-handed weapon does in a player's hand, as ACE works it out (ACEmulator/ACE@95ef426d). Pure: every figure comes in. The walk through it and a worked example are in docs/hazzard.md, "How he
/// fights"; <c>SwingSimulatorTests</c> hold it against tools/fight-sim.
/// </summary>
public static class SwingMath
{
    /// <summary>The server makes at most 60 passes over its world a second (<c>WorldManager.UpdateWorld</c>'s rate limiter).</summary>
    private const double PassesPerSecond = 60;

    /// <summary>The powers where ACE's three ranges begin (<c>Player_Melee.GetPowerRange</c>): each costs its own stamina.</summary>
    private const float MediumPower = 0.33f, HighPower = 0.66f;

    /// <summary>The damage types a weapon of several strikes with at a low power: slash, pierce and bludgeon (<c>DamageTypeExtensions.SelectDamageType</c>).</summary>
    private const uint Physical = 0x7, SlashAndPierce = 0x3, Pierce = 0x2, Slash = 0x1;

    /// <summary>ACE's AttackType.Thrusts: Thrust, DoubleThrust and TripleThrust.</summary>
    private const uint Thrusts = 0x182;

    /// <summary>Where a fight at contact puts him: before the creature, on either side of its middle (<c>WorldObject.GetRelativeDir</c>).</summary>
    private static readonly StruckSide[] Front = [StruckSide.LeftFront, StruckSide.RightFront];

    /// <summary>True for a thrust of an AttackType, a double or triple one counted.</summary>
    internal static bool IsThrust(uint attackType) => (attackType & Thrusts) != 0;

    /// <summary>His attack skill with the weapon's offence and his aura (<c>Player_Combat.GetEffectiveAttackSkill</c>); the power of a swing does not change it.</summary>
    public static uint AttackSkill(uint skill, double offence) => (uint)Math.Round(skill * (float)offence);

    /// <summary>The chance that a strike is not evaded (<c>DamageEvent.GetEvadeChance</c>, <c>SkillCheck.GetSkillChance</c>).</summary>
    public static double HitChance(uint attack, uint defence) => Bestiary.SkillChance(attack, defence);

    /// <summary>What Strength, or Coordination for a Finesse weapon, makes of a hit (<c>SkillFormula.GetAttributeMod</c>).</summary>
    public static double AttributeFactor(uint attribute) => FightDebuffs.AttributeMod(attribute);

    /// <summary>What the power makes of a hit (<c>Player_Combat.GetPowerMod</c>).</summary>
    public static double PowerFactor(double power) => power + 0.5;

    /// <summary>A damage rating as a factor (<c>Creature_Rating.GetPositiveRatingMod</c>, and <c>GetNegativeRatingMod</c> for one under 0).</summary>
    public static double RatingFactor(int rating) => rating < 0 ? ResistFactor(-rating) : (100 + rating) / 100.0;

    /// <summary>A resist rating as a factor (<c>Creature_Rating.GetNegativeRatingMod</c>).</summary>
    public static double ResistFactor(int rating) => rating < 0 ? RatingFactor(-rating) : 100.0 / (100 + rating);

    /// <summary>How fast a swing plays (<c>Creature_Combat.GetAnimSpeed</c>), by his Quickness and the weapon's time with its auras (<c>WorldObject_Weapon.GetWeaponSpeed</c>).</summary>
    public static double AnimationSpeed(uint quickness, uint weaponTime) => AttackTimings.AnimSpeed(quickness, weaponTime);

    /// <summary>The share of a swing's stamina his own Endurance, without enchantments, leaves (<c>Player_Combat.GetStaminaMod</c>).</summary>
    public static double StaminaShare(uint endurance) => Math.Clamp(1.0 - ((endurance - 50.0) / 480.0), 0.5, 1.0);

    /// <summary>What a swing costs (<c>Player_Combat.GetAttackStamina</c>, <c>StaminaTable</c>): by the range of its power and the burden in his two hands, never under 1.</summary>
    public static int Stamina(float power, int burden, double share)
    {
        // StaminaTable: what each full 1600, 1200 and 700 of burden costs, the largest first
        (int Burden, double Cost)[] steps = power < MediumPower ? [(1600, 1.5), (1200, 1), (700, 1)] : power < HighPower ? [(1600, 3), (1200, 2), (700, 1)] : [(1600, 6), (1200, 4), (700, 2)];
        var cost = 0.0;
        foreach (var step in steps)
        {
            cost += burden / step.Burden * step.Cost;
            burden %= step.Burden;
        }

        return (int)Math.Round(Math.Max(cost * share, 1));
    }

    /// <summary>ACE's ImbuedEffectType of a critical chance and of a critical multiplier that grow with the skill (ACE.Entity/Enum/ImbuedEffectType.cs); the others are <see cref="CreatureArms"/>'.</summary>
    internal const uint CriticalStrikeEffect = 0x1, CripplingBlowEffect = 0x2;

    /// <summary>The critical chance of a weapon imbued with Critical Strike, by his skill without enchantments (<c>WorldObject_Weapon.GetCriticalStrikeMod</c>).</summary>
    public static double CriticalStrike(uint skill) => Math.Max(SwingWeapon.DefaultCriticalChance, Math.Max(0, Imbuing(skill) - 100) / 600.0);

    /// <summary>The critical multiplier of one imbued with Crippling Blow (<c>GetCripplingBlowMod</c>).</summary>
    public static double CripplingBlow(uint skill) => Math.Max(1, Math.Max(0, Imbuing(skill) - 40) / 60.0);

    /// <summary>The share of an armour one imbued with Armor Rending leaves (<c>GetArmorRendingMod</c>).</summary>
    public static double ArmourRending(uint skill) => 1 - (Math.Max(0, Imbuing(skill) - 160) / 400.0);

    /// <summary>What one imbued with the rending of an element multiplies the resistance to it by (<c>GetRendingMod</c>).</summary>
    public static double Rending(uint skill) => Math.Clamp(Imbuing(skill) / 160.0, 1, 2.5);

    /// <summary>The imbue that rends the resistance to a DamageType bit (<c>GetRendDamageType</c>), 0 for none.</summary>
    internal static uint RendingOf(uint damageType) => damageType switch
    {
        0x1 => CreatureArms.SlashRending,
        0x2 => CreatureArms.PierceRending,
        0x4 => CreatureArms.BludgeonRending,
        0x8 => CreatureArms.ColdRending,
        0x10 => CreatureArms.FireRending,
        0x20 => CreatureArms.AcidRending,
        0x40 => CreatureArms.ElectricRending,
        _ => 0,
    };

    /// <summary>The skill a melee weapon's imbue reads, 400 at most (<c>GetBaseSkillImbued</c>).</summary>
    private static int Imbuing(uint skill) => (int)Math.Min(skill, 400);

    /// <summary>A wait as the server keeps it: it ends on the first world pass at or past it. A thousandth of a pass is a float's error, not another pass.</summary>
    public static double OnPass(double seconds) => Math.Ceiling((seconds * PassesPerSecond) - 1e-3) / PassesPerSecond;

    /// <summary>
    /// The seconds of a swing (<c>Player_Melee.Attack</c>): the animation at his speed, each strike of it waited for in turn, then the power bar's refill, the power in seconds. One weapon in his hands: with two the refill
    /// is a fifth less.
    /// </summary>
    public static SwingClock Clock(SwingMotion motion, double speed, float power)
    {
        ArgumentNullException.ThrowIfNull(motion);
        var length = motion.Seconds / speed;
        var (at, before, strikes) = (0.0, 0.0, new List<double>());
        foreach (var strike in motion.Strikes)
        {
            at += OnPass((strike - before) * length);
            before = strike;
            strikes.Add(at);
        }

        return new SwingClock(strikes, at + OnPass((1 - before) * length) + OnPass(power));
    }

    /// <summary>
    /// What a strike of a swing does to <paramref name="it"/> (<c>DamageEvent.DoCalculateDamage</c>): the evade roll, the part it lands on by its height and the side he stands on, that part's armour, the resistance and the
    /// ratings. A plain hit rolls evenly between the weapon's least and most; a critical is its most, and that again by the weapon's multiplier.
    /// </summary>
    public static SwingBlow Blow(SwingSheet him, SwingTarget it, uint attackType, AttackHeight height, float power)
    {
        ArgumentNullException.ThrowIfNull(him);
        ArgumentNullException.ThrowIfNull(it);
        var weapon = him.Weapon;
        var chance = HitChance(him.Attack, it.MeleeDefence);
        var critical = Math.Clamp(weapon.CriticalChance * ResistFactor(it.Body.CritResist), 0, 1);
        var factor = him.AttributeFactor * PowerFactor(power);
        var plain = weapon.Top * factor * RatingFactor(him.DamageRating) * ResistFactor(it.Body.DamageResist);
        var hard = weapon.Top * factor * (1 + weapon.CriticalMultiplier) * RatingFactor(him.DamageRating + him.CriticalDamageRating) * ResistFactor(it.Body.DamageResist + it.Body.CritDamageResist);
        var elements = ElementsOf(weapon.DamageType, attackType, power);
        var hits = new List<double>();
        var (landed, top, criticalTop) = (0.0, 0, 0);
        foreach (var element in elements)
        {
            var resist = Math.Max(0, it.Resist(element.Key) * (weapon.Cuts.TryGetValue(element.Bit, out var cut) ? cut : 1));
            foreach (var side in Front)
            {
                foreach (var part in it.Body.Struck(height, side))
                {
                    var share = chance * part.Share / (Front.Length * elements.Count);
                    var armour = part.BaseArmour * it.Body.Versus(element.Key);
                    var through = resist * ArmorReport.FactorOf(armour > 0 ? armour * weapon.ArmourLeft : armour);
                    landed += share;
                    top = Math.Max(top, Spread(hits, plain * through, weapon.Variance, share * (1 - critical)));
                    criticalTop = Math.Max(criticalTop, critical > 0 ? Spread(hits, hard * through, 0, share * critical) : 0);
                }
            }
        }

        Put(hits, 0, 1 - landed);
        return new SwingBlow(elements[0].Key, landed, landed > 0 ? hits.Select((p, size) => p * size).Sum() / landed : 0, top, criticalTop, hits);
    }

    /// <summary>
    /// His mean kill from its full health, one swing after another, counted as tools/fight-sim counts it. What it regains between his strikes is counted at its mean: that many more swings are its cost. Null when he takes no
    /// more than it regains.
    /// </summary>
    public static SwingKill? Kill(SwingTarget it, SwingBlow blow, SwingClock clock)
    {
        ArgumentNullException.ThrowIfNull(it);
        ArgumentNullException.ThrowIfNull(blow);
        ArgumentNullException.ThrowIfNull(clock);
        var strikes = clock.Strikes.Count;
        var (taken, regained) = (blow.Expected * strikes, it.HealthPerSecond * clock.Seconds);
        if (taken <= regained)
        {
            return null;
        }

        var (miss, hits) = (blow.Hits[0], blow.Hits.Select((chance, size) => (Size: size, Chance: chance)).Where(h => h.Size > 0 && h.Chance > 0).ToArray());

        // after[i][h]: the mean swings still to start, and seconds still to pass, from strike i of a swing on, with h of health left
        var reach = Math.Min(it.Health, Settled * hits[^1].Size);
        var after = Enumerable.Range(0, strikes).Select(_ => new (double Swings, double Seconds)[reach + 1]).ToArray();
        var known = new (double Swings, double Seconds)[strikes];
        for (var health = 1; health <= reach; health++)
        {
            for (var i = 0; i < strikes; i++)
            {
                var last = i == strikes - 1;
                var next = after[last ? 0 : i + 1];
                var (gap, swing) = last ? (clock.Seconds - clock.Strikes[i] + clock.Strikes[0], 1.0) : (clock.Strikes[i + 1] - clock.Strikes[i], 0.0);
                var (goesOn, swings, seconds) = (miss, 0.0, 0.0);
                foreach (var (size, chance) in hits)
                {
                    if (size >= health)
                    {
                        break;
                    }

                    goesOn += chance;
                    swings += chance * next[health - size].Swings;
                    seconds += chance * next[health - size].Seconds;
                }

                known[i] = (swings + (goesOn * swing), seconds + (goesOn * gap));
            }

            // a miss leaves the health as it is, so the strikes of a swing stand in each other's answers: once round, then the rest of the round's series
            for (var i = 0; i < strikes; i++)
            {
                var (sum, weight) = ((Swings: 0.0, Seconds: 0.0), 1.0);
                for (var n = 0; n < strikes; n++, weight *= miss)
                {
                    var term = known[(i + n) % strikes];
                    sum = (sum.Swings + (weight * term.Swings), sum.Seconds + (weight * term.Seconds));
                }

                after[i][health] = (sum.Swings / (1 - weight), sum.Seconds / (1 - weight));
            }
        }

        var more = (it.Health - reach) / taken;
        var (swingsLeft, secondsLeft) = (after[0][reach].Swings + more, after[0][reach].Seconds + (more * clock.Seconds));
        var slower = 1 / (1 - (regained / taken));
        return new SwingKill(1 + (swingsLeft * slower), clock.Strikes[0] + (secondsLeft * slower));
    }

    /// <summary>
    /// The kill's sums are worked out hit by hit to this many of the largest hit's health, and from there on they grow by the mean. Against the whole sums that is within 0.01 % for his four sheets of
    /// <c>SwingSimulatorTests</c> on the twelve creatures there.
    /// </summary>
    private const int Settled = 5;

    /// <summary>The damage types a strike of <paramref name="attackType"/> may be of (<c>Player_Combat.GetDamageType</c>): ACE rolls evenly between several.</summary>
    private static IReadOnlyList<(string Key, uint Bit)> ElementsOf(uint damageType, uint attackType, float power)
    {
        var bits = damageType;
        if (damageType == SlashAndPierce)
        {
            bits = IsThrust(attackType) ? Pierce : Slash;
        }
        else if (System.Numerics.BitOperations.PopCount(damageType) > 1)
        {
            var some = power < MediumPower ? damageType & Physical : damageType & ~Physical;
            bits = some == 0 ? damageType : some;
        }

        var found = ArmourSheet.DamageTypes.Where(t => (bits & t.Bit) != 0).ToList();
        return found.Count > 0 ? found : throw new ArgumentException($"TODO(swing-damage-type): no element for DamageType 0x{damageType:X}", nameof(damageType));
    }

    /// <summary>Adds a roll spread evenly from <paramref name="top"/> less its <paramref name="variance"/> up to it, each value rounded to a whole hit, and gives the largest.</summary>
    private static int Spread(List<double> hits, double top, double variance, double chance)
    {
        var least = top * (1 - variance);
        var (from, to) = ((int)Math.Round(least), (int)Math.Round(top));
        for (var size = from; size <= to; size++)
        {
            Put(hits, size, from == to ? chance : chance * (Math.Min(top, size + 0.5) - Math.Max(least, size - 0.5)) / (top - least));
        }

        return to;
    }

    private static void Put(List<double> hits, int size, double chance)
    {
        while (hits.Count <= size)
        {
            hits.Add(0);
        }

        hits[size] += chance;
    }
}
