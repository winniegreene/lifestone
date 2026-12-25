using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Vitals;

/// <summary>
/// M6 14 the derived incoming (live ladder57 2026-11-17 10:42:05 UTC: five Nubilous Golems derived at 4.3 a second each, every strike and spell counted as landing): her three defences as ACE's rolls read them, the creature's skill against
/// each (<see cref="Creatures.Bestiary.SkillChance"/>): Melee Defense against a melee strike, Missile Defense against a missile (<c>DamageEvent.GetEvadeChance</c>, DamageEvent.cs:386-397 @95ef426d), Magic Defense against a spell
/// (<c>TryResistSpell</c>, WorldObject_Magic.cs:119-168). Each is her <c>CreatureSkill.Current</c> from the read model (<see cref="SkillRules.TryCurrent"/>: her attributes, ranks and skill enchantments), usable untrained as the SkillTable's
/// min level 1 makes them; null when not read (every strike or spell then lands: the safe side).
/// <para>Not counted, a named TODO (<see cref="ModsTodo"/>): ACE's effective defence also multiplies her weapon's defence modifier, her burden's and her stance's, and adds defence imbues (<c>GetEffectiveDefenseSkill</c>,
/// Creature_Combat.cs:481-500; <c>GetEffectiveMagicDefense</c>, Creature_Magic.cs:172). A role that swings has its weapon's modifier counted (<see cref="Of(GameState)"/>).</para>
/// </summary>
/// <param name="Melee">Her Melee Defense, or null.</param>
/// <param name="Missile">Her Missile Defense, or null.</param>
/// <param name="Magic">Her Magic Defense, or null.</param>
public readonly record struct DefenceRead(double? Melee, double? Missile, double? Magic)
{
    /// <summary>The named TODO of the modifiers not counted.</summary>
    public const string ModsTodo = "TODO(m6-defence-mods): her weapon's, burden's and stance's defence modifiers and her defence imbues are not counted";

    /// <summary>Her three defences now from <paramref name="q"/>.</summary>
    /// <param name="q">Her qualities.</param>
    public static DefenceRead Of(PlayerQualities q)
    {
        ArgumentNullException.ThrowIfNull(q);
        return Over(q, q.Enchantments);
    }

    /// <summary>
    /// The three of who plays in <paramref name="state"/>. For a role that swings: Melee Defense with what the weapon in hand makes of it in a fight (<see cref="SwingDefence.WeaponFactor"/>), and neither that nor Missile Defense
    /// while he has no stamina (<c>Creature.GetEffectiveDefenseSkill</c>).
    /// </summary>
    public static DefenceRead Of(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Policy.Role.Attack != RoleAttack.Swing)
        {
            return Of(state.Self.Qualities);
        }

        var read = InPeace(state);
        return read with { Melee = read.Melee is { } melee ? Math.Round(melee * SwingDefence.WeaponFactor(state)) : null };
    }

    /// <summary>The three of one who stands in peace mode (<see cref="BlowsInPeace"/>): with no stamina neither Melee nor Missile Defense is left there either.</summary>
    public static DefenceRead InPeace(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var q = state.Self.Qualities;
        return q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out _) && stamina == 0 ? Of(q).Spent : Of(q);
    }

    /// <summary>These with no stamina: only Magic Defense is left.</summary>
    public DefenceRead Spent => this with { Melee = 0, Missile = 0 };

    /// <summary>The record's own text would print <see cref="Spent"/>, whose text prints its own, without end.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"Melee Defense {Melee}, Missile Defense {Missile}, Magic Defense {Magic}");

    /// <summary>Her three defences over <paramref name="enchantments"/> in place of her registry (<see cref="SkillRules.TryCurrentOver"/>): an outfit's sheet reads the registry it would leave on her.</summary>
    /// <param name="q">Her qualities.</param>
    /// <param name="enchantments">The enchantments counted.</param>
    public static DefenceRead Over(PlayerQualities q, System.Collections.Immutable.ImmutableArray<Lifestone.Net.Messages.EnchantmentDesc> enchantments)
    {
        ArgumentNullException.ThrowIfNull(q);
        return new DefenceRead(Read(q, MageTemplate.MeleeDefense, enchantments), Read(q, Bestiary.MissileDefenseSkill, enchantments), Read(q, MageTemplate.MagicDefense, enchantments));
    }

    /// <summary>The three in words, for a line.</summary>
    public string Words() => string.Create(CultureInfo.InvariantCulture, $"her Melee Defense {Text(Melee)}, Missile Defense {Text(Missile)}, Magic Defense {Text(Magic)} ({ModsTodo})");

    private static string Text(double? value) => value is { } v ? v.ToString("0", CultureInfo.InvariantCulture) : "not read";

    private static double? Read(PlayerQualities q, uint skill, System.Collections.Immutable.ImmutableArray<Lifestone.Net.Messages.EnchantmentDesc> enchantments)
    {
        var formula = skill == MageTemplate.MagicDefense ? GroundDraft.MagicDefenseFormula : QualitiesSkills.Formula(skill)?.Formula;
        return formula is { } f && q.IsKnown && SkillRules.TryCurrentOver(q, skill, f, SkillRules.UntrainedClass, enchantments, out var value) ? value : null;
    }
}
