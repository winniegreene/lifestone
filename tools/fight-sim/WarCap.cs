// Which of her war spells the client's ladder fight casts at one creature (docs/fight-sim.md, "The war pick"): the level cap on her current War Magic, the bolt line that hits the creature hardest and the fire line's
// other shapes, read from the client's own rules, not copied.
// Plain C# with no ACE type, so Lifestone.Client.Tests compiles it too (WarCapTests).

using System.Globalization;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Magic;

namespace Lifestone.FightSim;

/// <summary>What the live fight casts at one creature (<see cref="WarCap.LiveSpells"/>).</summary>
/// <param name="Line">The bolt line in hand and its level (<see cref="BoltElement.Lines"/>'s pick), or null when no line has a level she casts.</param>
/// <param name="Spells">The spells the fight may cast at it: the line's level first, then the fire line's other shapes while the line is fire.</param>
/// <param name="LeftOut">A shape the fight never offers here and why, one line each.</param>
/// <param name="Lines">Every line's highest level she casts here, the hardest first (<see cref="BoltElement.Lines"/>).</param>
internal sealed record LiveWar(BoltPick? Line, IReadOnlyList<uint> Spells, IReadOnlyList<string> LeftOut, IReadOnlyList<BoltPick> Lines);

/// <summary>The client's level cap, its bolt line and its war options for the simulator's war pick.</summary>
internal static class WarCap
{
    /// <summary>The ladder's plan cast chance (<see cref="Ladder.PlanCastChance"/>), the chance the level up job's fight casts at.</summary>
    public static double PlanChance => LadderLoader.WarMage.PlanCastChance;

    /// <summary>
    /// The highest bolt level the ladder's fight casts on <paramref name="warSkill"/> (her current War Magic, buffs in): <c>AutopilotScenario.BoltLevel</c>'s live level, <see cref="SpellPlan.LevelAt(uint, double)"/> at
    /// <see cref="PlanChance"/> on the fight's war line, at most the fight's last level (<see cref="FightScenario.Levels"/>: <c>PlanCap</c> clamps to it). 0 when no level reaches it.
    /// </summary>
    public static int LiveCap(uint warSkill) => Math.Min(SpellPlan.LevelAt(warSkill, PlanChance), FightScenario.Levels);

    /// <summary>The level of war spell <paramref name="id"/> as the client's rows hold it (<see cref="WarSpellData"/>), or <paramref name="otherwise"/> for a spell they do not hold.</summary>
    public static int LevelOf(uint id, int otherwise) => WarSpellData.TryGet(id, out var row) ? row.Level : otherwise;

    /// <summary>
    /// True when the fight casts the war spell: its level is at most <paramref name="cap"/> and its chance on <paramref name="warSkill"/> reaches <see cref="PlanChance"/> (<c>FightScenario.ChooseOnLine</c>'s test,
    /// <see cref="GearCasts.Chance"/>).
    /// </summary>
    /// <param name="id">The spell.</param>
    /// <param name="level">Its level (<see cref="LevelOf"/>).</param>
    /// <param name="power">Its power.</param>
    /// <param name="warSkill">Her current War Magic.</param>
    /// <param name="cap">The cap (<see cref="LiveCap"/>).</param>
    public static bool Casts(uint id, int level, uint power, uint warSkill, int cap) => id != 0 && level <= cap && GearCasts.Chance(warSkill, power) >= PlanChance;

    /// <summary>The bolt line of <paramref name="element"/> (a key of <see cref="SpellPlan.BoltLineNames"/>): <see cref="WarSpellData.BoltLineIds"/>, I first.</summary>
    /// <exception cref="ArgumentException">The element is not one of the vocabulary's.</exception>
    public static IReadOnlyList<uint> LineOf(string element) =>
        WarSpellData.BoltLineIds.TryGetValue(element, out var ids)
            ? ids
            : throw new ArgumentException($"an element is one of {string.Join(", ", SpellPlan.BoltLineNames.Keys.Order(StringComparer.Ordinal))}, not '{element}'");

