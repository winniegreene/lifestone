using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Vitals;

/// <summary>What stands between a blow and one who swings: the weapon in his hand, his shield and his Endurance, read from the live state. docs/hazzard.md, "How a hunt goes".</summary>
internal static class SwingDefence
{
    /// <summary>A weapon of this ResistMagic takes no aura (<c>WorldObject.IsEnchantable</c>).</summary>
    private const int TakesNoSpell = 9999;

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

        var shown = a.Float(GearScore.WeaponDefenseFloat) ?? 1;
        return a.Int(AppraisalIds.ResistMagic) >= TakesNoSpell ? shown : shown - (a.WielderEnchantments is { } then ? Auras(then) : 0) + Auras(state.Self.Qualities.Enchantments);

        static double Auras(System.Collections.Immutable.ImmutableArray<Lifestone.Net.Messages.EnchantmentDesc> on) =>
            EnchantmentRules.Adds(on, FightLines.FloatKind, GearScore.WeaponDefenseFloat) + EnchantmentRules.Adds(on, FightLines.FloatKind, CasterFold.DefenceKey);
    }

    /// <summary>
    /// What his shield lets through of a blow of one DamageType bit from in front of him (<c>Creature.GetShieldMod</c>): its armour level and protection as a worn piece's, Impenetrability and the bane on it in, and no more of it
    /// than his Shield skill, half of that unless he specialised it. With <paramref name="bare"/> the blow passes the magic on it. 1 with none in hand, and for one not appraised yet.
    /// </summary>
    public static double ShieldFactor(GameState state, uint type, double now, bool bare)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (Held(state, EquipMask.Shield) is not var (guid, a))
        {
            return 1;
        }

        var (impenetrability, bane) = bare ? (0, 0) : LiveFightLine.PieceLines(ArmourBuffLedger.For(state), guid, type, now);
        var piece = new ArmorPiece(string.Empty, 1, ArmourBase.Level(a), GearScore.ModVs(a, type, out _), bare ? 0 : ArmorReport.OwnImpenetrability(a));
        var level = ArmorReport.PartArmourLevel([piece], piece.Coverage, 0, impenetrability, bane);
        return ArmorReport.FactorOf(Math.Min(level, Most(state.Self.Qualities)));
    }

    /// <summary>The most of a shield's level that counts for him.</summary>
    private static double Most(PlayerQualities q)
    {
        var (formula, from) = RoleHands.FormulaOf(FighterTemplate.Shield)!.Value;
        var skill = SkillRules.TryCurrent(q, FighterTemplate.Shield, in formula, from, out var current) ? current : 0;
        return q.TryGetSkill(FighterTemplate.Shield, out var s) && s.AdvancementClass == SkillRules.SpecializedClass ? skill : Math.Round(skill / 2.0);
    }

    /// <summary>The chance that an attack he evades takes no stamina (<c>Player.OnEvade</c>): by his own Endurance, and only when the defence that evades it is trained.</summary>
    public static double Spared(PlayerQualities q, bool missile)
    {
        ArgumentNullException.ThrowIfNull(q);
        var me = new QualitiesSkills(q);
        return me.AdvancementClass(missile ? Creatures.Bestiary.MissileDefenseSkill : FighterTemplate.MeleeDefense) >= SkillRules.TrainedClass && me.Attribute(FighterTemplate.Endurance) is { } e
            ? Math.Clamp((e * e * 0.000005) + (e * 0.00124) - 0.07, 0, 0.75)
            : 0;
    }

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
