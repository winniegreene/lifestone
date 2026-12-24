using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The buff plan's burns of the full formula (<see cref="BurnPlan"/>, docs/session.md section 194.1). The live fault it answers: a fresh mage without the Foci of Artifice learned Aura of Hermetic Link Self III, whose full
/// formula burns a Mandrake; the line was kept at 1, two passes at home burned it, and at 0 the trip line sent her home after 23 s of fighting (cache/m6/sprint/run-fresh/one-window.log, 20:03 to 20:22:23 UTC).
/// </summary>
public sealed class BurnPlanTests
{
    internal const string Account = "test";
    internal const uint CopperScarabId = 3;
    internal const uint MandrakeId = 8;
    internal const uint MandrakeWcid = 775;

    internal static IBuffProfile Her => BuffProfiles.Climber;

    /// <summary>The level III spell of <paramref name="line"/>, of its profile's id, power and duration, on a formula of a Copper Scarab and a Mandrake.</summary>
    internal static SpellInfo LevelThree(string line) => AtLevel(line, 3);

    /// <summary>As <see cref="LevelThree"/>, of another level.</summary>
    internal static SpellInfo AtLevel(string line, int level)
    {
        var spell = Her.LineNamed(line)!.Spells[level - 1];
        return WorldActionRig.Spell(spell.Id, SpellType.Enchantment) with
        {
            Name = spell.Name,
            School = Her.LineNamed(line)!.School,
            Power = spell.Power,
            Duration = spell.DurationSeconds,
            Formula = [CopperScarabId, MandrakeId],
            FormulaVersion = 1,
        };
    }

    /// <summary>The plan of a book holding <paramref name="spell"/> alone, with no focus of its school, at a skill every level reaches.</summary>
    internal static BurnPlan PlanOf(SpellInfo spell, IReadOnlySet<string>? gates = null, IReadOnlyCollection<uint>? fight = null, double margin = BuffOptions.DefaultRebuffMarginSeconds) =>
        BurnPlan.Read(new BurnPlanInput(Her, new Dictionary<uint, SpellInfo> { [spell.Id] = spell }, id => id == spell.Id, _ => false, Account, _ => 400, 0.75, gates ?? new HashSet<string>(), fight ?? [], margin));

    [Fact]
    public void A_buff_of_a_school_without_its_focus_keeps_every_planned_cast_of_its_full_formula_until_the_next_planned_trip()
    {
        var link = LevelThree("Hermetic Link");
        var slots = AccountFormula.Counts(link, holdsFocus: false, Account);
        Assert.True(slots.ContainsKey(MandrakeId), "the account's full formula keeps the herb slot");

        var plan = PlanOf(link);

        // One cast at the pass that starts the stretch, then one each (duration - the field's 300 s margin) of the owner's 75 minutes: 1800 s at level III (the profile's pin of the SpellTable) gives 1 + 4500 / 1500.
        var casts = BurnPlan.CastsPerCycle(link.Duration, BuffOptions.DefaultRebuffMarginSeconds, PackBudgetRule.SupplyMinutes);
        Assert.Equal(1 + (int)Math.Floor(PackBudgetRule.SupplyMinutes * 60 / (link.Duration - BuffOptions.DefaultRebuffMarginSeconds)), casts);
        var mandrake = plan.Components[MandrakeWcid];
        Assert.Equal(slots[MandrakeId] * casts, mandrake.Floor);
        Assert.True(mandrake.SkipOnly); // a herb (the account's formula alone) that only the wand's line burns
        Assert.Equal(new[] { "Hermetic Link" }, mandrake.SkippableLines);
        Assert.False(plan.SkipOnly(686)); // the Copper Scarab: a foci slot, which a bolt's formula burns too
        Assert.Equal(slots[CopperScarabId] * casts, plan.FloorOf(686));

        var held = BurnPlan.Read(new BurnPlanInput(Her, new Dictionary<uint, SpellInfo> { [link.Id] = link }, id => id == link.Id, school => school == MagicSchool.ItemEnchantment, Account, _ => 400, 0.75, new HashSet<string>(), [], BuffOptions.DefaultRebuffMarginSeconds));
        Assert.Empty(held.Components); // the Foci of Artifice held: the foci formula, no herb
    }

    [Fact]
    public void A_gate_line_a_protection_and_a_fight_spell_make_a_component_needed_and_a_line_her_skill_misses_burns_nothing()
    {
        var link = LevelThree("Hermetic Link");
        Assert.False(PlanOf(link, gates: new HashSet<string> { "Hermetic Link" }).SkipOnly(MandrakeWcid));
        Assert.Equal(BurnUse.Needed, PlanOf(link, gates: new HashSet<string> { "Hermetic Link" }).Components[MandrakeWcid].Lines.Single().Use);

        var impen = LevelThree("Impenetrability"); // an armour line: the protections the fight reads (ArenaProfile.RefreshGroupOf)
        Assert.Equal(BurnUse.Needed, PlanOf(impen).Components[MandrakeWcid].Lines.Single().Use);

        var debuff = WorldActionRig.Spell(900_001, SpellType.Enchantment) with { School = MagicSchool.ItemEnchantment, Formula = [CopperScarabId, MandrakeId], FormulaVersion = 1 };
        var both = BurnPlan.Read(new BurnPlanInput(Her, new Dictionary<uint, SpellInfo> { [link.Id] = link, [debuff.Id] = debuff }, _ => true, _ => false, Account, _ => 400, 0.75, new HashSet<string>(), [debuff.Id], BuffOptions.DefaultRebuffMarginSeconds));
        Assert.False(both.SkipOnly(MandrakeWcid));
        Assert.Equal(PlanOf(link).FloorOf(MandrakeWcid), both.FloorOf(MandrakeWcid)); // the fight's casts are the measure's, not the floor's

        var weak = BurnPlan.Read(new BurnPlanInput(Her, new Dictionary<uint, SpellInfo> { [link.Id] = link }, id => id == link.Id, _ => false, Account, _ => 0, 0.75, new HashSet<string>(), [], BuffOptions.DefaultRebuffMarginSeconds));
        Assert.Empty(weak.Components); // no level her skill casts at the bar: the pass casts none of it
    }

