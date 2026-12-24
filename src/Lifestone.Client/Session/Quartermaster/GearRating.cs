using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>Preference points, separate from the combat simulation's XP and survival estimates.</summary>
internal readonly record struct GearValue(double Cantrips, double Armour, double Resistance, double Workmanship, double Spells)
{
    internal double Imbues { get; init; }
    public double Total => Cantrips + Armour + Resistance + Workmanship + Spells + Imbues;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"gear={Total:0.###} (cantrips {Cantrips:0.###}, armour {Armour:0.###}, resistance {Resistance:0.###}, workmanship {Workmanship:0.###}, built-in spells {Spells:0.###}, imbues {Imbues:0.###})");
}

/// <summary>Scores the outfit actually left after a swap, including any lines already supplied by the held caster.</summary>
internal sealed class GearRating(IGearSkills skills, Func<uint, bool>? litBy, IReadOnlyList<uint>? damageTypes, Func<uint, SpellInfo?> spell)
{
    // Policy weights, not game statistics. See docs/rating.md, "Equipment points".
    private const double UsefulLine = 100, OtherLine = 30, ArmourPerPart = 10, CraftPerPart = 2, RegularLine = 0.5;
    // Value one stackable point at its share of Minor Invulnerability (ACE spell 2550).
    private static readonly double MeleePoint = UsefulLine / AceCantripStatMods.Of(2550)!.Value.Value;
    private static readonly HashSet<uint> WardKeys = [.. Enumerable.Range(0, RatingElements.Count).Select(i => FightLines.ResistanceKey(RatingElements.BitOf(i)))];
    private readonly CantripJudge _judge = new(id => (uint)Math.Max(0, skills.AdvancementClass(id)));
    private readonly record struct Line(uint Type, uint Key, double Points, uint Target = 0);
    private sealed record Piece(double Armour, double Resistance, double Craft, Line[] Lines);

    // Only a frozen town search can reuse a reading across outfits. The field always rechecks mana and skills.
    private ConcurrentDictionary<(uint Guid, int? Lore), Piece>? Cache { get; init; }

    public GearRating Across(IEnumerable<uint> types) => new(skills, litBy, [.. types.Distinct()], spell);

    public GearRating Over(HerFrame? frame) => frame is null
        ? new(skills, litBy, damageTypes, spell) { Cache = new() }
        : new(new QualitiesSkills(frame.Qualities), guid => WearScore.LitOn(frame.Qualities, guid), damageTypes, spell) { Cache = new() };

    public GearValue Of(IReadOnlyList<WornPiece> outfit, int? lore)
    {
        var tops = new Dictionary<(uint Type, uint Key, uint Target), double>();
        double armour = 0, resistance = 0, craft = 0, cantrips = 0, regular = 0, imbues = 0;
        foreach (var worn in outfit)
        {
            if (worn.Appraisal is not { IsNotFound: false } a)
            {
                continue;
            }

            if (Cache is null || !Cache.TryGetValue((worn.Guid, lore), out var piece))
            {
                piece = Read(worn, a, lore);
                Cache?.TryAdd((worn.Guid, lore), piece);
            }

            armour += piece.Armour;
            // Outside the cache so previewing a gain cannot affect the actual item.
            if (worn.MeleeImbued) imbues += MeleePoint;
            resistance += piece.Resistance;
            craft += piece.Craft;
            foreach (var line in piece.Lines)
            {
                var key = (line.Type, line.Key, line.Target);
                var previous = tops.GetValueOrDefault(key);
                if (line.Points <= previous)
                {
                    continue;
                }

                tops[key] = line.Points;
                if (line.Type == 0)
                {
                    regular += line.Points - previous;
                }
                else
                {
                    cantrips += line.Points - previous;
                }
            }
        }

        return new(cantrips, armour, resistance, craft, regular) { Imbues = imbues };
    }

    private Piece Read(WornPiece worn, Appraisal a, int? lore)
    {
        var level = Math.Max(0, ArmourBase.Level(a));
        var parts = BitOperations.PopCount(HerSheet.LayerCoverage(worn.Coverage) & GearCoverage.Body);
        // A coat and separate plates covering the same parts must have the same physical score.
        var basePoints = ArmourPerPart * parts * level / (level + ArmorReport.ArmorMod);
        var resistance = 0.0;
        if (basePoints > 0)
        {
            var all = 0.0;
            for (var i = 0; i < RatingElements.Count; i++)
            {
                all += Protection(RatingElements.BitOf(i));
            }

            all /= RatingElements.Count;
            var here = damageTypes is { Count: > 0 } ? damageTypes.Average(Protection) : all;
            resistance = basePoints * (all + here) / 4;
        }

        double Protection(uint type)
        {
            var factor = GearScore.ModVs(a, type, out _);
            return double.IsFinite(factor) ? Math.Clamp(factor, 0, 2) : 0;
        }

        // ACE RecipeManager.GetTinkerChance favours lower workmanship. Unknown is no bonus.
        var craft = parts > 0 && level > 0 && a.Workmanship is > 0 and var work ? CraftPerPart * parts / Math.Sqrt(work) : 0;
        var at = lore is { } target ? SelfEquipJudge.WithLore(skills, skills.Current(MageTemplate.ArcaneLore) ?? 0, target) : skills;
        if (!WearScore.SpellsCount(worn, at, 0, litBy))
        {
            return new(basePoints, resistance, craft, []);
        }

        var lines = new List<Line>();
        foreach (var id in a.Spells)
        {
            if (AceCantripStatMods.Of(id) is { } mod)
            {
                var tier = CantripGrade.TierOf(mod.Name);
                var useful = _judge.Judge(id, mod.Name).Use is CantripUse.Attribute or CantripUse.Specialised or CantripUse.Trained or CantripUse.Planned;
                if (useful || (mod.Type & (CantripStatMod.BodyArmorFlag | CantripStatMod.VitalFlag)) != 0
                    || (mod.Type & EnchantmentRules.Multiplicative) != 0 && (mod.Key is 3 or 4 or 5 || WardKeys.Contains(mod.Key)))
                {
                    lines.Add(new(mod.Type, mod.Key, tier * (useful ? UsefulLine : OtherLine)));
                }
                else if (ArmourSpellRows.ById.ContainsKey(id))
                {
                    // Item enchantments apply to each piece separately.
                    lines.Add(new(mod.Type, mod.Key, tier * OtherLine, worn.Guid));
                }
            }
            else if (spell(id) is { } info && info.Flags.HasFlag(SpellFlags.Beneficial) && !WearScore.IsCantrip(info.Name))
            {
                // Normal buffs compete with her own casting. A stronger line is a small convenience only.
                lines.Add(new(0, info.Category == 0 ? id : info.Category, RegularLine * (1 + info.Power / (100.0 + info.Power))));
            }
        }

        return new(basePoints, resistance, craft, [.. lines]);
    }
}
