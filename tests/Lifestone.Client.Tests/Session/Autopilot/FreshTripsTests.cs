using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Xunit;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 sprint, fresh-climb trips (docs/session.md section 194; sprint run 5, cache/m6/sprint/run5/step3-levelup.log, 2026-11-19 UTC):
/// <list type="bullet">
/// <item><c>m6-gate-learn-floor</c>: a gate due at her level that wants a line learned at a level her book lacks puts that level first in the plan (III where the plan's skill reads IV), tagged with the gate; before the burrow's band
/// it does nothing;</item>
/// <item><c>m6-gate-get</c>: the run's first check on the Abode at 24 with Impenetrability and Bludgeon Bane learned but lapsed no longer walks her to the outskirts (18:22:32: <c>failed:rung-ground-mismatch:outskirts</c>); a line
/// never learned still holds her; a hold down from a rung's own ground is the ladder's move, never a wrong ground; the recast rule names the rule that failed;</item>
/// <item><c>m6-spare-burn</c>: a spare's keep stands one burn, or 75 minutes of her use, over its line;</item>
/// <item><c>m6-component-derived</c>: the passes' unstocked component gets its shopping line from the formulas' want, and an open shop that lists it buys it.</item>
/// </list>
/// </summary>
public sealed class FreshTripsTests
{
    private static Ladder L => LadderLoader.WarMage;

    private static readonly string[] Own = ["Impenetrability", "Bludgeon Bane"];

