using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// What a character's pieces, his shield and his protections leave of a blow, and what one more buff line takes off it (docs/hazzard.md, "His own buffs"). The pieces are read as <see cref="ArmorReport"/> reads them; the lines that
/// stand on them are the caller's.
/// </summary>
/// <remarks>
/// The server multiplies the three (<c>DamageEvent.DoCalculateDamage</c>, DamageEvent.cs 365 @95ef426d). The shield counts in a combat stance against an attacker in front of him:
/// <c>min((ArmorLevel + Impenetrability) x clamp(protection + bane, -2, 2), cap)</c> (<c>Creature.GetShieldMod</c>, Creature_Combat.cs 643-719).
/// </remarks>
internal sealed class BlowFactor
{
    /// <summary>What stands on <paramref name="piece"/> of the lines that change <paramref name="key"/> (<see cref="ArmourSpellRow.Key"/>): what they add, 0 for none.</summary>
    public delegate double OnPiece(uint piece, uint key);

    /// <summary>The Shield skill, (Strength + Coordination) / 2 (the SkillTable's entry 48).</summary>
    internal static readonly SkillTableFormula ShieldFormula = new(0, 1, 1, 2, MageTemplate.Strength, MageTemplate.Coordination);

    /// <summary>The class from which the formula counts, as the SkillTable's.</summary>
    internal const uint ShieldMinLevel = SkillRules.TrainedClass;

    private const uint ShieldPart = 1; // the shield is no part of the body: its one piece covers a part of its own

    private readonly record struct Piece(uint Guid, ArmorPiece[] ByType);

    private readonly List<Piece> _pieces = [];
    private readonly Piece? _shield;
    private readonly uint[] _types;
    private readonly double[] _factor; // of a blow of each type, as he stands
    private readonly ImmutableArray<EnchantmentDesc> _registry;
    private readonly double _natural;
    private readonly double _cap;
    private readonly OnPiece _now;

    /// <summary>The names of the pieces not examined: a blow is weighed without them.</summary>
    public List<string> Unread { get; } = [];

    /// <param name="state">The read model.</param>
    /// <param name="shield">The shield, on the arm or in the pack, or 0.</param>
    /// <param name="damageTypes">The DamageType bits the creatures deal; 0: not known, and every type counts alike.</param>
    /// <param name="registry">The enchantments that stand on him.</param>
    /// <param name="now">What stands on the pieces.</param>
    public BlowFactor(GameState state, uint shield, uint damageTypes, ImmutableArray<EnchantmentDesc> registry, OnPiece now)
    {
        (_now, _registry) = (now, registry);
        _types = [.. ArmourSheet.DamageTypes.Select(t => t.Bit).Where(bit => damageTypes == 0 || (damageTypes & bit) != 0)];
        var skills = new QualitiesSkills(state.Self.Qualities);
        _natural = HerSheet.NaturalResistance((uint)(skills.Attribute(MageTemplate.Strength) ?? 0), (uint)(skills.Attribute(MageTemplate.Endurance) ?? 0));
        _cap = CapOf(state.Self.Qualities);
        foreach (var worn in SelfEquipJudge.Worn(state))
        {
            if (worn.Guid == shield || !ArmorReport.CoversLayer(worn))
            {
                continue;
            }

            if (Examined(worn.Appraisal))
            {
                _pieces.Add(new Piece(worn.Guid, [.. _types.Select(type => ArmorReport.ReadLayers([worn], type, out _)[0])]));
            }
            else
            {
                Unread.Add(worn.Name);
            }
        }

        if (shield != 0 && state.Objects.TryGet(shield, out var item))
        {
            if (state.Appraisals.TryGet(shield, out var a) && Examined(a))
            {
                _shield = new Piece(shield, [.. _types.Select(type => new ArmorPiece(item.Name, ShieldPart, ArmourBase.Level(a), GearScore.ModVs(a, type, out _), 0))]);
            }
            else
            {
                Unread.Add(item.Name);
            }
        }

        _factor = [.. Enumerable.Range(0, _types.Length).Select(type => Factor(type, registry, 0, 0, onShield: false))];
    }

