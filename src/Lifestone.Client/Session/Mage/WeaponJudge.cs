using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Mage;

/// <summary>What the wielder's own enchantments add to a weapon in the hand (Blood Drinker, Swift Killer).</summary>
/// <param name="Damage">Added to its damage.</param>
/// <param name="Time">Added to its weapon time (negative: faster).</param>
public readonly record struct WeaponAuras(int Damage, int Time)
{
    // ACE's PropertyInt ids: an aura is stored under the weapon's own property or under the aura's (EnchantmentManager.cs GetDamageBonus and GetWeaponSpeedMod, 964-1020 @95ef426d).
    private const uint AuraDamage = 360, AuraTime = 361;

    /// <summary>The auras among the enchantments on a character.</summary>
    /// <param name="on">The enchantments, with what the weapon itself casts in the hand and without what another one there casts (<see cref="WeaponWorth.Wielding"/>).</param>
    public static WeaponAuras Of(ImmutableArray<EnchantmentDesc> on) =>
        new(Sum(on, AppraisalIds.Damage) + Sum(on, AuraDamage), Sum(on, AppraisalIds.WeaponTime) + Sum(on, AuraTime));

    /// <summary>ACE's <c>GetAdditiveMod</c> of an int property (EnchantmentManager.cs 814-823): the strongest of each spell category, summed, no skill enchantment among them.</summary>
    private static int Sum(ImmutableArray<EnchantmentDesc> all, uint key) => all.IsDefaultOrEmpty
        ? 0
        : all.Where(e => e.StatModKey == key && (e.StatModType & EnchantmentRules.Additive) != 0 && (e.StatModType & SkillRules.SkillKind) == 0)
            .GroupBy(e => e.SpellCategory)
            .Sum(g => (int)g.OrderByDescending(e => e.PowerLevel).ThenByDescending(e => e.StartTime).First().StatModValue);
}

/// <summary>
/// How good a one-handed melee weapon is in the hand: its mean hit times the speed ACE swings it at. It reads the item's own damage, variance and time and the wielder's Quickness, and nothing of the creature, the strikes in a
/// swing or the item's spells.
/// </summary>
/// <param name="Damage">The most a hit deals before the attributes and the power bar.</param>
/// <param name="Variance">The share of <paramref name="Damage"/> a hit may fall short by.</param>
/// <param name="Time">The weapon time.</param>
/// <param name="Speed">The swing's animation speed.</param>
public readonly record struct WeaponJudge(int Damage, double Variance, int Time, double Speed)
{
    private const int NotEnchantable = 9999; // WorldObject_Weapon.cs IsEnchantable: a ResistMagic from here on takes no aura

    /// <summary>The mean hit (ACE draws it evenly between the least and the most, DamageEvent.cs 431 @95ef426d) times <see cref="Speed"/>.</summary>
    public double Score => Damage * (1 - (Variance / 2)) * Speed;

    /// <summary>
    /// The weapon as it reads in the hand, or null when its appraisal holds no weapon profile. ACE adds the wielder's auras to the profile of a wielded weapon alone (WeaponProfile.cs GetDamage and GetWeaponSpeed @95ef426d), so
    /// one in a pack gets them here.
    /// </summary>
    /// <param name="appraisal">The weapon's appraisal.</param>
    /// <param name="wielded">True when the appraisal was read with the weapon in the hand.</param>
    /// <param name="auras">The wielder's auras.</param>
    /// <param name="quickness">The wielder's Quickness now.</param>
    public static WeaponJudge? Of(Appraisal appraisal, bool wielded, WeaponAuras auras, int quickness)
    {
        ArgumentNullException.ThrowIfNull(appraisal);
        if (appraisal is not { WeaponDamage: { } damage, WeaponDamageVariance: { } variance, WeaponSpeed: { } time })
        {
            return null;
        }

        if (!wielded && (appraisal.Int(AppraisalIds.ResistMagic) ?? 0) < NotEnchantable)
        {
            (damage, time) = (Math.Max(0, damage + auras.Damage), Math.Max(0, time + auras.Time));
        }

        return new WeaponJudge(damage, variance, time, SpeedOf(quickness, time));
    }

    /// <summary>ACE's <c>Creature.GetAnimSpeed</c> (Creature_Combat.cs 510-522 @95ef426d).</summary>
    /// <param name="quickness">The wielder's Quickness now.</param>
    /// <param name="time">The weapon time.</param>
    public static double SpeedOf(int quickness, int time)
    {
        const double Slowest = 0.5, Fastest = 2.0;
        var divisor = 1.0 - (quickness / 300.0) + (time / 150.0);
        return divisor <= 0 ? Fastest : Math.Clamp(1.0 / divisor, Slowest, Fastest);
    }

    /// <inheritdoc/>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"damage {Damage * (1 - Variance):0.#} to {Damage}, weapon time {Time}, swung at x{Speed:0.00}: {Score:0.0}");
}