    /// <summary>Item Enchantment trained at <paramref name="itemRanks"/> ranks (current (100 + 100) / 4 + ranks), War Magic specialised at <paramref name="war"/> base.</summary>
    private static PlayerQualities Climber(int level, int itemRanks = 21, uint war = 400)
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Ints[PlayerQualities.LevelProperty] = level;
        q.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, (ushort)itemRanks, 1, 2u, 0, 0u, 0, 0);
        q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 0, 100, 0);
        q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 0, 100, 0);
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, (ushort)(war - 60), 1, 3u, 0, 10u, 0, 0);
        return q;
    }

    // ------------------------------------------------------------------------------------------------ m6-gate-learn-floor

    [Theory]
    [InlineData(10, "burrow", 3)] // the burrow gate (from 10) wants III learned: the plan's IV is tagged, its III the fallback
    [InlineData(9, null, null)] // under the burrow's band no gate is due: the plan's IV alone
    public void A_gate_due_at_her_level_tags_the_plans_line_and_keeps_its_own_level_as_the_fallback(int level, string? gate, int? fallback)
    {
        var ground = GroundCatalog.Get("holtburg-redoubt");
        var q = Climber(level, itemRanks: 120); // Item Enchantment 170: IV at the buff bar, as run 5's 15:21:39 plan read it
        var rung = ScrivenerLearnPlan.RungOf(L, ground.Key, level)!;
        var book = new Spellbook { IsKnown = true };
        var needs = ScrivenerLearnPlan.Needs(ground, rung, L.PlanCastChance, q, book, ScrivenerCatalog.Default, L);
        var untagged = ScrivenerLearnPlan.Needs(ground, rung, L.PlanCastChance, Climber(9, itemRanks: 120), book, ScrivenerCatalog.Default, L);

        foreach (var name in Own)
        {
            var need = needs.Single(n => n.Line.Name == name);
            Assert.Equal((LearnNeedKind.Due, 4), (need.Kind, need.Target)); // the plan's level never changes (ArmourBanesTests: IV at Holtburg)
            Assert.Equal((gate, fallback), (need.Gate, need.GateSpell?.Level));
        }

        Assert.Equal(untagged.Select(n => n.Line.Name), needs.Select(n => n.Line.Name)); // nor its order (BuffBootstrapPlanTests: the first scrolls' saving)
    }

    [Fact]
    public void A_gate_line_her_book_holds_at_or_over_the_gates_level_wants_nothing()
    {
        var catalog = ScrivenerCatalog.Default;
        var line = catalog.Line("Impenetrability")!;
        var book = new Spellbook { IsKnown = true };
        Assert.Equal(("burrow", 3), ScrivenerLearnPlan.GateWant(L, 10, catalog, line, book));

        book.Learn(catalog.LineSpells("Impenetrability").Single(s => s.Level == 4).SpellId); // a higher level meets the gate (RungGateRule.BookKnows)
        Assert.Null(ScrivenerLearnPlan.GateWant(L, 10, catalog, line, book));
    }

    // ------------------------------------------------------------------------------------------------ m6-gate-get

    /// <summary>Every gate line up at VII but her two armour lines, lapsed to nothing (run 5, 18:21:08 and 18:21:13 UTC: Impenetrability IV and Bludgeon Bane IV expired on the trip).</summary>
    private static RungBuffRead ArmourLapsed { get; } = new(line => Own.Contains(line) ? 0 : 7, _ => 7);

    private static RungAsk FirstCheck(Func<string, int, bool> book) =>
        new(24, null, Climber(24), book, ArmourLapsed) { RunGround = "tusker-abode", PlanWar = _ => 185u };

    [Fact]
    public void The_runs_first_check_on_the_Abode_at_24_holds_her_on_it_through_a_lapse_of_lines_she_has_learned()
    {
        var choice = RungOwner.Decide(L, FirstCheck(static (_, level) => level <= 6));

        Assert.Equal((LadderStepKind.Hunt, "abode"), (choice.Decision.Kind, choice.Decision.Rung?.Key));
        Assert.Equal("cave", choice.LapseUnheld); // the cave gate read shut on the lapse alone, and named
        Assert.Contains(choice.Gates, g => g.Gate.Rung == "cave" && g.Conditions.Any(c => c is { Name: "Impenetrability up", Met: false }));
        Assert.False(choice.Reason.StartsWith("gate-held:", StringComparison.Ordinal), choice.Reason);
    }

    [Fact]
    public void A_gate_line_she_never_learned_still_holds_her_and_a_hold_down_from_a_rungs_ground_is_the_ladders_move()
    {
        var choice = RungOwner.Decide(L, FirstCheck((line, level) => !Own.Contains(line) && level <= 6));

        Assert.Null(choice.LapseUnheld);
        Assert.StartsWith("gate-held:", choice.Reason, StringComparison.Ordinal);
        Assert.Equal(LadderStepKind.Moved, choice.Decision.Kind);
        Assert.True(AutopilotScenario.HeldDown(L, choice, "tusker-abode")); // from the Abode's own ground: the rung move stands, ok
        Assert.False(AutopilotScenario.HeldDown(L, choice, "low-b-belt")); // a ground no rung plays: M6 7 AW's mismatch stands
    }

    [Fact]
    public void A_lapse_is_a_lines_up_not_met_while_its_learned_is_met()
    {
        var gate = L.GateOf("cave")!;
        var q = Climber(24);
        var lapsed = RungGateRule.Check(gate, q, static (_, level) => level <= 6, ArmourLapsed.Active, ArmourLapsed.Reach);
        Assert.True(RungGateRule.LapseOnly(gate, lapsed));

        var unlearned = RungGateRule.Check(gate, q, (line, level) => !Own.Contains(line) && level <= 6, ArmourLapsed.Active, ArmourLapsed.Reach);
        Assert.False(RungGateRule.LapseOnly(gate, unlearned));

        var open = RungGateRule.Check(gate, q, static (_, level) => level <= 6, static _ => 7, static _ => 7);
        Assert.False(RungGateRule.LapseOnly(gate, open)); // nothing unmet: no lapse
    }

    /// <summary>
    /// The town visit that buys and reads a gate's scrolls opens it (docs/autopilot-rules.md, "One visit, planned for where she goes"): a line of the gate unlearned, or learned and down, is the visit's; anything else (a skill, a
    /// line the gate does not name) is not, and nothing unmet is no visit's either.
    /// </summary>
    [Fact]
    public void A_gate_held_only_by_its_lines_scrolls_and_casts_is_opened_by_the_visit_that_buys_them()
    {
        var gate = L.GateOf("cave")!;
        var q = Climber(24);
        var unlearned = RungGateRule.Check(gate, q, (line, level) => !Own.Contains(line) && level <= 6, ArmourLapsed.Active, ArmourLapsed.Reach);
        var lapsed = RungGateRule.Check(gate, q, static (_, level) => level <= 6, ArmourLapsed.Active, ArmourLapsed.Reach);
        var open = RungGateRule.Check(gate, q, static (_, level) => level <= 6, static _ => 7, static _ => 7);
        var other = (IReadOnlyList<GateCondition>)[.. open, new GateCondition("Creature Enchantment trained", false, "untrained")];

        Assert.Equal(
            (true, true, false, false),
            (RungGateRule.VisitOpens(gate, unlearned), RungGateRule.VisitOpens(gate, lapsed), RungGateRule.VisitOpens(gate, open), RungGateRule.VisitOpens(gate, other)));
        Assert.Contains(unlearned, c => !c.Met && c.Name.EndsWith(" learned", StringComparison.Ordinal)); // the visit's scrolls are what holds the first
    }

    [Fact]
    public void The_recast_rule_names_the_rule_that_failed()
    {
        var line = RungGateRule.LineOf(BuffProfiles.Climber, "Impenetrability");
        var spells = new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>();
        var book = new Spellbook { IsKnown = true };

        RungGateRule.RecastHerself(line, 0, 3, book, 500, 9, spells, out _, out var reach);
        RungGateRule.RecastHerself(line, 2, 3, book, 500, 9, spells, out _, out var under);
        RungGateRule.RecastHerself(line, 3, 3, book, 500, 9, spells, out _, out var notKnown);
        book.Learn(line.Spells[2].Id);
        var why = RungGateRule.RecastHerself(line, 3, 3, book, 500, 9, spells, out _, out var bar);

        Assert.Equal((GateRecastShort.Reach, GateRecastShort.Level, GateRecastShort.Book, GateRecastShort.Bar), (reach, under, notKnown, bar));
        Assert.Contains("on none of her spell bars", why, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------ m6-spare-burn

    [Fact]
    public void A_spare_stands_one_burn_or_75_minutes_of_her_use_over_its_line_and_no_other_line_moves()
    {
        var redTaper = new StockLine(1650, "Red Taper", 2, 2, 2);
        Assert.True(LogisticsCounters.IsSpare(redTaper));
        Assert.Equal(3, LogisticsCounters.SpareKeep(redTaper, 0, 0)); // one burn (ACE consumes one a burned slot)
        Assert.Equal(2 + (int)Math.Ceiling(PackBudgetRule.SupplyMinutes / 20), LogisticsCounters.SpareKeep(redTaper, 1, 20)); // one burned in 20 minutes
        Assert.Equal(3, LogisticsCounters.SpareKeep(redTaper, 1, 600)); // a rare burn: the one burn stands

        var prismatic = new StockLine(20631, "Prismatic Taper", 200, 60, 4);
        Assert.False(LogisticsCounters.IsSpare(prismatic));
        Assert.Equal(200, LogisticsCounters.SpareKeep(prismatic, 500, 20));

        var potion = new StockLine(379, "Mana Potion", 2, 2, 0); // no spell component: never a spare
        Assert.False(LogisticsCounters.IsSpare(potion));
        Assert.False(LogisticsCounters.IsSpare(new StockLine(1650, "Red Taper", 2, 0, 0))); // no line to fall under
    }

    // ------------------------------------------------------------------------------------------------ m6-component-derived

    [Fact]
    public void An_unstocked_component_gets_its_line_from_the_formulas_want_and_a_want_never_falls()
    {
        var line = ResupplyRun.DerivedLine("Stibnite", 4, "tusker-burrow", null)!;
        Assert.Equal(("Stibnite", 4), (line.Name, line.Want));
        Assert.Contains("m6-component-derived", line.Why, StringComparison.Ordinal);
        Assert.Null(ResupplyRun.DerivedLine("Stibnite", 4, "tusker-burrow", line)); // listed already at that count
        Assert.Null(ResupplyRun.DerivedLine("Stibnite", 2, "tusker-burrow", line)); // a lower want never lowers it
        Assert.Equal(6, ResupplyRun.DerivedLine("Stibnite", 6, "tusker-burrow", line)!.Want);
        Assert.Null(ResupplyRun.DerivedLine("Stibnite", 0, "tusker-burrow", null)); // nothing noted: nothing derived
    }

    [Fact]
    public void An_open_shop_that_lists_a_shopping_line_no_profile_vendor_sells_buys_it_there()
    {
        const uint stibnite = 761;
        const uint comfrey = 767;
        const uint hyssop = 774;
        var shopping = new Dictionary<uint, ComponentShoppingLine>
        {
            [stibnite] = new("Stibnite", 4, "derived"),
            [comfrey] = new("Comfrey", 2, "earlier trip"),
            [hyssop] = new("Hyssop", 2, "earlier trip"),
        };

        var here = ResupplyRun.ListedHere(shopping, w => w == comfrey, [], w => w is stibnite or comfrey or hyssop, w => w == hyssop ? 2 : 1);

        // Comfrey is the profile vendor's (the buy list buys it), Hyssop is held at its count: Stibnite alone, short 3
        Assert.Equal([(stibnite, 1)], here.Select(h => (h.Wcid, h.Held)));
        Assert.DoesNotContain(ResupplyRun.ListedHere(shopping, _ => false, [stibnite], _ => true, _ => 0), h => h.Wcid == stibnite); // on this visit's buys already
        Assert.Empty(ResupplyRun.ListedHere(shopping, _ => false, [], _ => false, _ => 0)); // no shop lists it: it stays on the list
    }
}
