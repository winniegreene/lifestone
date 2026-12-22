using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The one read of "does she hold a level of this line that serves the plan" (<see cref="ScrivenerLearnPlan.HeldLevel{T}"/>), over the levels the shops sell, read alike by the plan's need, its first scrolls, the bootstrap, the walk and
/// the gates (docs/session.md section 68).
/// </summary>
public sealed class HeldLevelTests
{
    private const string Barracks = "tusker-barracks";

    private static Ladder L => LadderLoader.WarMage;

    private static ScrivenerCatalog C => ScrivenerCatalog.Default;

    /// <summary>A level's spell id from the whole shop (the catalog lists the self lines to IV; the scriveners sell V and VI).</summary>
    private static uint Id(string line, int level) => C.Stock.LineSpells(line).Single(s => s.Level == level).SpellId;

    /// <summary>
    /// Qwinnie at the cut-over of sprint r5 (cache/m6/sprint/run-fresh-m6r5/one-window.log, 2026-12-07T05:06:39 UTC): level 61, Focus and Self 217 (the xp line at 05:06:39.561), skills whose standing reads are the plan's at 05:23:24
    /// (Creature Enchantment 294, Life Magic 333, Item Enchantment 287, War Magic 342): Creature 252, Life 281, War 300 and Item 235 before her buffs.
    /// </summary>
    private static PlayerQualities Qwinnie()
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Ints[PlayerQualities.LevelProperty] = 61;
        q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 117, 100, 0);
        q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 117, 100, 0);
        foreach (var (skill, value) in new[] { (MageTemplate.CreatureEnchantment, 252), (MageTemplate.LifeMagic, 281), (MageTemplate.WarMagic, 300), (MageTemplate.ItemEnchantment, 235) })
        {
            q.Skills[skill] = new SkillDesc(skill, (ushort)(value - 109), 1, 2u, 0, 0u, 0, 0); // (217 + 217) / 4 = 109 of it is the formula's
        }

        return q;
    }

    /// <summary>
    /// Her book's levels of the lines r5's two trips bought scrolls of, as the log's learn lines read them (2026-12-06), with Creature Enchantment Mastery Self IV and the masteries the plan read as known at 05:23:24; the 12 scrolls
    /// bought at 05:24:18 to 05:24:30 and 05:42:31 to 05:42:48 are not in it.
    /// </summary>
    private static Spellbook R5Book()
    {
        var book = new Spellbook { IsKnown = true };
        foreach (var (line, levels) in new (string, int[])[]
        {
            ("Focus Self", [4, 5, 6]), ("Willpower Self", [4, 5, 6]), ("Life Magic Mastery Self", [4, 5, 6]), ("Armor Self", [3, 6]), ("Bludgeoning Protection Self", [6]), ("Regeneration Self", [6]), ("Rejuvenation Self", [6]),
            ("Endurance Self", [6]), ("Strength Self", [6]), ("Quickness Self", [6]), ("Coordination Self", [6]), ("Invulnerability Self", [1, 6]), ("Creature Enchantment Mastery Self", [4]), ("War Magic Mastery Self", [4]),
            ("Item Enchantment Mastery Self", [6]),
        })
        {
            foreach (var level in levels)
            {
                book.Learn(Id(line, level));
            }
        }

        return book;
    }

    /// <summary>The plan at the cut-over: the bot's cover off (no profile covers her lines), so the first scrolls are goals again.</summary>
    private static IReadOnlyList<LearnNeed> PlanAtCutOver(Spellbook book) =>
        ScrivenerLearnPlan.Needs(GroundCatalog.Get(Barracks), ScrivenerLearnPlan.RungOf(L, Barracks, 61, climber: true)!, L.PlanCastChance, Qwinnie(), book, C, L);

    [Fact]
    public void The_cut_over_state_reads_her_standing_skills_as_the_trip_did()
    {
        var standing = ScrivenerLearnPlan.Standing(Qwinnie(), R5Book(), C, L)!;

        Assert.Equal((294u, 333u, 287u, 342u), (standing.Creature, standing.Life, standing.Item, standing.War)); // "CreatureEnchantment skill 294 (standing)", "LifeMagic skill 333", "ItemEnchantment skill 287", "WarMagic skill 342", 05:23:24
        Assert.Equal((6, 6, 4), (standing.Focus, standing.Willpower, standing.CreatureMastery));
    }

    /// <summary>
    /// r5, 05:06:39 to 05:42:48: with the cover off, the first scrolls read missing by their exact level and the catalog's IV was the cap of every other self line, so two trips (called 05:21:47 and 05:39:57) bought these 12 scrolls,
    /// each under a level she held and cast at the bar, while the gate read the same lines "learned". Each row: the line, the level bought, the plan's target, and the held level that serves it.
    /// </summary>
    [Theory]
    [InlineData("Focus Self", 2, 6, 6)] // a first scroll; the gate: "Focus Self II learned: met (in the book)"; the catalog sells it to VI
    [InlineData("Willpower Self", 2, 6, 6)]
    [InlineData("Life Magic Mastery Self", 3, 6, 6)]
    [InlineData("Armor Self", 4, 6, 6)]
    [InlineData("Bludgeoning Protection Self", 4, 6, 6)]
    [InlineData("Regeneration Self", 4, 4, 6)] // saved for the first scrolls, then the second trip's call: "learn Regeneration Self IV"
    [InlineData("Rejuvenation Self", 4, 4, 6)]
    [InlineData("Endurance Self", 4, 4, 6)]
    [InlineData("Strength Self", 4, 4, 6)]
    [InlineData("Quickness Self", 4, 4, 6)]
    [InlineData("Coordination Self", 4, 4, 6)]
    [InlineData("Invulnerability Self", 4, 4, 6)]
    public void At_the_r5_cut_over_a_level_she_holds_and_casts_serves_the_line_and_the_gate_and_the_plan_agree(string line, int bought, int target, int held)
    {
        var book = R5Book();
        var needs = PlanAtCutOver(book);

        var mine = needs.Where(n => n.Line.Name == line).ToList();
        if (mine.Count == 0)
        {
            Assert.Contains(line, BuffReach.Bootstrap); // a bootstrap line climbs by its steps, and a step the book holds asks nothing
            Assert.Equal(target, ScrivenerLearnPlan.Standing(Qwinnie(), book, C, L)!.LevelOf(line));
            Assert.True(RungGateRule.BookKnows(BuffProfiles.Climber, book.Knows)(line, bought));
            return;
        }

        var need = Assert.Single(mine); // no first scroll of the line stands beside the plan's own need
        Assert.Equal((LearnNeedKind.Known, target), (need.Kind, need.Target));
        Assert.EndsWith(held == target ? ": the book holds it" : $": the book holds level {ScrivenerLearnPlan.Numeral(held)}, over it and at the plan's chance: no lower level is bought", need.Why, StringComparison.Ordinal);
        Assert.DoesNotContain(needs, n => n.Kind == LearnNeedKind.Saving);
        Assert.True(RungGateRule.BookKnows(BuffProfiles.Climber, book.Knows)(line, bought)); // the gate's answer for the level bought: learned, as the plan's
    }

    /// <summary>
    /// The top a held level may stand at (M6 1 fix 1-R3). Over the shop's levels a held V or VI of a line the catalog lists to IV is read; one she does not cast at the bar never stands in. For the bootstrap the top is the level her own
    /// pass climbs to over her book: a lone Focus Self VI her pass never reaches does not serve.
    /// </summary>
    [Theory]
    [InlineData("Endurance Self", 5, LearnNeedKind.Known)] // V over the target IV, at the bar on 294
    [InlineData("Regeneration Self", 5, LearnNeedKind.Known)]
    public void A_held_level_over_the_catalogs_IV_that_she_casts_at_the_bar_serves_the_line(string line, int level, LearnNeedKind kind)
    {
        var book = new Spellbook { IsKnown = true };
        foreach (var other in new[] { "Willpower Self", "Creature Enchantment Mastery Self", "Life Magic Mastery Self" })
        {
            book.Learn(Id(other, 4));
        }

        book.Learn(Id("Willpower Self", 6));
        book.Learn(Id(line, level));

        var need = PlanAtCutOver(book).Single(n => n.Line.Name == line);

        Assert.Equal((kind, 4), (need.Kind, need.Target));
    }

    [Fact]
    public void Leaving_Koji_with_renewable_VII_buffs_does_not_call_her_home_to_buy_lower_scrolls()
    {
        // Qwinnie's level 66 save 0000726 and the 00:42 UTC shopping plan on 2026-12-22.
        // All three bootstrap lines held VI and VII. Armor held I, III and VII. Creature was 248 cold.
        var q = Qwinnie();
        q.Ints[PlayerQualities.LevelProperty] = 66;
        q.Skills[MageTemplate.CreatureEnchantment] = new SkillDesc(MageTemplate.CreatureEnchantment, 139, 1, 2u, 0, 0u, 0, 0);
        var book = new Spellbook { IsKnown = true };
        string[] lines = [.. BuffReach.Bootstrap, "Armor Self", "Life Magic Mastery Self", "Quickness Self", "Invulnerability Self"];
        foreach (var name in lines)
        {
            book.Learn(BuffProfiles.Climber.LineNamed(name)!.Spells[6].Id);
        }

        foreach (var name in BuffReach.Bootstrap)
        {
            book.Learn(Id(name, 6));
        }

        book.Learn(Id("Life Magic Mastery Self", 6));
        book.Learn(Id("Bludgeoning Protection Self", 6));
        book.Learn(Id("Mana Renewal Self", 4));
        book.Learn(Id("Armor Self", 1));
        book.Learn(Id("Armor Self", 3));
        // Her level VII spells plus the cantrips on her equipment. Self and Other versions share a family.
        static EnchantmentDesc Buff(ushort id, ushort category, uint kind, uint stat, float boost) =>
            new(id, 1, category, 0, 300, 0, 3600, 1, 0, 0, 0, kind, stat, boost, 0, EnchantmentBucket.Additive);
        q.Enchantments = [
            Buff(2066, 9, 33591297, MageTemplate.Focus, 40),
            Buff(2090, 11, 33591297, MageTemplate.Self, 40),
            Buff(2577, 271, 33591297, MageTemplate.Self, 15),
            Buff(2214, 43, 33591312, MageTemplate.CreatureEnchantment, 40),
            Buff(2507, 251, 33591312, MageTemplate.CreatureEnchantment, 15),
            Buff(2266, 47, 33591312, MageTemplate.LifeMagic, 40),
            Buff(2052, 115, 33595520, 0, 225),
        ];

        IReadOnlyList<LearnNeed> Read() => ScrivenerLearnPlan.Needs(GroundCatalog.Get(Barracks), ScrivenerLearnPlan.RungOf(L, Barracks, 66, climber: true)!, L.PlanCastChance, q, book, C, L);
        var needs = Read();
        Assert.Contains(needs, n => n.Line.Name == "Armor Self" && n.Kind == LearnNeedKind.Known);
        Assert.Contains(needs, n => n is { Kind: LearnNeedKind.OffHome, Spell.Name: "Mana Renewal Self VI" });
        Assert.DoesNotContain(needs, n => lines.Contains(n.Line.Name) && n.Kind is LearnNeedKind.Due or LearnNeedKind.OffHome or LearnNeedKind.Saving);
        Assert.DoesNotContain(needs, n => n.Kind == LearnNeedKind.Saving);

        // If the buffs drop, a lower level can be necessary for a cold start.
        q.Enchantments = [];
        Assert.Contains(Read(), n => n is { Kind: LearnNeedKind.Due, Spell.Name: "Focus Self II" });
    }

    [Fact]
    public void A_held_level_her_pass_does_not_reach_or_cast_at_the_bar_never_hides_the_plans_own_level()
    {
        // A lone Focus Self VI: on her raw Creature Enchantment 252 it is under the bar 0.75 and nothing lifts the skill, so the pass never casts it; the plan's skill (304 with the catalog's V and VI it would buy) casts it, so the bootstrap's top
        // is the pass's own: the first scroll Focus Self II is still due
        var lone = new Spellbook { IsKnown = true };
        lone.Learn(Id("Focus Self", 6));
        var plan = PlanAtCutOver(lone);
        Assert.Contains(plan, n => n is { Kind: LearnNeedKind.Due, Spell.Name: "Focus Self II" });
        Assert.Contains("CreatureEnchantment skill 304 (standing)", plan.Where(n => n.Line.Name == "Focus Self" && n.Spell is not null).MaxBy(n => n.Spell!.Level)!.Why, StringComparison.Ordinal); // the plan's walk over the catalog, now to VI

        // A Strength Self VI at a Creature Enchantment that casts only IV at the bar: IV is bought
        var q = Qwinnie();
        q.Skills[MageTemplate.CreatureEnchantment] = new SkillDesc(MageTemplate.CreatureEnchantment, 60, 1, 2u, 0, 0u, 0, 0);
        var book = new Spellbook { IsKnown = true };
        book.Learn(Id("Strength Self", 6));
        var need = ScrivenerLearnPlan.Needs(GroundCatalog.Get(Barracks), ScrivenerLearnPlan.RungOf(L, Barracks, 61, climber: true)!, L.PlanCastChance, q, book, C, L).Single(n => n.Line.Name == "Strength Self");
        Assert.NotEqual(LearnNeedKind.Known, need.Kind);
    }

    [Fact]
    public void Every_level_the_shops_sell_of_a_buff_line_the_plan_learns_has_its_power()
    {
        // The plan's catalog lists 14 lines to IV; their V and VI come from the shop, each with the climber's profile power (pinned against the SpellTable): none is left unjudged
        var rung = ScrivenerLearnPlan.RungOf(L, Barracks, 61, climber: true)!;
        foreach (var line in ScrivenerLearnPlan.LinesFor(rung, C).Where(l => ScrivenerLearnPlan.IsBuffLine(l.Kind)))
        {
            var levels = ScrivenerLearnPlan.ShopLevels(C, line.Name);
            Assert.All(levels, l => Assert.NotNull(l.Power));
            Assert.True(levels.Count >= C.LineSpells(line.Name).Count, line.Name);
        }

        Assert.Equal([1u, 50u, 100u, 150u, 200u, 250u], ScrivenerLearnPlan.ShopLevels(C, "Focus Self").Select(l => l.Power!.Value));
    }
}