    /// <summary>
    /// What an armour line's spell takes off a blow on every piece he wears, or on the shield alone: a share of the damage, the mean over the damage types. Null when it is no armour line or none of the pieces it lands on has been
    /// examined.
    /// </summary>
    public double? OnPieces(uint spell, bool onShield) =>
        ArmourSpellRows.ById.TryGetValue(spell, out var row) && (onShield ? _shield is not null : _pieces.Count > 0) ? Taken(type => Factor(type, _registry, row.Key, row.Value, onShield)) : null;

    /// <summary>What the enchantment <paramref name="row"/> on himself takes off a blow, as <see cref="OnPieces"/> counts it. Null when it changes neither his body armour nor a resistance.</summary>
    public double? OnHim(EnchantmentDesc row)
    {
        if ((row.StatModType & FightLines.BodyArmourKind) == 0 && !((row.StatModType & FightLines.FloatKind) != 0 && ArmourSheet.DamageTypes.Any(t => FightLines.ResistanceKey(t.Bit) == row.StatModKey)))
        {
            return null;
        }

        var with = _registry.Add(row);
        return Taken(type => Factor(type, with, 0, 0, onShield: false));
    }

    /// <summary>True when what it protects against is known: the server sends the armour profile with every examination that succeeds (<c>AppraiseInfo.BuildArmor</c>, AppraiseInfo.cs 554-566 @95ef426d).</summary>
    private static bool Examined(Appraisal? a)
    {
        if (a is not { IsNotFound: false })
        {
            return false;
        }

        _ = GearScore.ModVs(a, 0x4, out var source);
        return source != GearScore.Unread;
    }

    private double Taken(Func<int, double> with) => _types.Length == 0 ? 0 : Enumerable.Range(0, _types.Length).Average(type => _factor[type] - with(type));

    /// <summary>The most the server counts of a shield (Creature_Combat.cs 703-708): the Shield skill, or half of it while it is not specialized.</summary>
    private static double CapOf(PlayerQualities q)
    {
        if (!q.TryGetSkill(FighterTemplate.Shield, out var skill) || !SkillRules.TryCurrentOver(q, FighterTemplate.Shield, in ShieldFormula, ShieldMinLevel, q.Enchantments, out var current))
        {
            return 0;
        }

        return skill.AdvancementClass == SkillRules.SpecializedClass ? current : Math.Round(current / 2.0);
    }

    /// <summary>What a blow of the type keeps of its damage under <paramref name="registry"/>, with <paramref name="value"/> at <paramref name="key"/> on the shield or on every worn piece where less stands there.</summary>
    private double Factor(int type, ImmutableArray<EnchantmentDesc> registry, uint key, double value, bool onShield)
    {
        var armour = ArmorReport.ArmourFactor([.. _pieces.Select(p => With(p, type, onShield ? 0 : key, value))], FightLines.BodyArmour(registry), 0, 0);
        var shield = _shield is { } held ? ArmorReport.FactorOf(Math.Min(ArmorReport.PartArmourLevel([With(held, type, onShield ? key : 0, value)], ShieldPart, 0, 0, 0), _cap)) : 1.0;
        return armour * shield * HerSheet.ResistanceOn(FightLines.ResistanceMod(registry, FightLines.ResistanceKey(_types[type])), _natural);
    }

    private ArmorPiece With(Piece piece, int type, uint key, double value)
    {
        var own = piece.ByType[type];
        return own with { OwnImpenetrability = (int)Math.Max(own.OwnImpenetrability, Now(ArmourSpellRows.ArmorLevelKey)), BludgeonMod = own.BludgeonMod + Now(ArmourSpellRows.KeyOf(_types[type])) };

        double Now(uint of) => Math.Max(_now(piece.Guid, of), of == key ? value : 0);
    }
}
