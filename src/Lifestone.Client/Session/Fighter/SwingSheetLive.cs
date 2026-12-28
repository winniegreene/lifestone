using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What another appraisal of the weapon in his hand would add.</summary>
public enum WeaponReading
{
    /// <summary>Nothing: its figures are known, or every appraisal says the same of them.</summary>
    Enough,

    /// <summary>Its own time, which the auras he had at the last one hid.</summary>
    Better,

    /// <summary>All of it: without one there is no swing.</summary>
    Needed,
}

/// <summary>What the live state says of him for a swing.</summary>
/// <param name="Sheet">Him, or null when a figure every swing needs is not known.</param>
/// <param name="Unknown">What the state does not hold, each a named TODO for the log.</param>
public sealed record SwingSheetRead(SwingSheet? Sheet, IReadOnlyList<string> Unknown)
{
    /// <summary>His stamina, or null when his qualities do not hold it.</summary>
    public SwingStamina? Stamina { get; init; }

    /// <summary>Whether to appraise the weapon in his hand.</summary>
    public WeaponReading Reading { get; init; }
}

/// <summary>The weapon in his hand as the live state shows it. It may be kept for another thread: no message changes it.</summary>
/// <param name="Weapon">The weapon, or null when it is not known.</param>
/// <param name="Unknown">What the state does not hold of what he wears and wields, each a named TODO.</param>
/// <param name="Reading">Whether to appraise it.</param>
internal sealed record WeaponRead(HeldWeapon? Weapon, IReadOnlyList<string> Unknown, WeaponReading Reading = WeaponReading.Enough);

/// <summary>What his sheet reads of what he wields and wears, and how much of it the server has shown. It is seen each frame, so it allocates nothing.</summary>
/// <param name="Swings">False for a role that casts its attack: the rest is empty then.</param>
/// <param name="Weapon">The melee weapon he stands with, once its figures are known; else 0.</param>
/// <param name="Shield">His shield, or 0.</param>
/// <param name="Unread">How many of his shield, his armour and his clothing have no appraisal yet.</param>
/// <param name="Swapped">True while a caster swap holds a piece of his (<see cref="HandsAside"/>).</param>
internal readonly record struct HandsSeen(bool Swings, uint Weapon, uint Shield, int Unread, bool Swapped)
{
    /// <summary>What a sheet of him waits for, or null. A sheet taken before it has no swing, or no armour.</summary>
    public string? Waits => !Swings ? null
        : Swapped ? "a swap has his weapon or his shield in the pack"
        : Weapon == 0 ? "he holds no melee weapon the server has shown the figures of"
        : Unread > 0 ? "a piece he wears has not been appraised"
        : null;
}

/// <summary>
/// Him as a swing reads him, from the live state: the one place that reads it. Nothing is filled in: what the state does not hold is named. The formulas are <see cref="SwingMath"/>'s. docs/hazzard.md, "How he fights".
/// </summary>
public static class SwingSheetLive
{
    private const uint SneakAttack = 51, Recklessness = 50;

    /// <summary>PropertyFloat 4, which Rejuvenation multiplies (<c>EnchantmentManager.GetRegenerationMod</c>).</summary>
    private const uint StaminaRate = 4;

