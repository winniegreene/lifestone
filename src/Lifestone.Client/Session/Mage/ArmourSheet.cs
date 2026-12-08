using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Mage;

/// <summary>One stat an item's enchantments change: its name and the change in points.</summary>
/// <param name="Stat">The attribute's, skill's or vital maximum's name.</param>
/// <param name="Delta">The change.</param>
public readonly record struct StatDelta(string Stat, long Delta);

/// <summary>The armour on one part of the body against one damage type.</summary>
/// <param name="Now">The armour with what she wears and her live lines; null while a covering piece is not examined.</param>
/// <param name="Bare">Her body armour alone, the armour of the part with nothing worn.</param>
/// <param name="Factor">The damage factor of <paramref name="Now"/>; null with it.</param>
/// <param name="BareFactor">The damage factor of <paramref name="Bare"/>.</param>
/// <param name="Resist">Her registry's resistance multiplier against the type.</param>
/// <param name="Unread">The covering pieces not examined.</param>
public readonly record struct PartTypeArmour(double? Now, double Bare, double? Factor, double BareFactor, double Resist, int Unread);

/// <summary>
/// The numbers of the steer sheet's <c>armour</c> section (docs/autopilot-steer-contract.md section 6): what her armour does to each part of the body, what each piece adds, and what its own enchantments do to her. Every
/// armour number is <see cref="ArmorReport"/>'s formula, which cites ACE; the lines on each piece are the session's <see cref="ArmourBuffLedger"/>, read as the fight's line reads them (<see cref="LiveFightLine.PieceLines"/>).
/// </summary>
public static class ArmourSheet
{
    /// <summary>The TODO named when a carried piece's spell has no stat value in the tables this client holds.</summary>
    public const string CarriedEffectsTodo = "TODO(gear-page-carried-effects)";

    /// <summary>The sheet's damage types and their DamageType bits (ACE <c>DamageType</c>: slash 0x1, pierce 0x2, bludgeon 0x4, cold 0x8, fire 0x10, acid 0x20, electric 0x40).</summary>
    public static IReadOnlyList<(string Key, uint Bit)> DamageTypes { get; } = [("slash", 0x1), ("pierce", 0x2), ("bludgeon", 0x4), ("fire", 0x10), ("cold", 0x8), ("acid", 0x20), ("electric", 0x40)];

    /// <summary>The armour lines the ledger holds on one piece for one damage type: the armour level Impenetrability adds and what the type's bane adds to the protection.</summary>
    /// <param name="piece">The piece.</param>
    /// <param name="type">One DamageType bit.</param>
    public delegate (double Impenetrability, double Bane) PieceLines(uint piece, uint type);

    /// <summary>A part's key on the sheet: <see cref="ArmorReport.HitShares"/>' name with an underscore for the space (<c>upper_arm</c>).</summary>
    /// <param name="part">The part's name.</param>
    public static string PartKey(string part) => part.Replace(' ', '_');

    /// <summary>The keys of the parts of the body <paramref name="coverage"/> covers, in <see cref="ArmorReport.HitShares"/>' order.</summary>
    /// <param name="coverage">A ClothingPriority.</param>
    public static List<string> PartsOf(uint coverage) => [.. ArmorReport.HitShares.Where(p => (p.Coverage & coverage) != 0).Select(p => PartKey(p.Part))];

    /// <summary>
    /// The piece as the armour report reads it against <paramref name="type"/> (<see cref="ArmorReport.Read(IReadOnlyList{WornPiece}, uint, out int)"/>: its own level, its own protection and its own Impenetrability), with the ledger's
    /// lines on it folded in: the Impenetrability as its own when stronger, the bane added to its protection. Null when it covers no part of the body or is not examined.
    /// </summary>
    /// <param name="piece">The piece.</param>
    /// <param name="type">One DamageType bit.</param>
    /// <param name="lines">The ledger's lines.</param>
    public static ArmorPiece? Folded(WornPiece piece, uint type, PieceLines lines)
    {
        ArgumentNullException.ThrowIfNull(piece);
        ArgumentNullException.ThrowIfNull(lines);
        var read = ArmorReport.Read([piece], type, out _);
        if (read.Count == 0)
        {
            return null;
        }

        var own = read[0];
        var (impen, bane) = lines(piece.Guid, type);
        return own with { OwnImpenetrability = (int)Math.Round(Math.Max(own.OwnImpenetrability, impen)), BludgeonMod = own.BludgeonMod + bane };
    }

