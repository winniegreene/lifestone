using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// What a creature kind casts on itself in a fight, as ACE's monster loop picks it (docs/rating.md, "Its damage on her", "Its own magic"): its heals as health a second, and its enchantments on itself with the
/// rate it casts them at. ACE rolls each spell of the book at every attack (<c>Creature.TryRollSpell</c>, Monster_Magic.cs:59-79 @95ef426d) and casts one the dats mark SelfTargeted on itself
/// (<c>CastSpell</c>, 277-286); nothing resists it there. The rates are <see cref="AttackTiming"/>'s. Its mana is not read: it is rated as never running out, the safe side.
/// </summary>
/// <param name="HealPerSecond">The health a second its heals and its transfers to its own health give it, each at its mean and as if it were never at full health.</param>
/// <param name="BuffsPerSecond">How many enchantments of the ones below it casts on itself a second: the first of them stands from the first such cast.</param>
/// <param name="RegenFactor">What its regeneration is multiplied by with its own Regeneration on it; 1 with none.</param>
/// <param name="MagicDefenceAdd">What its own enchantments add to its Magic Defense: the skill's, and a seventh of its Focus's and its Self's (the skill's formula in the dats). 0 as a weapon's strike meets it.</param>
public readonly record struct TargetMagic(double HealPerSecond, double BuffsPerSecond, double RegenFactor, double MagicDefenceAdd)
{
    private readonly double _p0, _p1, _p2, _p3, _p4, _p5, _p6;
    private readonly double _r0, _r1, _r2, _r3, _r4, _r5, _r6, _every;
    private readonly bool _set;

    /// <summary>What its own enchantments add to its Melee Defense: the skill's, and a third of its Quickness's and its Coordination's (the skill's formula in the dats). 0 as a bolt meets it.</summary>
    public double MeleeDefenceAdd { get; init; }

    /// <summary>What its own Armor adds to every part of its body (<c>EnchantmentManager.GetBodyArmorMod</c>, EnchantmentManager.cs:871-874 @95ef426d). 0 as a bolt meets it.</summary>
    public double ArmourAdd { get; init; }

    private TargetMagic(double heal, double buffs, double regen, double defence, ReadOnlySpan<double> protection, ReadOnlySpan<double> rates, double every)
        : this(heal, buffs, regen, defence)
    {
        (_p0, _p1, _p2, _p3, _p4, _p5, _p6, _set) = (protection[0], protection[1], protection[2], protection[3], protection[4], protection[5], protection[6], true);
        (_r0, _r1, _r2, _r3, _r4, _r5, _r6, _every) = (rates[0], rates[1], rates[2], rates[3], rates[4], rates[5], rates[6], every);
    }

    /// <summary>
    /// How many enchantments a bolt of <paramref name="element"/> meets it casts on itself a second: its protection against that element, and the ones every bolt meets (its Regeneration, its Magic
    /// Defense, its Focus and its Self). Its protection against another element is nothing to that bolt. Every strike meets its Armor, its Melee Defense, its Quickness and its Coordination instead of the last three.
    /// </summary>
    public double BuffsPerSecondOn(int element) => !_set ? 0 : _every + element switch { 0 => _r0, 1 => _r1, 2 => _r2, 3 => _r3, 4 => _r4, 5 => _r5, 6 => _r6, _ => 0 };

    /// <summary>What its own protection leaves of a hit of <paramref name="element"/> (<see cref="RatingElements"/>); 1 with none.</summary>
    public double Protection(int element) => !_set ? 1.0 : element switch { 0 => _p0, 1 => _p1, 2 => _p2, 3 => _p3, 4 => _p4, 5 => _p5, 6 => _p6, _ => 1.0 };

    /// <summary>True when it casts an enchantment on itself that her bolts meet, or his strikes.</summary>
    public bool Wards => _set && BuffsPerSecond > 0;

    /// <summary>
    /// The share of a kill by a bolt of <paramref name="element"/> its enchantments on itself stand for. With no fight given: all of it, as if cast in the first second, the safe side. Over a fight of T
    /// seconds, the first one that bolt meets is cast as the first arrival of <see cref="BuffsPerSecondOn"/>: it stands at second t with the chance 1 - exp(-r t), and over the fight for the mean of that.
    /// Every one the bolt meets is read as standing from that first cast.
    /// </summary>
    public double Standing(FightExposure? fight, int element)
    {
        var perSecond = BuffsPerSecondOn(element);
        if (!Wards || !(perSecond > 0))
        {
            return 0;
        }

        if (fight is not { } f || !double.IsFinite(f.Seconds) || f.Seconds <= 0)
        {
            return 1;
        }

        var arrivals = perSecond * f.Seconds;
        return arrivals <= 1e-9 ? 0 : 1 - ((1 - Math.Exp(-arrivals)) / arrivals);
    }

    /// <summary>
    /// The same share of a kill by strikes, which is long enough for the enchantments themselves to make it longer. So it is read over the <paramref name="kill"/> seconds it takes without them, which is exact for one creature. In a pack
    /// it falls at any place among the <paramref name="others"/> seconds of the other kills, and it casts on itself in those too.
    /// </summary>
    public double StandingInKill(double kill, double others, int element)
    {
        static double NotYet(double arrivals) => arrivals <= 1e-9 ? 1 : (1 - Math.Exp(-arrivals)) / arrivals;
        var perSecond = BuffsPerSecondOn(element);
        return Wards && perSecond > 0 ? 1 - (NotYet(perSecond * kill) * NotYet(perSecond * others)) : 0;
    }

    /// <summary>ACE's DamageType.Health (0x80), what a heal's boost names, and PropertyAttribute2nd Health 2, Stamina 4 and Mana 6, a transfer's source and destination.</summary>
    private const int HealthDamage = 0x80, HealthVital = 2, StaminaVital = 4, ManaVital = 6;

    /// <summary>ACE's PropertyFloat HealthRate 3.</summary>
    private const uint HealthRate = 3;

    /// <summary>A skill that an attack is rolled against, and its formula in the dats' SkillTable: two attributes over a divisor.</summary>
    private readonly record struct Defence(uint Skill, uint First, uint Second, double Divisor);

    /// <summary>ACE's Skill MagicDefense 15, of PropertyAttribute Focus 5 and Self 6 over 7 (<see cref="GroundDraft.MagicDefenseOf"/>), and MeleeDefense 6, of Quickness 3 and Coordination 4 over 3.</summary>
    private static readonly Defence OfBolts = new(15, 5, 6, 7.0), OfStrikes = new(6, 3, 4, 3.0);

    /// <summary>
    /// What <paramref name="kind"/> casts on itself, at the rates of <paramref name="times"/>: over every outcome of its arms, each at its chance. With <paramref name="strike"/> it is what a weapon's strike meets of it, else what a
    /// bolt does.
    /// </summary>
    public static TargetMagic Of(CreatureCapabilities kind, CreatureAttackTimes times, bool strike = false)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(times);
        if (kind.Offence.Spells.Count == 0)
        {
            return default;
        }

        Span<double> protection = [1, 1, 1, 1, 1, 1, 1];
        Span<double> rates = [0, 0, 0, 0, 0, 0, 0];
        var (heal, buffs, regen, defence, any, every, armour) = (0.0, 0.0, 1.0, 0.0, false, 0.0, 0.0);
        var armed = times.ArmedOf(kind);
        if (armed.IsDefaultOrEmpty)
        {
            Add(kind, times.Of(kind.Wcid, kind.Identity.Name), 1.0, strike, protection, rates, ref heal, ref buffs, ref regen, ref defence, ref any, ref every, ref armour);
        }
        else
        {
            foreach (var (attack, timing) in armed)
            {
                Add(kind, timing, attack.Chance, strike, protection, rates, ref heal, ref buffs, ref regen, ref defence, ref any, ref every, ref armour);
            }
        }

        return !any && heal <= 0 ? default
            : new TargetMagic(heal, buffs, regen, strike ? 0 : defence, protection, rates, every) { MeleeDefenceAdd = strike ? defence : 0, ArmourAdd = armour };
    }

    private static void Add(CreatureCapabilities kind, AttackTiming timing, double weight, bool strike, Span<double> protection, Span<double> rates, ref double heal, ref double buffs, ref double regen, ref double defence, ref bool any, ref double every, ref double armour)
    {
        if (timing.Spells.IsDefaultOrEmpty || timing.Seconds <= 0)
        {
            return;
        }

        var rolled = strike ? OfStrikes : OfBolts;
        var (first, second, skill) = (0.0, 0.0, 0.0);
        foreach (var s in timing.Spells)
        {
            if (s.Share <= 0 || CreatureArms.SpellFactOf(s.Id) is not { Self: true } fact)
            {
                continue;
            }

            var casts = weight * s.Share / timing.Seconds;
            CreatureSpell? entry = null;
            foreach (var held in kind.Offence.Spells)
            {
                if (held.Id == s.Id)
                {
                    entry = held;
                    break;
                }
            }

            // a heal gives a whole number from its Boost to its Boost plus BoostVariance (WorldObject_Magic.HandleCastSpell_Boost, WorldObject_Magic.cs:485-491 @95ef426d)
            if (entry is { Boost: > 0, DamageType: HealthDamage } boost)
            {
                heal += casts * (boost.Boost + (boost.BoostVariance / 2.0));
            }
            else if (fact is { Destination: HealthVital, Proportion: > 0, TakesFromTarget: false, GivesToCaster: true } && entry is { TransferSource: StaminaVital or ManaVital } transfer)
            {
                // a transfer to its own health: its Proportion of the source vital, to its TransferCap (HandleCastSpell_Transfer, 719-727); the source is read full, the most it gives
                var source = transfer.TransferSource == StaminaVital ? kind.Vitals.MaxStamina : kind.Vitals.MaxMana;
                heal += casts * Math.Min((source ?? 0) * fact.Proportion, fact.TransferCap > 0 ? fact.TransferCap : double.MaxValue);
            }
            else if (fact.Multiplies(HealthRate) && fact.StatModValue > 1)
            {
                (regen, buffs, every, any) = (Math.Max(regen, fact.StatModValue), buffs + casts, every + casts, true);
            }
            else if (fact.Adds(SpellFact.Skill, rolled.Skill) && fact.StatModValue > 0)
            {
                (skill, buffs, every, any) = (Math.Max(skill, fact.StatModValue), buffs + casts, every + casts, true);
            }
            else if (fact.Adds(SpellFact.Attribute, rolled.First) && fact.StatModValue > 0)
            {
                (first, buffs, every, any) = (Math.Max(first, fact.StatModValue), buffs + casts, every + casts, true);
            }
            else if (fact.Adds(SpellFact.Attribute, rolled.Second) && fact.StatModValue > 0)
            {
                (second, buffs, every, any) = (Math.Max(second, fact.StatModValue), buffs + casts, every + casts, true);
            }
            else if (strike && fact.Adds(SpellFact.BodyArmour, 0) && fact.StatModValue > 0)
            {
                (armour, buffs, every, any) = (Math.Max(armour, fact.StatModValue), buffs + casts, every + casts, true);
            }
            else
            {
                for (var e = 0; e < RatingElements.Count; e++)
                {
                    if (fact.StatModValue < 1 && fact.Multiplies(ResistFloat(e)))
                    {
                        (protection[e], rates[e], buffs, any) = (Math.Min(protection[e], fact.StatModValue), rates[e] + casts, buffs + casts, true);
                    }
                }
            }
        }

        defence = Math.Max(defence, skill + ((first + second) / rolled.Divisor));
    }

    /// <summary>ACE's PropertyFloat of the resistance to an element of <see cref="RatingElements"/>: ResistSlash 64, ResistPierce 65, ResistBludgeon 66, ResistFire 67, ResistCold 68, ResistAcid 69, ResistElectric 70.</summary>
    private static uint ResistFloat(int element) => element switch { 0 => 64, 1 => 65, 2 => 66, 3 => 68, 4 => 67, 5 => 69, _ => 70 };
}
