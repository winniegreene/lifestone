using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Motion;

namespace Lifestone.Client.Session.Vitals;

/// <summary>
/// M6 14 the derived incoming (live ladder57 2026-11-17 10:42:05 UTC: five Nubilous Golems derived at 4.3 a second each, every strike and spell counted as landing): her three defences as ACE's rolls read them, the creature's skill against
/// each (<see cref="Creatures.Bestiary.SkillChance"/>): Melee Defense against a melee strike, Missile Defense against a missile (<c>DamageEvent.GetEvadeChance</c>, DamageEvent.cs:386-397 @95ef426d), Magic Defense against a spell
/// (<c>TryResistSpell</c>, WorldObject_Magic.cs:119-168). Each is her <c>CreatureSkill.Current</c> from the read model (<see cref="SkillRules.TryCurrent"/>: her attributes, ranks and skill enchantments), usable untrained as the SkillTable's
/// min level 1 makes them; null when not read (every strike or spell then lands: the safe side).
/// <para>Not counted, a named TODO (<see cref="ModsTodo"/>): ACE's effective defence also multiplies her weapon's defence modifier, her burden's and her stance's, and adds defence imbues (<c>GetEffectiveDefenseSkill</c>,
/// Creature_Combat.cs:481-500; <c>GetEffectiveMagicDefense</c>, Creature_Magic.cs:172). A role that swings has its weapon's modifier and its burden's counted (<see cref="Of(GameState)"/>).</para>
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

    /// <summary>The named TODO of a load that is not counted because the server has not said it.</summary>
    public const string LoadTodo = "TODO(defence-load-unread): the server has not sent his burden or his Strength: his Melee and Missile Defense are read as if he carried no more than he can";

    /// <summary>
    /// The three of who plays in <paramref name="state"/>. For a role that swings: Melee Defense with what the weapon in hand makes of it in a fight (<see cref="SwingDefence.WeaponFactor"/>), it and Missile Defense with what his load leaves of
    /// them (<see cref="LoadFactor"/>), and neither while he has no stamina (<c>Creature.GetEffectiveDefenseSkill</c>).
    /// </summary>
    public static DefenceRead Of(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Swings(state) ? Effective(state, SwingDefence.WeaponFactor(state)) : Of(state.Self.Qualities);
    }

    /// <summary>The three of one who stands in peace mode (<see cref="BlowsInPeace"/>): his weapon gives nothing there, and his load and an empty stamina bar take from them as in a fight.</summary>
    public static DefenceRead InPeace(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Effective(state, 1);
    }

    /// <summary>
    /// What the load of one who swings leaves of his Melee and Missile Defense: all of it up to 100 % of what he can carry, and 2 less the load from there to 200 % (<c>Player.GetBurdenMod</c>, Player.cs:1016-1030 @95ef426d).
    /// Null while the server has not sent his burden or his Strength.
    /// </summary>
    public static double? LoadFactor(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Self.Inventory.Burden is { } burden && state.Self.Qualities.TryGetAttributeLevels(MageTemplate.Strength, out _, out _)
            ? EncumbranceSystem.LoadMod((float)EncumbranceSystem.Load(Fighter.LootContext.CapacityOf(state, buffed: true), burden))
            : null;
    }

    private static bool Swings(GameState state) => state.Policy.Role.Attack == RoleAttack.Swing;

    // ACE rounds once, with all the modifiers in
    private static DefenceRead Effective(GameState state, double weapon)
    {
        var q = state.Self.Qualities;
        var read = Of(q);
        if (q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out _) && stamina == 0)
        {
            return read.Spent;
        }

        var load = Swings(state) ? LoadFactor(state) ?? 1 : 1;
        return read with { Melee = read.Melee is { } melee ? Math.Round(melee * weapon * load) : null, Missile = read.Missile is { } missile ? Math.Round(missile * load) : null };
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