    /// <summary>True when the session holds an examination of <paramref name="piece"/>.</summary>
    /// <param name="piece">The piece.</param>
    public static bool Examined(WornPiece piece) => piece?.Appraisal is { IsNotFound: false };

    /// <summary>
    /// The armour on the part <paramref name="coverage"/> against <paramref name="type"/>: the body armour plus each covering piece folded (<see cref="Folded"/>), through <see cref="ArmorReport.PartArmourLevel"/> and
    /// <see cref="ArmorReport.FactorOf"/>. A covering piece not examined leaves the part's armour unread: the sheet never sums part of what she wears.
    /// </summary>
    /// <param name="worn">The worn pieces.</param>
    /// <param name="coverage">The part's coverage bits.</param>
    /// <param name="type">One DamageType bit.</param>
    /// <param name="body">Her body armour (<see cref="FightLines.BodyArmour"/>).</param>
    /// <param name="resist">Her resistance multiplier against the type.</param>
    /// <param name="lines">The ledger's lines.</param>
    public static PartTypeArmour Part(IReadOnlyList<WornPiece> worn, uint coverage, uint type, double body, double resist, PieceLines lines)
    {
        ArgumentNullException.ThrowIfNull(worn);
        var pieces = new List<ArmorPiece>();
        var unread = 0;
        foreach (var w in worn)
        {
            if (!ArmorReport.Covers(w) || (GearCoverage.OfWorn(w.Coverage, w.Location) & coverage) == 0)
            {
                continue;
            }

            if (Folded(w, type, lines) is { } piece)
            {
                pieces.Add(piece);
            }
            else
            {
                unread++;
            }
        }

        double? now = unread > 0 ? null : ArmorReport.PartArmourLevel(pieces, coverage, body, 0, 0);
        return new PartTypeArmour(now, body, now is { } n ? ArmorReport.FactorOf(n) : null, ArmorReport.FactorOf(body), resist, unread);
    }

    /// <summary>The armour level a piece carries now: its own level plus the Impenetrability folded on it (<see cref="Folded"/>); null when it is not examined or covers no part.</summary>
    /// <param name="piece">The piece.</param>
    /// <param name="lines">The ledger's lines.</param>
    public static int? LevelNow(WornPiece piece, PieceLines lines) => Folded(piece, 0x4, lines) is { } p ? p.ArmorLevel + p.OwnImpenetrability : null;

    /// <summary>
    /// A piece's share of each part's armour level it covers: its level now over the part's whole (her body armour plus every covering piece's level now), before the protections. Null for a part another covering piece leaves
    /// unread, or with no armour on it.
    /// </summary>
    /// <param name="piece">The piece.</param>
    /// <param name="worn">Everything worn, the piece among it.</param>
    /// <param name="body">Her body armour.</param>
    /// <param name="lines">The ledger's lines.</param>
    public static List<(string Part, double? Share)> PartShares(WornPiece piece, IReadOnlyList<WornPiece> worn, double body, PieceLines lines)
    {
        ArgumentNullException.ThrowIfNull(piece);
        ArgumentNullException.ThrowIfNull(worn);
        var list = new List<(string Part, double? Share)>();
        if (!ArmorReport.Covers(piece))
        {
            return list;
        }

        var mine = LevelNow(piece, lines);
        var cover = GearCoverage.OfWorn(piece.Coverage, piece.Location);
        foreach (var (part, bits, _) in ArmorReport.HitShares)
        {
            if ((cover & bits) == 0)
            {
                continue;
            }

            double? total = body;
            foreach (var w in worn)
            {
                if (ArmorReport.Covers(w) && (GearCoverage.OfWorn(w.Coverage, w.Location) & bits) != 0)
                {
                    total = LevelNow(w, lines) is { } level && total is { } t ? t + level : null;
                }
            }

            list.Add((PartKey(part), mine is { } m && total is > 0 and { } all ? m / all : null));
        }

        return list;
    }

    private static readonly (uint Id, string Name)[] Attributes = [(1, "Strength"), (2, "Endurance"), (3, "Quickness"), (4, "Coordination"), (5, "Focus"), (6, "Self")]; // ACE PropertyAttribute ids
    private static readonly (uint Id, string Name)[] VitalMaxima = [(1, "Max Health"), (3, "Max Stamina"), (5, "Max Mana")]; // ACE PropertyAttribute2nd ids of the maxima

