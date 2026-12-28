using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;

namespace Lifestone.Client.Session.Grounds;

/// <summary>The side of a creature its attacker stands on, in the order of ACE's quadrants (BodyPartTable.cs @95ef426d).</summary>
public enum StruckSide
{
    /// <summary>Before it, to its left.</summary>
    LeftFront,

    /// <summary>Before it, to its right.</summary>
    RightFront,

    /// <summary>Behind it, to its left.</summary>
    LeftBack,

    /// <summary>Behind it, to its right.</summary>
    RightBack,
}

/// <summary>What a creature's build may hold or wear that a strike on it also reads, and its tables do not hold.</summary>
[Flags]
public enum StruckGear
{
    /// <summary>Nothing: its body is all a strike meets.</summary>
    None = 0,

    /// <summary>A piece of armour over its parts (<c>Creature_BodyPart.GetArmorLayers</c>).</summary>
    Armour = 1,

    /// <summary>A shield (<c>Creature.GetShieldMod</c>, Creature_Combat.cs).</summary>
    Shield = 2,

    /// <summary>An item with a melee defence (<c>Creature.GetEffectiveDefenseSkill</c>, Creature_Combat.cs).</summary>
    MeleeDefence = 4,

    /// <summary>An item that casts a spell on it that a strike on it may read.</summary>
    Spell = 8,
}

/// <summary>The most that what a creature's build may hold does against a strike from before it, all of it held at once.</summary>
/// <param name="Shield">Its shield's level by damage type, 0 for none (<c>Creature.GetShieldMod</c>). Its Shield skill may count it for less.</param>
/// <param name="DefenceAdd">What its items add to its Melee Defense.</param>
/// <param name="DefenceTimes">What its weapon multiplies that by.</param>
public sealed record HeldGear(IReadOnlyDictionary<string, double> Shield, int DefenceAdd, double DefenceTimes);

/// <summary>The chance that a strike lands on a part of this base armour. The shares of one height and side add up to 1.</summary>
public readonly record struct ArmourShare(double Share, int BaseArmour);

/// <summary>What ACE reads of a creature when a melee or missile strike lands on it.</summary>
public sealed class CreatureArmourRow
{
    internal const int HeightCount = 3, SideCount = 4;

    private readonly ArmourShare[][] _struck;
    private readonly FrozenDictionary<string, double> _versus;

    internal CreatureArmourRow(uint wcid, ArmourShare[][] struck, FrozenDictionary<string, double> versus, CreatureSkillRow meleeDefence, int damageResist, int critResist, int critDamageResist, StruckGear gear)
    {
        (Wcid, _struck, _versus, MeleeDefence, DamageResist, CritResist, CritDamageResist, Gear) = (wcid, struck, versus, meleeDefence, damageResist, critResist, critDamageResist, gear);
    }

    /// <summary>The weenie class id.</summary>
    public uint Wcid { get; }

    /// <summary>Its Melee Defense row.</summary>
    public CreatureSkillRow MeleeDefence { get; }

    /// <summary>Its DamageResistRating (<c>Creature.GetDamageResistRating</c>, Creature_Rating.cs).</summary>
    public int DamageResist { get; }

    /// <summary>Its CritResistRating.</summary>
    public int CritResist { get; }

    /// <summary>Its CritDamageResistRating.</summary>
    public int CritDamageResist { get; }

    /// <summary>What its build may hold beside the body; with any of it these numbers alone are not what a strike meets.</summary>
    public StruckGear Gear { get; }

    /// <summary>The most that <see cref="Gear"/> does, or null where the table does not tell: it may wear armour, or an item changes something else of it.</summary>
    public HeldGear? Held { get; init; }

    /// <summary>
    /// The base armours a strike of <paramref name="height"/> from <paramref name="side"/> can land on, each with its chance (<c>BodyPartTable.RollBodyPart</c>). Empty where no part has a weight:
    /// ACE counts that strike as evaded (<c>DamageEvent.GetBodyPart</c>).
    /// </summary>
    public IReadOnlyList<ArmourShare> Struck(AttackHeight height, StruckSide side) =>
        _struck.Length == 0 ? [] : _struck[((int)side * HeightCount) + (int)height - (int)AttackHeight.High];

    /// <summary>What its base armour is multiplied by against <paramref name="element"/>, one of the seven its resistances are kept by (<c>Creature.GetArmorVsType</c>, Creature_Properties.cs).</summary>
    public double Versus(string element) => _versus[element];

    /// <summary>
    /// The same creature with <paramref name="added"/> more armour on every part, as a strike of <paramref name="element"/> meets it, to a whole point: an enchantment adds after the body's own multiplier
    /// (<c>Creature_BodyPart.GetEffectiveArmorVsType</c>, Creature_BodyPart.cs:41-48 @95ef426d).
    /// </summary>
    internal CreatureArmourRow Raised(string element, double added) =>
        new(Wcid, [.. _struck.Select(parts => parts.Select(p => p with { BaseArmour = (int)Math.Round((p.BaseArmour * Versus(element)) + added) }).ToArray())], _versus.ToFrozenDictionary(v => v.Key, _ => 1.0), MeleeDefence, DamageResist, CritResist, CritDamageResist, Gear);
}

