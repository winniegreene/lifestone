using DatReaderWriter.Enums;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Magic;
using Lifestone.FightSim;

namespace Lifestone.Client.Tests.Tools;

/// <summary>
/// The simulator's war pick at one creature (docs/fight-sim.md, "The war pick"): <c>tools/fight-sim/WarCap.cs</c>, compiled into this project too. The powers are the fight's war line's (<see cref="SpellPlan.WarLinePowers"/>) for
/// the bolt lines and the profile's for the fire shapes (<see cref="ArenaProfile"/>), the resistances the world database's (<see cref="CreatureResists"/>), and the bars are found with the client's own chance
/// (<see cref="GearCasts.Chance"/>), so no War Magic value is typed here but the live log's.
/// </summary>
public sealed class WarCapTests
{
    private const uint NubilousGolem = 23082; // fire 0, electric 1, cold 0.85 (fight-sim creature 23082)
    private const uint RisenSoldier = 8672; // fire 1, slash 1, cold 0.1 (fight-sim creature 8672)
    private const uint ArmoredTusker = 11540; // fire 1, pierce 1, cold 0.75 (creature-resists.json)
    private const uint OlthoiSoldier = 214; // pierce 1, bludgeon 1, fire 0.75 (creature-resists.json)

    private static readonly IReadOnlyList<ProfileLine> FireShapes = [.. ArenaProfile.Lines.Concat(ArenaProfile.Extras).Where(l => l.Role == ProfileRole.WarOption)];

    /// <summary>The least War Magic at which level <paramref name="level"/> of the war line casts at the ladder's plan chance.</summary>
    private static uint Bar(int level)
    {
        var power = SpellPlan.WarLinePowers[level - 1];
        var skill = power;
        while (GearCasts.Chance(skill, power) < LadderLoader.WarMage.PlanCastChance)
        {
            skill++;
        }

        return skill;
    }

    /// <summary>Her book: levels I to VII of every bolt line at the war line's powers, and every fire shape at the profile's powers.</summary>
    private static SpellInfo? Spell(uint id)
    {
        foreach (var (element, ids) in WarSpellData.BoltLineIds)
        {
            var i = ids.ToList().IndexOf(id);
            if (i is >= 0 and < 7)
            {
                return WorldActionRig.Spell(id, SpellType.Projectile) with { Name = element + " " + (i + 1), Power = SpellPlan.WarLinePowers[i], School = MagicSchool.WarMagic };
            }
        }

        return FireShapes.SelectMany(l => l.Spells).FirstOrDefault(s => s.Id == id) is { } shape
            ? WorldActionRig.Spell(id, SpellType.Projectile) with { Name = shape.Name, Power = shape.Power, School = MagicSchool.WarMagic }
            : null;
    }

    private static bool Known(uint id) => Spell(id) is not null;

    [Theory]
    [InlineData(5, -1, 4)]
    [InlineData(5, 0, 5)]
    [InlineData(6, -1, 5)]
    [InlineData(6, 0, 6)]
    [InlineData(7, -1, 6)]
    [InlineData(7, 0, 7)]
    public void The_cap_is_the_highest_level_cast_at_the_plan_chance(int level, int fromBar, int cap)
    {
        Assert.Equal(cap, WarCap.LiveCap((uint)(Bar(level) + fromBar)));
    }

    [Fact]
    public void The_cap_matches_the_client_s_own_log_at_level_40()
    {
        // The client's ladder line on a live run at character level 40: "ladder: bolt: fire Flame Bolt plan=4-5 live=5 skill=287 ... plan_chance=0.95 cap=5".
        Assert.Equal(5, WarCap.LiveCap(287));
    }

    [Fact]
    public void The_cap_never_passes_the_fight_s_last_level()
    {
        Assert.Equal(FightScenario.Levels, WarCap.LiveCap(Bar(SpellPlan.WarLinePowers.Count) + 100));
    }

    /// <summary>
    /// The line is the one that hits the creature hardest (a tie to fire); the fire line brings its shapes under the cap and never an arc; any other line is the bolt alone; <c>--element</c> forces its line, and fire's shapes
    /// come with it.
    /// </summary>
    [Theory]
    [InlineData(RisenSoldier, null, 6, "fire", true)] // fire and slash both whole: the tie goes to fire
    [InlineData(RisenSoldier, null, 5, "fire", true)]
    [InlineData(NubilousGolem, null, 6, "electric", false)] // fire 0: the lightning line, the bolt alone
    [InlineData(NubilousGolem, "cold", 6, "cold", false)]
    [InlineData(NubilousGolem, "fire", 6, "fire", true)]
    public void The_line_and_its_shapes_are_the_fight_s(uint wcid, string? element, int barLevel, string line, bool shapes)
    {
        var skill = Bar(barLevel);
        var cap = WarCap.LiveCap(skill);

        var live = WarCap.LiveSpells(wcid, Spell, Known, skill, element, null);

        Assert.Equal(line, live.Line?.Element);
        Assert.Equal(WarSpellData.BoltLineIds[line][cap - 1], live.Spells[0]);
        var rest = live.Spells.Skip(1).ToList();
        if (!shapes)
        {
            Assert.Empty(rest);
            return;
        }

        Assert.NotEmpty(rest);
        Assert.All(rest, id => Assert.Contains(FireShapes, l => l.Spells.Any(s => s.Id == id)));
        Assert.All(rest, id => Assert.True(WarSpellData.TryGet(id, out var row) && row.Kind != WarKind.Arc && row.Level <= cap && GearCasts.Chance(skill, Spell(id)!.Power) >= WarCap.PlanChance));
        Assert.Contains(ArenaProfile.Lines.Single(l => l.Name == "Flame Streak").Spells[cap - 1].Id, rest); // the streak at the bolt's level
        Assert.Contains(live.LeftOut, l => l.StartsWith("Flame Arc", StringComparison.Ordinal));
    }

    /// <summary>A tie between lines goes to the line in hand (<c>--in-hand</c>, the client's <c>current</c>), else to fire, else to the table's order; a line in hand that hits it less loses.</summary>
    [Theory]
    [InlineData(ArmoredTusker, null, "fire")] // fire 1 and pierce 1
    [InlineData(ArmoredTusker, "pierce", "pierce")]
    [InlineData(ArmoredTusker, "cold", "fire")] // cold 0.75: no tie
    [InlineData(OlthoiSoldier, null, "bludgeon")] // pierce 1 and bludgeon 1, no fire tie: the table's order
    [InlineData(OlthoiSoldier, "pierce", "pierce")]
    public void A_tie_goes_to_the_line_in_hand(uint wcid, string? inHand, string line)
    {
        var live = WarCap.LiveSpells(wcid, Spell, Known, Bar(6), null, null, inHand);

        Assert.Equal(line, live.Line?.Element);
    }

    [Fact]
    public void Nothing_under_the_cap_s_chance_is_no_pick()
    {
        var live = WarCap.LiveSpells(RisenSoldier, Spell, Known, 0, null, null);

        Assert.Null(live.Line);
        Assert.Empty(live.Spells);
    }

    [Fact]
    public void An_unknown_element_is_refused_by_name()
    {
        var refusal = Assert.Throws<ArgumentException>(() => WarCap.LiveSpells(RisenSoldier, Spell, Known, Bar(6), "holy", null));
        var inHand = Assert.Throws<ArgumentException>(() => WarCap.LiveSpells(RisenSoldier, Spell, Known, Bar(6), null, null, "holy"));

        Assert.Contains("pierce", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("'holy'", inHand.Message, StringComparison.Ordinal);
    }
}