    /// <summary>
    /// The spells the live fight casts at the creature of weenie class <paramref name="wcid"/>, by its own functions:
    /// <list type="bullet">
    /// <item>the bolt line that hits it hardest from her book (<see cref="BoltElement.Lines"/>, as <c>CastElement.BestOn</c> asks it when a target is begun, <c>FightScenario.ElementFor</c>), at <see cref="PlanChance"/> and under
    /// <see cref="LiveCap"/>; a tie goes to <paramref name="inHand"/>, the line the fight holds when the creature is begun (<c>CastElement.BestOn</c>'s <c>current</c>), else to fire, the line a fight starts on when no ground plan names
    /// another (<c>FightScenario.StartElement</c>); with <paramref name="element"/>, that line's highest level she casts;</item>
    /// <item>while the line is fire, each war option line of the profile at its highest level under the cap she casts at that chance (<c>FightScenario.WarBuildOptions</c>, <see cref="WarSpellData.HighestUnderCap"/>), never an arc
    /// (<c>TODO(m5-war-pick-arc-line)</c> there). The kit's check of the option's components is not read offline: every option counts as carried.</item>
    /// </list>
    /// </summary>
    /// <param name="wcid">The creature's weenie class.</param>
    /// <param name="spell">The SpellTable's spell of an id, or null.</param>
    /// <param name="usable">True when her book holds the spell.</param>
    /// <param name="warSkill">Her current War Magic.</param>
    /// <param name="element">The one line to cast (<c>--element</c>), or null for the fight's own choice.</param>
    /// <param name="caster">The caster in her hands, or null for none.</param>
    /// <param name="inHand">The element of the line in hand when the creature is begun (<c>--in-hand</c>), which wins a tie, or null for none.</param>
    public static LiveWar LiveSpells(uint wcid, Func<uint, SpellInfo?> spell, Func<uint, bool> usable, uint warSkill, string? element, CasterWar? caster, string? inHand = null)
    {
        ArgumentNullException.ThrowIfNull(spell);
        ArgumentNullException.ThrowIfNull(usable);
        foreach (var named in new[] { element, inHand })
        {
            if (named is not null)
            {
                _ = LineOf(named);
            }
        }

        var cap = LiveCap(warSkill);
        if (cap < 1)
        {
            return new LiveWar(null, [], [], []);
        }

        var lines = BoltElement.Lines(wcid, spell, usable, warSkill, PlanChance, cap, inHand, caster);
        var line = element is null ? lines.FirstOrDefault() : lines.FirstOrDefault(l => l.Element == element);
        if (line is null)
        {
            return new LiveWar(null, [], [], lines);
        }

        var spells = new List<uint> { line.SpellId };
        var leftOut = new List<string>();
        if (line.Element != "fire")
        {
            return new LiveWar(line, spells, leftOut, lines);
        }

        foreach (var option in ArenaProfile.Lines.Concat(ArenaProfile.Extras).Where(l => l.Role == ProfileRole.WarOption))
        {
            var row = WarSpellData.HighestUnderCap(option.Spells.Select(s => s.Id), cap, id => spell(id) is { } info && usable(id) && GearCasts.Chance(warSkill, info.Power) >= PlanChance, out _);
            if (row is null)
            {
                continue;
            }

            if (row.Kind == WarKind.Arc)
            {
                leftOut.Add(option.Name + ": an arc, which the fight never offers (TODO(m5-war-pick-arc-line))");
                continue;
            }

            spells.Add(row.Id);
        }

        return new LiveWar(line, spells, leftOut, lines);
    }

    /// <summary>True when <paramref name="id"/> is a level of one of the fire line's other shapes (the profile's war option lines), which the fight casts only with the fire line in hand.</summary>
    public static bool IsFireShape(uint id) => ArenaProfile.Lines.Concat(ArenaProfile.Extras).Any(l => l.Role == ProfileRole.WarOption && l.Spells.Any(s => s.Id == id));

    /// <summary>The bolt lines' vocabulary, one line each: "&lt;element&gt;: &lt;line name&gt; (&lt;ids, I first&gt;)" (<see cref="SpellPlan.BoltLineNames"/>, <see cref="WarSpellData.BoltLineIds"/>).</summary>
    public static string Vocabulary() =>
        string.Concat(WarSpellData.BoltLineIds.Select(kv => string.Create(CultureInfo.InvariantCulture, $"{kv.Key}: {SpellPlan.BoltLineNames[kv.Key]} ({string.Join(", ", kv.Value)})\n")));

    /// <summary>The cap as one line of text.</summary>
    public static string Describe(uint warSkill, int cap) =>
        string.Create(CultureInfo.InvariantCulture, $"level {cap}: the highest of the war line she casts at the ladder's plan chance {PlanChance} on her War Magic {warSkill} (AutopilotScenario.BoltLevel, SpellPlan.LevelAt)");
}