    /// <summary>
    /// What <paramref name="with"/> changes against <paramref name="without"/>: each attribute (<see cref="EnchantmentRules.EnchantAttribute"/>), each vital's maximum (<see cref="PlayerQualities.TryGetVitalLevelsOver"/>) and each
    /// skill she has a formula for (<see cref="SkillRules.TryCurrentOver"/>: the SkillTable's, else <see cref="QualitiesSkills"/>' own), current over the one set less current over the other. Only the stats that change are listed.
    /// </summary>
    /// <param name="q">Her qualities.</param>
    /// <param name="table">The SkillTable, or null.</param>
    /// <param name="with">The enchantments with the item's.</param>
    /// <param name="without">The enchantments without them.</param>
    public static List<StatDelta> Deltas(PlayerQualities q, SkillTableData? table, ImmutableArray<EnchantmentDesc> with, ImmutableArray<EnchantmentDesc> without)
    {
        ArgumentNullException.ThrowIfNull(q);
        var list = new List<StatDelta>();
        foreach (var (id, name) in Attributes)
        {
            if (q.TryGetAttributeLevels(id, out _, out var raw))
            {
                Add(list, name, (long)EnchantmentRules.EnchantAttribute(with, id, raw) - EnchantmentRules.EnchantAttribute(without, id, raw));
            }
        }

        foreach (var (id, name) in VitalMaxima)
        {
            if (q.TryGetVitalLevelsOver(id, with, out _, out var a) && q.TryGetVitalLevelsOver(id, without, out _, out var b))
            {
                Add(list, name, (long)a - b);
            }
        }

        foreach (var skill in q.Skills.Values.OrderBy(s => s.Id))
        {
            var entry = table?.Skills.FirstOrDefault(s => s.Id == skill.Id);
            var formula = entry is not null ? (entry.Formula, entry.MinLevel) : QualitiesSkills.Formula(skill.Id);
            if (formula is { } f && SkillRules.TryCurrentOver(q, skill.Id, in f.Formula, f.MinLevel, with, out var a) && SkillRules.TryCurrentOver(q, skill.Id, in f.Formula, f.MinLevel, without, out var b))
            {
                Add(list, entry?.Name ?? "skill " + skill.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), (long)a - b); // the SkillTable names it in a session with dats
            }
        }

        return list;

