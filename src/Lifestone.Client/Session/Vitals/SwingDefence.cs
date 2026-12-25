using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Vitals;

/// <summary>What stands between a blow and one who swings: the weapon in his hand, his shield and his Endurance. docs/hazzard.md, "How a hunt goes".</summary>
internal static class SwingDefence
{
    /// <summary>
    /// What the weapon in his hand multiplies his Melee Defense by in a fight (<c>WorldObject_Weapon.GetWeaponMeleeDefenseModifier</c>). Its appraisal shows it with the auras he had then (<c>AppraiseInfo</c>), which give way to
    /// the ones he has now. 1 with none in hand, and for one not appraised yet.
    /// </summary>
    public static double WeaponFactor(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (Held(state, EquipMask.MeleeWeapon | EquipMask.TwoHanded) is not { Of: var a })
        {
            return 1;
        }

        var own = OwnFactor(a);
        return a.Int(AppraisalIds.ResistMagic) >= HeldWeapon.TakesNoSpell ? own : own + SwingAuras.DefenceOf(state.Self.Qualities.Enchantments);
    }

    /// <summary>What the weapon appraised as <paramref name="a"/> multiplies it by without his auras: what is shown, less the ones he had then.</summary>
    public static double OwnFactor(Appraisal a)
    {
        ArgumentNullException.ThrowIfNull(a);
        var shown = a.Float(GearScore.WeaponDefenseFloat) ?? 1;
        return a.Int(AppraisalIds.ResistMagic) >= HeldWeapon.TakesNoSpell || a.WielderEnchantments is not { } then ? shown : shown - SwingAuras.DefenceOf(then);
    }

    /// <summary>
    /// The level of the shield in his hand against a blow of one DamageType bit from in front of him (<c>Creature.GetShieldMod</c>): its armour level and protection as a worn piece's, Impenetrability and the bane on it in, and
    /// no more of it than his Shield skill, half of that unless he specialised it. With <paramref name="bare"/> the blow passes the magic on it. 0 with none in hand, and for one not appraised yet.
    /// </summary>
    public static double ShieldLevel(GameState state, uint type, double now, bool bare)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (Held(state, EquipMask.Shield) is not var (guid, a))
        {
            return 0;
        }

        return LevelOf(a, type, bare ? (0, 0) : LiveFightLine.PieceLines(ArmourBuffLedger.For(state), guid, type, now), bare, Most(state.Self.Qualities, state.Self.Qualities.Enchantments));
    }

    /// <summary>The same of the shield appraised as <paramref name="a"/>, with <paramref name="lines"/> cast on it, no more of it than <paramref name="most"/>.</summary>
    public static double LevelOf(Appraisal a, uint type, (double Impenetrability, double Bane) lines, bool bare, double most) =>
        LevelOf(new ArmorPiece(string.Empty, 1, ArmourBase.Level(a), GearScore.ModVs(a, type, out _), bare ? 0 : ArmorReport.OwnImpenetrability(a)), lines, most);

    /// <summary>The same of a shield's own level and protection.</summary>
    public static double LevelOf(ArmorPiece shield, (double Impenetrability, double Bane) lines, double most) =>
        Math.Min(ArmorReport.PartArmourLevel([shield], shield.Coverage, 0, lines.Impenetrability, lines.Bane), most);

    /// <summary>The most of a shield's level that counts for him with <paramref name="on"/> on him.</summary>
    public static double Most(PlayerQualities q, ImmutableArray<EnchantmentDesc> on)
    {
        ArgumentNullException.ThrowIfNull(q);
        var (formula, from) = RoleHands.FormulaOf(FighterTemplate.Shield)!.Value;
        var skill = SkillRules.TryCurrentOver(q, FighterTemplate.Shield, in formula, from, on, out var current) ? current : 0;
        return Most(skill, q.TryGetSkill(FighterTemplate.Shield, out var s) && s.AdvancementClass == SkillRules.SpecializedClass);
    }

    /// <summary>The same by his Shield skill.</summary>
    public static double Most(uint skill, bool specialised) => specialised ? skill : Math.Round(skill / 2.0);

    /// <summary>
    /// The share of a shield's level that meets a blow of a creature of weenie <paramref name="wcid"/> with <paramref name="weapon"/> (<c>GetIgnoreShieldMod</c>, WorldObject_Weapon.cs:804-810, and a phantom weapon's,
    /// <c>Creature.GetShieldMod</c> @95ef426d).
    /// </summary>
    public static double Meets(uint wcid, Creatures.ArmsWeapon? weapon) =>
        weapon is not null && (weapon.Imbued & Creatures.CreatureArms.IgnoreAllArmour) != 0 ? 0 : 1 - Math.Max(Creatures.CreatureArms.RatingsOf(wcid).IgnoresShield, weapon?.IgnoresShield ?? 0);

    /// <summary>The stamina that <paramref name="attacks"/> a second take of him when the share <paramref name="lands"/> of them hits: 1 each, and none for one he evades that his Endurance spares (<see cref="Spared(int, bool)"/>).</summary>
    public static double StaminaTaken(double attacks, double lands, double spared) => attacks * (lands + ((1 - lands) * (1 - spared)));

    /// <summary>The chance that an attack he evades takes no stamina (<c>Player.OnEvade</c>): by his own Endurance, and only when the defence that evades it is trained.</summary>
    public static double Spared(PlayerQualities q, bool missile)
    {
        ArgumentNullException.ThrowIfNull(q);
        var me = new QualitiesSkills(q);
        return Spared(me.Attribute(FighterTemplate.Endurance) ?? 0, me.AdvancementClass(missile ? Creatures.Bestiary.MissileDefenseSkill : FighterTemplate.MeleeDefense) >= SkillRules.TrainedClass);
    }

    /// <summary>The same by his Endurance without enchantments.</summary>
    public static double Spared(int endurance, bool trained) => trained ? Math.Clamp((endurance * endurance * 0.000005) + (endurance * 0.00124) - 0.07, 0, 0.75) : 0;

    private static (uint Guid, Appraisal Of)? Held(GameState state, EquipMask place)
    {
        foreach (var held in state.Self.Inventory.Equipped)
        {
            if ((held.Location & (uint)place) != 0)
            {
                return state.Appraisals.TryGet(held.Guid, out var a) && !a.IsNotFound ? (held.Guid, a) : null;
            }
        }

        return null;
    }
}