    /// <summary>Him in <paramref name="state"/>, by the dats' SkillTable.</summary>
    public static SwingSheetRead Of(GameState state, SkillTableData? skills)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Of(WeaponOf(state), state.Self.Qualities, state.Self.Qualities.Enchantments, SelfEquipJudge.Worn(state), skills);
    }

    /// <summary>Him with <paramref name="held"/> in his hand, wearing <paramref name="worn"/> with <paramref name="on"/> on him: as he is, or in an outfit he might wear.</summary>
    internal static SwingSheetRead Of(WeaponRead held, PlayerQualities q, ImmutableArray<EnchantmentDesc> on, IReadOnlyList<WornPiece> worn, SkillTableData? skills)
    {
        if (held.Weapon is not { } weapon)
        {
            return new(null, held.Unknown) { Reading = held.Reading };
        }

        var me = new QualitiesSkills(q, on);
        if (Skill(q, on, skills, weapon.Skills) is not { } attack || me.CurrentAttribute(weapon.Attribute) is not { } attribute || me.CurrentAttribute(FighterTemplate.Quickness) is not { } quickness || me.Attribute(FighterTemplate.Endurance) is not { } endurance)
        {
            return new(null, [$"TODO(swing-skill-unread): his weapon skill {weapon.Skill} or an attribute is not in his qualities, or the SkillTable is not loaded"]);
        }

        var unknown = new List<string>(held.Unknown);
        foreach (var piece in worn)
        {
            if (piece.Appraisal is not { IsNotFound: false })
            {
                unknown.Add($"TODO(swing-worn-unread): the {piece.Name} he wears has not been appraised: what it adds to his ratings is not counted");
            }
        }

        unknown.AddRange(weapon.NotCounted);
        if (me.AdvancementClass(Recklessness) >= SkillRules.TrainedClass || me.AdvancementClass(SneakAttack) >= SkillRules.TrainedClass)
        {
            unknown.Add(RecklessTodo);
        }

        SwingStamina? stamina = null;
        if (q.TryGetVitalLevelsOver(FighterTemplate.MaxStamina, on, out var has, out var most))
        {
            stamina = new SwingStamina((int)has, (int)most, StaminaPerBeat(on));
        }
        else
        {
            unknown.Add("TODO(swing-stamina-unread): his stamina is not in his qualities: his swings and his kill are worked out as if he had enough");
        }

        var ratings = SwingRatings.Of(id => q.TryGetInt(id, out var value) ? value : 0, on, id => worn.Sum(piece => piece.Appraisal is { IsNotFound: false } a ? a.Int(id) ?? 0 : 0));
        return new(weapon.Sheet(attack, (uint)attribute, (uint)quickness, (uint)endurance, on, ratings), unknown) { Stamina = stamina, Reading = held.Reading };
    }

    /// <summary>
    /// His attack skill (<see cref="SwingSheet.Attack"/>) with <paramref name="on"/> on him and the weapon he fights with, which a swap may have put away; null while the server has not shown the weapon, and for one of a skill
    /// other than his own.
    /// </summary>
    internal static uint? AttackOf(GameState state, ImmutableArray<EnchantmentDesc> on)
    {
        ArgumentNullException.ThrowIfNull(state);
        var guid = HandsAside.WeaponOf(state);
        if (guid == 0 || !state.Objects.TryGet(guid, out var item) || !state.Appraisals.TryGet(guid, out var a) || Read(item.Name, a, CombatStances.SwordCombat, 0, on).Weapon is not { } weapon)
        {
            return null;
        }

        var me = new QualitiesSkills(state.Self.Qualities, on);
        return weapon.Skills.Max(me.Current) is { } skill ? SwingMath.AttackSkill((uint)Math.Max(0, skill), weapon.OffenceFactor(SwingAuras.Of(on))) : null;
    }

    internal const string RecklessTodo = "TODO(swing-reckless): he has trained Recklessness or Sneak Attack: what they add to a hit is not counted";

    /// <summary>What a heartbeat of a fight gives back of his stamina with <paramref name="on"/> on him (<see cref="SwingMath.StaminaPerBeat"/>).</summary>
    internal static double StaminaPerBeat(ImmutableArray<EnchantmentDesc> on) => SwingMath.StaminaPerBeat(Vitals.FightLines.ResistanceMod(on, StaminaRate));

    /// <summary>What is known of what he wields and wears now.</summary>
    internal static HandsSeen SeenOf(GameState state)
    {
        const EquipMask Weapons = EquipMask.MeleeWeapon | EquipMask.TwoHanded, Covers = EquipMask.Shield | (EquipMask)0x7FFF; // every place of clothing and armour, HeadWear to LowerLegArmor
        ArgumentNullException.ThrowIfNull(state);
        if (state.Policy.Role is not { Attack: RoleAttack.Swing })
        {
            return default;
        }

        var (weapon, shield, unread) = (0u, 0u, 0);
        var equipped = state.Self.Inventory.Equipped;
        for (var i = 0; i < equipped.Count; i++)
        {
            var (guid, at) = (equipped[i].Guid, (EquipMask)equipped[i].Location);
            var shown = state.Appraisals.TryGet(guid, out var a);
            weapon = (at & Weapons) != 0 && shown && a!.Weapon is not null ? guid : weapon;
            shield = (at & EquipMask.Shield) != 0 ? guid : shield;
            unread += (at & Covers) != 0 && !shown ? 1 : 0;
        }

        return new HandsSeen(true, weapon, shield, unread, HandsAside.Open(state));
    }

    /// <summary>The weapon in his hand now.</summary>
    internal static WeaponRead WeaponOf(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var (stance, burden) = (CombatStances.Of(state), 0);
        WorldObject? main = null;
        foreach (var held in state.Self.Inventory.Equipped)
        {
            if ((held.Location & (uint)(EquipMask.MeleeWeapon | EquipMask.TwoHanded | EquipMask.Shield)) == 0)
            {
                continue;
            }

            if (!state.Objects.TryGet(held.Guid, out var item))
            {
                return new(null, ["TODO(swing-hands-unread): the server has not described what is in his hands: his swing is not known"]);
            }

            burden += item.Weenie.Burden ?? 0; // ACE sends none for a burden of 0
            main = (held.Location & (uint)EquipMask.Shield) == 0 ? item : main;
        }

        if (main is null || stance is not (CombatStances.SwordCombat or CombatStances.SwordShieldCombat or CombatStances.TwoHandedSwordCombat))
        {
            return new(null, [$"TODO(swing-hands): he stands in {CombatStances.Name(stance)}, not with one melee weapon in his hands: his swing is not known"]);
        }

        if (!state.Appraisals.TryGet(main.Guid, out var a))
        {
            return Unread(main.Name);
        }

        var read = Read(main.Name, a, stance, burden, state.Self.Qualities.Enchantments);
        var unseen = state.Self.Inventory.Equipped.Where(e => !state.Objects.TryGet(e.Guid, out _))
            .Select(e => $"TODO(swing-worn-undescribed): the server has not described what he wears at {(EquipMask)e.Location}: what it adds to his ratings is not counted");
        return read.Weapon is null ? read : read with { Unknown = [.. read.Unknown, .. unseen] };
    }

    private static WeaponRead Unread(string name) => new(null, [$"TODO(swing-weapon-unread): the {name} has not been appraised: its damage, speed and offence are not known"], WeaponReading.Needed);

    /// <summary>
    /// A weapon by its appraisal <paramref name="a"/>, in his hand or out of it, as it is with the enchantments <paramref name="on"/> on him. <paramref name="burden"/> is what his hands weigh with it: the shield's too.
    /// </summary>
    internal static WeaponRead Read(string name, Appraisal a, uint stance, int burden, ImmutableArray<EnchantmentDesc> on)
    {
        if (a.Weapon is not { } w)
        {
            return Unread(name);
        }

        // a weapon that takes no enchantment takes none of his auras but the one on its speed (WorldObject_Weapon.IsEnchantable, GetWeaponSpeed)
        var enchantable = a.Int(AppraisalIds.ResistMagic) is not >= HeldWeapon.TakesNoSpell;
        SwingAuras In(Appraisal answer) => enchantable && answer.WielderEnchantments is { } then ? SwingAuras.Of(then) : default; // none in the figures of a weapon he did not hold
        var (shown, now) = (In(a), SwingAuras.Of(on));
        var (unknown, reading) = (new List<string>(), WeaponReading.Enough);
        var own = (int)w.WeaponTime - shown.Time;
        if (w.WeaponTime == 0)
        {
            if (a.Timed is { Weapon: { } earlier } timed && (int)earlier.WeaponTime - In(timed).Time is var told && told <= own)
            {
                own = told;
            }
            else if (shown.Time < 0 && own + now.Time > 0)
            {
                // it is anything from 0 to what the aura took: the most is taken, his slowest swing
                reading = WeaponReading.Better;
                unknown.Add($"TODO(swing-weapon-time): the {name} was shown with a time of 0 under an aura that hid its own: {own}, the most it may be, is taken until it is appraised under the auras he has now");
            }
            else if (shown.Time >= 0 && HeldWeapon.DefaultTime + now.Time > 0)
            {
                own = HeldWeapon.DefaultTime;
                unknown.Add($"TODO(swing-weapon-no-time): the {name} shows a time of 0 with no aura on it, as ACE shows a weapon that states 0 and one that states none: it is taken to state none, his slower swing");
            }
        }

        if (a.DataId(HeldWeapon.ProcSpellDid) is not null)
        {
            unknown.Add(HeldWeapon.CastsOnStrike(name));
        }

        var notCounted = new List<string>();
        if (a.Int(HeldWeapon.SlayerCreatureTypeInt) is { } slays)
        {
            notCounted.Add(HeldWeapon.Slays(name, slays));
        }

        if (a.Float(HeldWeapon.IgnoreArmorFloat) is not null)
        {
            notCounted.Add(HeldWeapon.PassesSomeArmour(name));
        }

        var weapon = new HeldWeapon(name, stance, burden)
        {
            Skill = w.WeaponSkill,
            DamageType = w.DamageType,
            AttackType = unchecked((uint)(a.Int(HeldWeapon.AttackTypeInt) ?? 0)),
            Damage = (int)w.Damage - shown.Damage,
            DamageMod = w.DamageMod,
            Variance = w.DamageVariance,
            Offence = w.WeaponOffense - shown.Offence,
            Defence = Vitals.SwingDefence.OwnFactor(a),
            Time = own,
            Imbued = unchecked((uint)(a.Int(HeldWeapon.ImbuedEffectInt) ?? 0)),
            CriticalFrequency = a.Float(HeldWeapon.CriticalFrequencyFloat),
            CriticalMultiplier = a.Float(HeldWeapon.CriticalMultiplierFloat),
            Cleaves = a.Int(AppraisalIds.ResistanceModifierType) is { } type ? (unchecked((uint)type), 1 + (a.Float(AppraisalIds.ResistanceModifier) ?? 1)) : (0, 1),
            Tough = CasterWar.IsTough(a),
            Enchantable = enchantable,
            NotCounted = [.. notCounted],
        };
        return new(weapon, unknown, reading);
    }

    /// <summary>The best of <paramref name="ids"/>, the skills ACE may swing a weapon with (<c>Player_Combat.GetCurrentWeaponSkill</c>): its value now and its value without enchantments, which the imbues read; null when it cannot be read.</summary>
    private static (uint Current, uint Base)? Skill(PlayerQualities q, ImmutableArray<EnchantmentDesc> on, SkillTableData? skills, IReadOnlyList<uint> ids)
    {
        (uint Current, uint Base)? best = null;
        foreach (var id in ids)
        {
            if (skills is not null && skills.TryGetSkill(id, out var entry) && SkillRules.TryCurrentOver(q, id, entry.Formula, entry.MinLevel, on, out var current)
                && SkillRules.TryBase(q, id, entry.Formula, entry.MinLevel, out var own) && (best is not { } held || current > held.Current))
            {
                best = (current, own);
            }
        }

        return best;
    }
}
