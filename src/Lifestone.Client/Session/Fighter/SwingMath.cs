using System.Collections.Frozen;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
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

    /// <summary>What it holds against a strike, or null for its body alone (<see cref="Armed"/>).</summary>
    public HeldGear? Held { get; private init; }

    /// <summary>True when these figures are all a strike meets: the creature is known, and its build holds nothing else that a strike reads.</summary>
    public bool IsWhole => !IsBare && (Held is not null || Body.Gear == StruckGear.None);

    /// <summary>The same creature holding the most its build may: the least a swing does to one of its kind. This one where the table does not tell what it may hold, or it holds nothing.</summary>
    public SwingTarget Armed() => Held is null && Body.Held is { } held ? this with { Held = held, MeleeDefence = (uint)Math.Round((MeleeDefence + held.DefenceAdd) * held.DefenceTimes) } : this;

    /// <summary>A creature of which nothing is known: no armour, no resistance. A swing at it says what he does to bare skin and nothing of the creature.</summary>
    public static SwingTarget Bare(string name) => new(name, 0, BareBody, _ => 1, 0, 0);

    /// <summary>The creature of class <paramref name="wcid"/> as the bestiary holds it, with no enchantment on it, or <see cref="Bare"/> for 0. What it does not hold goes to <paramref name="unknown"/>; without all a swing reads it is <see cref="Bare"/>.</summary>
    public static SwingTarget Of(uint wcid, SkillTableData? skills, ICollection<string> unknown)
    {
        ArgumentNullException.ThrowIfNull(unknown);
        if (wcid == 0)
        {
            return Bare("no creature");
        }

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

/// <summary>His stamina in a fight.</summary>
/// <param name="Now">What he has.</param>
/// <param name="Most">The most he can have.</param>
/// <param name="PerBeat">What a heartbeat of his gives back (<see cref="SwingMath.StaminaPerBeat"/>).</param>
public sealed record SwingStamina(int Now, int Most, double PerBeat);

/// <summary>His mean kill with one swing, with nothing attacking him.</summary>
/// <param name="Swings">The swings, the killing one counted.</param>
/// <param name="Seconds">From the first swing's start to the strike that kills it.</param>
public sealed record SwingKill(double Swings, double Seconds)
{
    /// <summary>The stamina his swings take.</summary>
    public double Stamina { get; init; }

    /// <summary>The chance that he is out of stamina before it falls.</summary>
    public double Tires { get; init; }

    /// <summary>The swings he is spared because it regains nothing while it has all its health.</summary>
    internal double Spared { get; init; }
}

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
    public static double ArmourRending(uint skill) => ArmourRending(skill, missile: false);

    /// <summary><see cref="ArmourRending(uint)"/> for a missile weapon too, whose figures are its own.</summary>
    internal static double ArmourRending(double skill, bool missile) => 1 - (Math.Max(0, Imbuing(skill, missile) - (missile ? 144.0 : 160.0)) / (missile ? 360.0 : 400.0));

    /// <summary>What one imbued with the rending of an element multiplies the resistance to it by (<c>GetRendingMod</c>).</summary>
    public static double Rending(uint skill) => Rending(skill, missile: false);

    /// <summary><see cref="Rending(uint)"/> for a missile weapon too, whose figures are its own.</summary>
    internal static double Rending(double skill, bool missile) => Math.Clamp(Imbuing(skill, missile) / (missile ? 144.0 : 160.0), 1, 2.5);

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

    /// <summary>The skill a weapon's imbue reads: 400 at most, 360 for a missile weapon (<c>GetBaseSkillImbued</c>).</summary>
    private static double Imbuing(double skill, bool missile = false) => Math.Min(skill, missile ? 360.0 : 400.0);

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
            var shield = weapon.ArmourLeft > 0 && it.Held is { } held ? ArmorReport.FactorOf(held.Shield[element.Key]) : 1; // a weapon that ignores all armour passes a shield too (Creature.GetShieldMod)
            var resist = shield * Math.Max(0, it.Resist(element.Key) * (weapon.Cuts.TryGetValue(element.Bit, out var cut) ? cut : 1));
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

    /// <summary>His heartbeat in seconds and his StaminaRate: the player's weenie (SELECT weenie_properties_float object_Id 1, types 1 and 4).</summary>
    private const double HeartbeatSeconds = 5, StaminaRate = 3;

    /// <summary>What a heartbeat gives back of his stamina while he fights (<c>Creature.VitalHeartBeat</c>): half his rate in a combat stance (<c>GetStanceMod</c>), times what Rejuvenation makes of it.</summary>
    public static double StaminaPerBeat(double rejuvenation) => StaminaRate * 0.5 * rejuvenation;

    /// <summary>What his swings take of his stamina a second over what comes back; under 0 he gains. An attack on him takes one more (<c>Player.TakeDamage</c>), and one he evades too unless his Endurance spares it (<c>OnEvade</c>).</summary>
    public static double Drain(int stamina, SwingClock clock, SwingStamina his)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(his);
        return (stamina / clock.Seconds) - (his.PerBeat / HeartbeatSeconds);
    }

    /// <summary>
    /// His mean kill with the stamina he has, as tools/fight-sim plays it. Out of stamina ACE reads his power as 0 when a swing starts and again when it strikes, and the bar does not refill (<c>Player_Melee.PowerLevel</c>); a
    /// heartbeat then pays for a swing or two. So a kill is swings with stamina until it is gone, then the mean of what he strikes after that. Who still stands when it is gone is worked out by the normal law of a sum of many
    /// hits. Null when he takes no more than it regains.
    /// </summary>
    /// <param name="him">Him.</param>
    /// <param name="it">The creature.</param>
    /// <param name="swing">The swing he sends.</param>
    /// <param name="spent">What ACE makes of it without stamina: the same height at a power of 0. Null when there is none.</param>
    /// <param name="his">His stamina; null for stamina to spare.</param>
    public static SwingKill? Kill(SwingSheet him, SwingTarget it, SwingOption swing, SwingOption? spent, SwingStamina? his)
    {
        ArgumentNullException.ThrowIfNull(him);
        ArgumentNullException.ThrowIfNull(it);
        ArgumentNullException.ThrowIfNull(swing);
        if (Rested(it, swing.Blow, swing.Clock) is not { } fresh)
        {
            return null;
        }

        fresh = fresh with { Stamina = swing.Stamina * fresh.Swings };
        if (his is null || spent is null)
        {
            return fresh;
        }

        if (swing.Power <= 0)
        {
            return fresh with { Stamina = Math.Min(fresh.Stamina, his.Now + (his.PerBeat * fresh.Seconds / HeartbeatSeconds)), Tires = his.Now == 0 ? 1 : 0 };
        }

        var strikes = swing.Clock.Strikes.Count;
        var net = swing.Damage - (it.HealthPerSecond * swing.Clock.Seconds);
        var variance = strikes * (swing.Blow.Hits.Select((chance, size) => chance * size * size).Sum() - (swing.Blow.Expected * swing.Blow.Expected));
        var spread = Math.Max(1e-9, Math.Sqrt(variance * fresh.Swings) / net);
        if (Tiring(swing, spent, his, fresh.Swings + (4 * spread)) is not { } worn)
        {
            return fresh;
        }

        var z = (worn.Swings - fresh.Swings) / spread;
        var (tires, left) = (RatingMath.UpperTail(z + (0.5 / spread)), (spread * Math.Exp(-0.5 * z * z) / Math.Sqrt(2 * Math.PI)) + ((fresh.Swings - worn.Swings) * RatingMath.UpperTail(z)));
        if (tires < Never)
        {
            return fresh;
        }

        // what a strike does by his stamina when its swing starts and when it lands
        var type = (Swing: swing.Motion.AttackType, Spent: spent.Motion.AttackType);
        var after = Mixed([(swing.Blow, worn.Shares[0]), (Blow(him, it, type.Swing, swing.Height, 0), worn.Shares[1]), (Blow(him, it, type.Spent, swing.Height, swing.Power), worn.Shares[2]), (spent.Blow, worn.Shares[3])]);
        if (Rested(it, after, new SwingClock([worn.StrikeSeconds], worn.StrikeSeconds)) is not { } tired)
        {
            return null;
        }

        // left: the swings with stamina still to make when it is gone. They are so much health, and that is so many weak strikes. What a last hit wastes and what the creature does not regain differ between the two; the
        // second counts for the swings with stamina only as far as those have hit it at all
        var netAfter = after.Expected - (it.HealthPerSecond * worn.StrikeSeconds);
        var wasted = (tired.Swings * netAfter) - (fresh.Swings * net);
        var hit = 1 - Math.Pow(swing.Blow.Hits[0], worn.Swings * strikes);
        wasted += hit * ((tired.Spared * netAfter) - (fresh.Spared * net));
        var more = ((left * net) + (wasted * tires)) / netAfter;
        return new SwingKill(
            fresh.Swings - left + (more * worn.SwingsAStrike),
            fresh.Seconds + (more * worn.StrikeSeconds) - (left * swing.Clock.Seconds) + (tires * (swing.Clock.Seconds - worn.StrikeSeconds)))
        {
            Stamina = (swing.Stamina * (fresh.Swings - left)) + (his.PerBeat * more * worn.StrikeSeconds / HeartbeatSeconds),
            Tires = tires,
        };
    }

    /// <summary>His mean kill with stamina to spare, the swings he is spared taken off.</summary>
    private static SwingKill? Rested(SwingTarget it, SwingBlow blow, SwingClock clock) =>
        Kill(it, blow, clock) is { } kill ? kill with { Swings = kill.Swings - kill.Spared, Seconds = kill.Seconds - (kill.Spared * clock.Seconds) } : null;

    /// <summary>A chance no one of the simulator's 4,000 fights of a kill would show.</summary>
    private const double Never = 1 / 4000.0;

    /// <summary>His heartbeat may fall anywhere when he starts: the fights are walked at this many moments of it, each for this many heartbeats after his stamina is gone.</summary>
    private const int Moments = 5, BeatsAfter = 40;

    /// <summary>What his stamina makes of one swing after another.</summary>
    /// <param name="Swings">The mean swings until it is gone.</param>
    /// <param name="Shares">Of the strikes after that, the share with stamina at both the swing's start and the strike, at the start alone, at the strike alone, and at neither.</param>
    /// <param name="StrikeSeconds">The seconds from one of those strikes to the next.</param>
    /// <param name="SwingsAStrike">The swings one of them is.</param>
    private sealed record Worn(double Swings, double[] Shares, double StrikeSeconds, double SwingsAStrike);

    /// <summary>Walks his swings by the clock with nothing attacking him; null when he still has stamina after <paramref name="most"/> of them.</summary>
    private static Worn? Tiring(SwingOption swing, SwingOption spent, SwingStamina his, double most)
    {
        var (before, shares, seconds, swings) = (0, new double[4], 0.0, 0);
        for (var moment = 0; moment < Moments; moment++)
        {
            var (now, beat, part, has, until) = (0.0, HeartbeatSeconds * (moment + 0.5) / Moments, 0.0, his.Now, double.PositiveInfinity);
            void To(double at)
            {
                for (; beat <= at; beat += HeartbeatSeconds)
                {
                    part += has < his.Most ? his.PerBeat : 0; // whole points, the rest kept for the next one
                    (has, part) = (Math.Min(his.Most, has + (int)part), part - (int)part);
                }

                now = at;
            }

            for (var n = 0; now < until; n++)
            {
                var (start, tired) = (now, has == 0);
                var one = tired ? spent : swing;
                has = Math.Max(0, has - one.Stamina);
                if (double.IsPositiveInfinity(until))
                {
                    if (!(n <= most)) // so no figure that is not a number walks on for ever
                    {
                        return null;
                    }

                    if (has == 0)
                    {
                        (before, until) = (before + n, now + (BeatsAfter * HeartbeatSeconds));
                    }
                }

                var gone = !double.IsPositiveInfinity(until);
                foreach (var strike in one.Clock.Strikes)
                {
                    To(start + strike);
                    shares[(tired ? 2 : 0) + (has == 0 ? 1 : 0)] += gone ? 1 : 0;
                }

                To(start + one.Clock.Seconds - OnPass(one.Power));
                To(now + (has == 0 ? 0 : OnPass(swing.Power)));
                (seconds, swings) = gone ? (seconds + now - start, swings + 1) : (seconds, swings);
            }
        }

        var struck = shares.Sum();
        return new Worn(before / (double)Moments, [.. shares.Select(s => s / struck)], seconds / struck, swings / struck);
    }

    /// <summary>The strike that is each of <paramref name="blows"/> at its share.</summary>
    private static SwingBlow Mixed(IReadOnlyList<(SwingBlow Blow, double Share)> blows)
    {
        var hits = new double[blows.Max(b => b.Blow.Hits.Count)];
        foreach (var (blow, share) in blows)
        {
            for (var size = 0; size < blow.Hits.Count; size++)
            {
                hits[size] += share * blow.Hits[size];
            }
        }

        var (lands, expected) = (blows.Sum(b => b.Share * b.Blow.Lands), blows.Sum(b => b.Share * b.Blow.Expected));
        return new SwingBlow(blows[^1].Blow.Element, lands, lands > 0 ? expected / lands : 0, blows.Max(b => b.Blow.Top), blows.Max(b => b.Blow.CriticalTop), hits);
    }

    /// <summary>
    /// His mean kill from its full health with stamina to spare, one swing after another, counted as tools/fight-sim counts it. What it regains between his strikes is counted at its mean, as if it always missed some health: that
    /// many more swings are its cost, less <see cref="SwingKill.Spared"/>. Null when he takes no more than it regains.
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
        var spared = Unregained(blow, regained / strikes, (1 + swingsLeft) * taken) / (taken - regained);
        return new SwingKill(1 + (swingsLeft * slower), clock.Strikes[0] + (secondsLeft * slower)) { Spared = spared };
    }

    /// <summary>
    /// The health it does not regain because none is missing: after a strike that takes nothing before his first hit, and each time it is back at full health later. <paramref name="regained"/> is what it regains from one
    /// strike to the next, <paramref name="all"/> the health a kill takes, the waste of its last hit in. The chance that it makes up a loss x of that before he kills it is (exp(-root x) - exp(-root all)) / (1 - exp(-root all)),
    /// where root solves Lundberg's equation for the ruin of an insurer.
    /// </summary>
    private static double Unregained(SwingBlow blow, double regained, double all)
    {
        var miss = blow.Hits[0];
        if (regained <= 0 || miss <= 0)
        {
            return 0;
        }

        // from above the root Newton's steps on this convex function only come down to it; 50 are far more than they need
        var (root, step, madeUp) = (-Math.Log(miss) / regained, double.PositiveInfinity, 0.0);
        for (var i = 0; i < 50 && step > 1e-9 * root; i++, root -= step)
        {
            var (sum, slope) = (0.0, 0.0);
            for (var size = 0; size < blow.Hits.Count; size++)
            {
                var part = blow.Hits[size] * Math.Exp(-root * size);
                (sum, slope) = (sum + part, slope + (part * size));
            }

            (step, madeUp) = (((root * regained) + Math.Log(sum)) / (regained - (slope / sum)), sum - miss);
        }

        return regained * (((1 - Math.Exp(-root * all)) / (1 - miss - madeUp)) - 1);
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