/// <summary>
/// The armour of every creature weenie's body, its Melee Defense and its resist ratings, from the world database (<c>creature-armour.json</c>, embedded; its <c>sources</c> name the one read-only SELECT and say
/// which columns ACE reads). Made by <c>tools/fight-sim</c>'s bestiary (docs/fight-sim.md, "The bestiary"). A caller asks <see cref="Creatures.Bestiary"/>.
/// </summary>
internal static class CreatureArmour
{
    public const string ResourceName = "Lifestone.Client.Session.Grounds.creature-armour.json";

    private static readonly string[] Columns = ["wcid", "body", "versus", "defence_start", "defence_ranks", "defence_sac", "damage_resist", "crit_resist", "crit_damage_resist", "gear"];

    private static readonly Lazy<FrozenDictionary<uint, CreatureArmourRow>> Rows = new(Load);

    public static IEnumerable<uint> Wcids => Rows.Value.Keys;

    /// <summary>The row of <paramref name="wcid"/>, or null for a weenie that is no creature of the tables.</summary>
    public static CreatureArmourRow? Find(uint wcid) => Rows.Value.TryGetValue(wcid, out var row) ? row : null;

    internal static FrozenDictionary<uint, CreatureArmourRow> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var columns = root.GetProperty("columns").EnumerateArray().Select(c => c.GetString()).ToArray();
        if (!columns.SequenceEqual(Columns))
        {
            throw Bad($"the columns are [{string.Join(", ", columns)}], not [{string.Join(", ", Columns)}]");
        }

        var elements = root.GetProperty("versus_columns").EnumerateArray().Skip(1).Select(c => c.GetString()!).ToArray();
        var bodies = root.GetProperty("bodies").EnumerateArray().Select((row, i) => row[0].GetInt32() == i ? StruckOf(row[1]) : throw Bad($"body {row[0]} stands at place {i}")).ToArray();
        var versus = root.GetProperty("versus").EnumerateArray().Select((row, i) => row[0].GetInt32() == i ? elements.Select((e, k) => KeyValuePair.Create(e, row[k + 1].GetDouble())).ToFrozenDictionary(StringComparer.Ordinal) : throw Bad($"set {row[0]} stands at place {i}")).ToArray();
        // [wcid, its shield's levels in the order of the damage types, defence_add, defence_times]
        var held = root.GetProperty("held").EnumerateArray().ToDictionary(r => r[0].GetUInt32(), r => new HeldGear(elements.Select((e, k) => KeyValuePair.Create(e, r[1][k].GetDouble())).ToFrozenDictionary(StringComparer.Ordinal), r[2].GetInt32(), r[3].GetDouble()));
        var rows = new Dictionary<uint, CreatureArmourRow>();
        foreach (var r in root.GetProperty("creatures").EnumerateArray())
        {
            int Number(string column) => r[Array.IndexOf(Columns, column)].GetInt32();
            var (wcid, body) = (r[0].GetUInt32(), Number("body"));
            rows.Add(wcid, new CreatureArmourRow(
                wcid,
                body < 0 ? [] : bodies[body],
                versus[Number("versus")],
                new CreatureSkillRow(FighterTemplate.MeleeDefense, Number("defence_start"), Number("defence_ranks"), Number("defence_sac")),
                Number("damage_resist"),
                Number("crit_resist"),
                Number("crit_damage_resist"),
                (StruckGear)Number("gear")) { Held = held.GetValueOrDefault(wcid) });
        }

        return rows.ToFrozenDictionary();
    }

    /// <summary>The twelve heights and sides of a body, the parts of one armour together.</summary>
    private static ArmourShare[][] StruckOf(JsonElement parts)
    {
        const int Quadrants = CreatureArmourRow.HeightCount * CreatureArmourRow.SideCount;
        var struck = new ArmourShare[Quadrants][];
        for (var q = 0; q < Quadrants; q++)
        {
            var weights = new SortedDictionary<int, double>();
            foreach (var part in parts.EnumerateArray())
            {
                // [key, base armour, its weights]: three for a part whose four sides hold the same, else twelve
                var stated = part.GetArrayLength() - 2;
                if (stated != CreatureArmourRow.HeightCount && stated != Quadrants)
                {
                    throw Bad($"a part has {stated} weights");
                }

                var weight = part[2 + (q % stated)].GetDouble();
                if (weight is < 0 or > 1)
                {
                    throw Bad(string.Create(CultureInfo.InvariantCulture, $"a weight is {weight}, outside 0 to 1"));
                }

                if (weight > 0)
                {
                    var armour = part[1].GetInt32();
                    weights[armour] = weights.GetValueOrDefault(armour) + weight;
                }
            }

            var total = weights.Values.Sum();
            struck[q] = [.. weights.Select(w => new ArmourShare(w.Value / total, w.Key))];
        }

        return struck;
    }

    private static InvalidDataException Bad(string what) => new("creature-armour.json: " + what);

    private static FrozenDictionary<uint, CreatureArmourRow> Load()
    {
        using var stream = typeof(CreatureArmour).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"the embedded {ResourceName} is missing from the client assembly");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }
}