        static void Add(List<StatDelta> list, string name, long delta)
        {
            if (delta != 0)
            {
                list.Add(new StatDelta(name, delta));
            }
        }
    }

    /// <summary>
    /// Her registry less the enchantments the items <paramref name="casters"/> cast on her: ACE casts a worn item's spells with the item as the caster (<c>Creature.CreateItemSpell</c>, WorldObjects/Creature_Magic.cs:98-120, into
    /// <c>EnchantmentManager.Add</c>'s <c>CasterObjectId = caster.Guid.Full</c>, WorldObjects/Managers/EnchantmentManager.cs:239-242 @95ef426d), and the wire carries it as the record's caster.
    /// </summary>
    /// <param name="registry">Her registry.</param>
    /// <param name="casters">The items whose enchantments are left out.</param>
    public static ImmutableArray<EnchantmentDesc> Without(ImmutableArray<EnchantmentDesc> registry, IReadOnlySet<uint> casters)
    {
        ArgumentNullException.ThrowIfNull(casters);
        return registry.IsDefaultOrEmpty ? [] : [.. registry.Where(e => !casters.Contains(e.Caster))];
    }

    private const uint StatKinds = 0x1 | 0x2 | 0x10 | 0x80; // ACE EnchantmentTypeFlags Attribute, SecondAtt, Skill, BodyArmorValue: what the sheet's deltas and parts read

    /// <summary>
    /// The enchantments wearing an item would put on her: each of its spells whose stat value the client's tables hold (<see cref="GearScore.StatOf"/>: the buff table's rows and the armour cantrips', the ACE world database's
    /// <c>stat_Mod_Val</c>), as ACE lays an equip spell (duration -1, start 0: EnchantmentManager.cs:231-236), with the SpellTable's category and power for the registry's duel and the item as the caster. A spell on a stat the sheet reads
    /// whose value no table holds (a cantrip of <see cref="AceCantripStatMods"/>, which carries no value, or a spell neither table knows) is added to <paramref name="unread"/>: <see cref="CarriedEffectsTodo"/>.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="spells">The spells it casts.</param>
    /// <param name="spell">The SpellTable's lookup.</param>
    /// <param name="unread">The spells whose effect is not known.</param>
    public static List<EnchantmentDesc> WearEnchantments(uint item, IEnumerable<uint> spells, Func<uint, SpellInfo?> spell, List<uint> unread)
    {
        ArgumentNullException.ThrowIfNull(spells);
        ArgumentNullException.ThrowIfNull(spell);
        ArgumentNullException.ThrowIfNull(unread);
        var list = new List<EnchantmentDesc>();
        foreach (var id in spells)
        {
            if (GearScore.StatOf(id) is not { } row)
            {
                if (AceCantripStatMods.Of(id) is not { } cantrip || (cantrip.Type & StatKinds) != 0)
                {
                    unread.Add(id);
                }

                continue; // a cantrip on a stat the sheet does not read (a protection, a damage rating): no delta here
            }

            if ((row.Type & StatKinds) == 0)
            {
                continue; // on the item itself (its Impenetrability, a bane): the parts read it
            }

            if (spell(id) is not { } info)
            {
                unread.Add(id);
                continue;
            }

            var e = new EnchantmentDesc((ushort)id, 1, (ushort)info.Category, 0, info.Power, 0, -1, item, 0, 0, 0, row.Type, row.Key, (float)row.Value, 0, default);
            if (EnchantmentRules.TryClassify(e, out var bucket))
            {
                list.Add(e with { Bucket = bucket });
            }
            else
            {
                unread.Add(id);
            }
        }

        return list;
    }

    /// <summary>
    /// Every cantrip on her registry (<see cref="CantripGrade.TierOf"/> of its name above 0), highest tier first, then by name, each with the entry of its spell category that is in effect. The server applies one entry a
    /// category: the highest power level, then the latest start (ACE <c>GetEnchantmentsTopLayer</c>, ACE.Entity/Models/PropertiesEnchantmentRegistryExtensions.cs:141-163, read by every
    /// <c>EnchantmentManager.GetEnchantments_TopLayer</c>; retail's <c>Enchantment::Duel</c>, <see cref="EnchantmentRules.Holds"/>). A cantrip whose name the SpellTable lacks is not read as one.
    /// </summary>
    /// <param name="registry">Her registry.</param>
    /// <param name="spellName">The SpellTable's name of a spell id, or null.</param>
    public static List<CantripOnHer> CantripsOn(ImmutableArray<ActiveEnchantment> registry, Func<uint, string?> spellName)
    {
        ArgumentNullException.ThrowIfNull(spellName);
        var list = new List<CantripOnHer>();
        if (registry.IsDefaultOrEmpty)
        {
            return list;
        }

        foreach (var e in registry)
        {
            var name = spellName(e.SpellId);
            var tier = CantripGrade.TierOf(name);
            if (tier == 0)
            {
                continue;
            }

            var top = e;
            foreach (var other in registry)
            {
                if (other.Enchantment.SpellCategory == e.Enchantment.SpellCategory && Beats(other, top))
                {
                    top = other;
                }
            }

            list.Add(new CantripOnHer(e, name!, tier, top == e ? null : top));
        }

        return [.. list.OrderByDescending(c => c.Tier).ThenBy(c => c.Name, StringComparer.Ordinal)];
    }

    /// <summary>True when <paramref name="a"/> takes the category's place from <paramref name="b"/>: a higher power level, or an equal one that started later.</summary>
    private static bool Beats(in ActiveEnchantment a, in ActiveEnchantment b) =>
        a.Enchantment.PowerLevel > b.Enchantment.PowerLevel || (a.Enchantment.PowerLevel == b.Enchantment.PowerLevel && a.StartSeconds > b.StartSeconds);
}

/// <summary>A cantrip on her registry (<see cref="ArmourSheet.CantripsOn"/>).</summary>
/// <param name="Entry">The registry's entry.</param>
/// <param name="Name">The spell's name.</param>
/// <param name="Tier">Minor 1, Major 2, Epic 3, Legendary 4 (<see cref="CantripGrade.TierOf"/>).</param>
/// <param name="CoveredBy">The entry of its spell category the server applies instead, or null when this one is in effect.</param>
public readonly record struct CantripOnHer(ActiveEnchantment Entry, string Name, int Tier, ActiveEnchantment? CoveredBy);
