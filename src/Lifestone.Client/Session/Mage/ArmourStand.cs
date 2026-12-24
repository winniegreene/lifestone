using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// What a character's pieces and his shield leave of a blow, and what one more armour line takes off it (docs/hazzard.md, "His own buffs"). The pieces are read as <see cref="ArmorReport"/> reads them; the lines that stand on them
/// are the caller's.
/// </summary>
/// <remarks>
/// The shield counts in a combat stance against an attacker in front of him: <c>min((ArmorLevel + Impenetrability) x clamp(protection + bane, -2, 2), cap)</c> (<c>Creature.GetShieldMod</c>, Creature_Combat.cs 643-719 @95ef426d).
/// Its factor multiplies the armour's (<c>DamageEvent.DoCalculateDamage</c>, DamageEvent.cs 365).
/// </remarks>
internal sealed class ArmourStand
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
    private readonly double _body;
    private readonly double _cap;
    private readonly OnPiece _now;

    /// <summary>The names of the pieces not examined: a blow is weighed without them.</summary>
    public List<string> Unread { get; } = [];

    /// <param name="state">The read model.</param>
    /// <param name="shield">The shield, on the arm or in the pack, or 0.</param>
    /// <param name="damageTypes">The DamageType bits the creatures deal; 0: not known, and every type counts alike.</param>
    /// <param name="now">What stands on the pieces.</param>
    public ArmourStand(GameState state, uint shield, uint damageTypes, OnPiece now)
    {
        _now = now;
        _types = [.. ArmourSheet.DamageTypes.Select(t => t.Bit).Where(bit => damageTypes == 0 || (damageTypes & bit) != 0)];
        _body = FightLines.BodyArmour(state.Self.Qualities.Enchantments);
        _cap = CapOf(state.Self.Qualities);
        foreach (var worn in SelfEquipJudge.Worn(state))
        {
            if (worn.Guid == shield || !ArmorReport.CoversLayer(worn))
            {
                continue;
            }

            if (ArmourSheet.Examined(worn))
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
            if (state.Appraisals.TryGet(shield, out var a) && !a.IsNotFound)
            {
                _shield = new Piece(shield, [.. _types.Select(type => new ArmorPiece(item.Name, ShieldPart, ArmourBase.Level(a), GearScore.ModVs(a, type, out _), 0))]);
            }
            else
            {
                Unread.Add(item.Name);
            }
        }

        _factor = [.. Enumerable.Range(0, _types.Length).Select(type => Factor(type, 0, 0, onShield: false))];
    }

    /// <summary>
    /// What the line of the spell <paramref name="spell"/> takes off a blow on every piece he wears, or on the shield alone: a share of the damage before armour, the mean over the damage types. Null when it is no armour line or none of the
    /// pieces it lands on has been examined.
    /// </summary>
    public double? Worth(uint spell, bool onShield)
    {
        if (!ArmourSpellRows.ById.TryGetValue(spell, out var row) || (onShield ? _shield is null : _pieces.Count == 0))
        {
            return null;
        }

        return _types.Length == 0 ? 0 : Enumerable.Range(0, _types.Length).Average(type => _factor[type] - Factor(type, row.Key, row.Value, onShield));
    }

    /// <summary>The most the server counts of a shield (Creature_Combat.cs 703-708): the Shield skill, or half of it while it is not specialized.</summary>
    private static double CapOf(PlayerQualities q)
    {
        if (!q.TryGetSkill(FighterTemplate.Shield, out var skill) || !SkillRules.TryCurrentOver(q, FighterTemplate.Shield, in ShieldFormula, ShieldMinLevel, q.Enchantments, out var current))
        {
            return 0;
        }

        return skill.AdvancementClass == SkillRules.SpecializedClass ? current : Math.Round(current / 2.0);
    }

    /// <summary>What a blow of the type keeps of its damage, with <paramref name="value"/> at <paramref name="key"/> on the shield or on every worn piece where less stands there.</summary>
    private double Factor(int type, uint key, double value, bool onShield)
    {
        var armour = ArmorReport.ArmourFactor([.. _pieces.Select(p => With(p, type, onShield ? 0 : key, value))], _body, 0, 0);
        return _shield is { } shield
            ? armour * ArmorReport.FactorOf(Math.Min(ArmorReport.PartArmourLevel([With(shield, type, onShield ? key : 0, value)], ShieldPart, 0, 0, 0), _cap))
            : armour;
    }

    private ArmorPiece With(Piece piece, int type, uint key, double value)
    {
        var own = piece.ByType[type];
        return own with { OwnImpenetrability = (int)Math.Max(own.OwnImpenetrability, Now(ArmourSpellRows.ArmorLevelKey)), BludgeonMod = own.BludgeonMod + Now(ArmourSpellRows.KeyOf(_types[type])) };

        double Now(uint of) => Math.Max(_now(piece.Guid, of), of == key ? value : 0);
    }
}