    [Fact]
    public void With_no_account_name_the_plan_names_its_unknown_and_burns_nothing_on_a_guess()
    {
        var link = LevelThree("Hermetic Link");
        var plan = BurnPlan.Read(new BurnPlanInput(Her, new Dictionary<uint, SpellInfo> { [link.Id] = link }, id => id == link.Id, _ => false, null, _ => 400, 0.75, new HashSet<string>(), [], BuffOptions.DefaultRebuffMarginSeconds));

        Assert.Empty(plan.Components);
        Assert.StartsWith("TODO(m6-burn-plan-account)", plan.Unknown, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1800, 4)] // levels I to V: 1 + floor(4500 / 1500)
    [InlineData(2700, 2)] // level VI: 1 + floor(4500 / 2400)
    [InlineData(5400, 1)] // level VIII: no renewal inside the stretch
    [InlineData(0, 1)] // no duration: cast once
    public void The_casts_before_the_next_planned_trip_follow_the_duration(double duration, int casts) =>
        Assert.Equal(casts, BurnPlan.CastsPerCycle(duration, BuffOptions.DefaultRebuffMarginSeconds, PackBudgetRule.SupplyMinutes));

    [Fact]
    public void A_scroll_learned_on_the_full_formula_buys_the_stretchs_casts_and_on_the_foci_formula_two_passes()
    {
        var link = LevelThree("Hermetic Link");
        Assert.Equal(BurnPlan.CastsPerCycle(link.Duration, BuffOptions.DefaultRebuffMarginSeconds, PackBudgetRule.SupplyMinutes), ScrollSupply.PassesOf(link, holdsFocus: false, BuffOptions.DefaultRebuffMarginSeconds));
        Assert.Equal(ScrollSupply.Passes, ScrollSupply.PassesOf(link, holdsFocus: true, BuffOptions.DefaultRebuffMarginSeconds));
        Assert.Equal(ScrollSupply.Passes, ScrollSupply.PassesOf(link with { Duration = 0 }, holdsFocus: false, BuffOptions.DefaultRebuffMarginSeconds));
    }

    /// <summary>
    /// The run's re-buff margin (<c>--buff-rebuff-margin-s</c>) sets the casts a stretch schedules, through both of its readers: the plan's floor and the scroll's passes. Level III lasts 1800 s (the profile's pin of the SpellTable) and the
    /// stretch is 75 minutes: a 300 s margin renews every 1500 s (1 + 4500 / 1500 = 4 casts), a 900 s margin every 900 s (1 + 4500 / 900 = 6).
    /// </summary>
    [Fact]
    public void The_runs_rebuff_margin_sets_the_casts_of_the_plan_and_of_the_scrolls_passes()
    {
        var link = LevelThree("Hermetic Link");
        const double Wide = 900;
        var slots = AccountFormula.Counts(link, holdsFocus: false, Account)[MandrakeId];

        Assert.Equal(4, BurnPlan.CastsPerCycle(link.Duration, BuffOptions.DefaultRebuffMarginSeconds, PackBudgetRule.SupplyMinutes));
        Assert.Equal(slots * 4, PlanOf(link).Components[MandrakeWcid].Floor);
        Assert.Equal(slots * 6, PlanOf(link, margin: Wide).Components[MandrakeWcid].Floor);

        Assert.Equal(4, ScrollSupply.PassesOf(link, holdsFocus: false, BuffOptions.DefaultRebuffMarginSeconds));
        Assert.Equal(6, ScrollSupply.PassesOf(link, holdsFocus: false, Wide));
    }

    [Fact]
    public void The_player_sentence_names_the_component_and_the_buffs_and_holds_no_jargon()
    {
        var one = AutopilotPlain.SkipsUntilTrip("Mandrake", ["Hermetic Link"]);
        var two = AutopilotPlain.SkipsUntilTrip("Mandrake", ["Hermetic Link", "Defender"]);

        Assert.Equal("Out of Mandrakes, which only Hermetic Link uses: going on without it until her next trip home.", one);
        Assert.Equal("Out of Mandrakes, which only Hermetic Link and Defender use: going on without them until her next trip home.", two);
        Assert.Null(AutopilotPlain.Jargon(one));
        Assert.Null(AutopilotPlain.Jargon(two));
    }
}
