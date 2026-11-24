using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M6 item 17 R2: the real bot's kit one step at a time (<see cref="BotKitSteps.Next"/>). The order is the experience, the raises in plan order, the spells, the items, the wear, its materials into its side pack and the allow-gives option;
/// each step is asked only while still needed, so a whole kit is only verified; a stat the description lacks or a skill the creation did not buy is a fault by name. The XpTable is the scripted tests' synthetic one
/// (<see cref="ScriptedMage.SyntheticTable"/>); the dats' numbers are <c>BotKitDatTests</c>'.
/// </summary>
public sealed class BotKitStepsTests
{
    private const uint Bot = 0x50000009;
    private const uint SidePack = 0x80000100;
    private static readonly XpTableData Xp = ScriptedMage.SyntheticTable();

    private static BotKitPlan Plan(params BotGrant[] items)
    {
        var classes = Enumerable.Repeat(HeadlessCharacter.UntrainedSkill, CharacterCreateIntent.RequiredSkillCount).ToArray();
        var (picks, left) = BotKit.Credits(50, _ => 6, _ => 16);
        IReadOnlyList<BotGrant> kit = items.Length > 0 ? items : [new(6003, 1, "worn", false), new(BotKit.PackWcid, 1, "its side pack", false), new(BuffBotWire.TaperWcid, 500, "Prismatic Taper", true)];
        return new BotKitPlan(BotKit.Intent("Koji the Enchanter", classes, picks), picks, left, BotKit.Raises(Xp), [2066, 2090, 2345], kit);
    }

    private static Dictionary<(BotRaiseKind, uint), BotStat> Stats(BotKitPlan plan, bool top) =>
        plan.Raises.ToDictionary(r => (r.Kind, r.Id), r => top ? new BotStat(r.Ranks, (uint)r.Xp, false) : new BotStat(0, 0, false));

    private static BotKitSnapshot Bare(BotKitPlan plan) => new(Bot, 0, Stats(plan, top: false), new HashSet<uint>(), [], 0);

    private static BotKitSnapshot Raised(BotKitPlan plan, params BotHeld[] held) => new(Bot, 0, Stats(plan, top: true), plan.Spells.ToHashSet(), held, 0);

    [Fact]
    public void A_bare_bot_first_asks_the_whole_experience_its_raises_cost()
    {
        var plan = Plan();
        var step = BotKitSteps.Next(plan, Xp, Bare(plan));
        Assert.Equal(BotKitStepKind.Xp, step.Kind);
        Assert.Equal(plan.Xp, step.Amount);
    }

    [Fact]
    public void With_the_experience_held_it_raises_in_plan_order_each_by_its_remaining_cost()
    {
        var plan = Plan();
        var bot = Bare(plan) with { AvailableXp = plan.Xp };
        var step = BotKitSteps.Next(plan, Xp, bot);
        Assert.Equal(BotKitStepKind.Raise, step.Kind);
        Assert.Same(plan.Raises[0], step.Raise);
        Assert.Equal(plan.Raises[0].Xp, step.Amount);

        // Focus done: Self is next, and only the rest of the experience is asked when some was spent.
        var stats = Stats(plan, top: false);
        stats[(plan.Raises[0].Kind, plan.Raises[0].Id)] = new BotStat(plan.Raises[0].Ranks, (uint)plan.Raises[0].Xp, false);
        var after = BotKitSteps.Next(plan, Xp, bot with { Stats = stats, AvailableXp = plan.Xp - plan.Raises[0].Xp });
        Assert.Same(plan.Raises[1], after.Raise);
        Assert.Equal(BotKitStepKind.Xp, BotKitSteps.Next(plan, Xp, bot with { Stats = stats, AvailableXp = 0 }).Kind);
    }

    [Fact]
    public void The_specialised_skills_are_priced_by_the_specialised_list()
    {
        var plan = Plan();
        var ce = plan.Raises.Single(r => r.Id == MageTemplate.CreatureEnchantment);
        var mc = plan.Raises.Single(r => r.Id == MageTemplate.ManaConversion);
        Assert.True(ce.Specialized);
        Assert.False(mc.Specialized);
        Assert.Equal((long)Xp.SpecializedSkillXpList[^1], (long)BotKitSteps.Target(ce).XpRemaining(Xp, 0));
        Assert.Equal((long)Xp.TrainedSkillXpList[^1], (long)BotKitSteps.Target(mc).XpRemaining(Xp, 0));
    }

    [Fact]
    public void Raised_it_learns_the_spells_it_does_not_know()
    {
        var plan = Plan();
        var bot = Raised(plan) with { Known = new HashSet<uint> { 2066 } };
        var step = BotKitSteps.Next(plan, Xp, bot);
        Assert.Equal(BotKitStepKind.Learn, step.Kind);
        Assert.Equal([2090u, 2345u], step.Spells);
    }

    [Fact]
    public void Then_each_item_line_is_asked_to_its_count()
    {
        var plan = Plan();
        var first = BotKitSteps.Next(plan, Xp, Raised(plan));
        Assert.Equal((BotKitStepKind.Spawn, 6003u, 1L), (first.Kind, first.Wcid, first.Amount));

        var some = Raised(plan, new BotHeld(0x80000001, 6003, 1, false, Bot, 0x200), new BotHeld(SidePack, BotKit.PackWcid, 1, false, Bot, 0, SidePack: true), new BotHeld(0x80000003, BuffBotWire.TaperWcid, 200, false, Bot, 0));
        var taper = BotKitSteps.Next(plan, Xp, some);
        Assert.Equal((BotKitStepKind.Spawn, BuffBotWire.TaperWcid, 300L), (taper.Kind, taper.Wcid, taper.Amount));
    }

    [Fact]
    public void A_top_up_is_merged_onto_its_stack_in_the_side_pack_not_moved_into_a_new_slot()
    {
        var plan = Plan();
        var topUp = Raised(
            plan,
            new BotHeld(0x80000001, 6003, 1, true, 0, 0x200),
            new BotHeld(SidePack, BotKit.PackWcid, 1, false, Bot, 0, SidePack: true),
            new BotHeld(0x80000003, BuffBotWire.TaperWcid, 3, false, SidePack, 0, MaxStack: 1000),
            new BotHeld(0x80000004, BuffBotWire.TaperWcid, 497, false, Bot, 0, MaxStack: 1000));
        var merge = BotKitSteps.Next(plan, Xp, topUp);
        Assert.Equal((BotKitStepKind.Merge, 0x80000004u, 0x80000003u, 497L), (merge.Kind, merge.Item, merge.Container, merge.Amount));

        var full = topUp with { Held = [topUp.Held[0], topUp.Held[1], topUp.Held[2] with { Stack = 1000 }, topUp.Held[3]] };
        var move = BotKitSteps.Next(plan, Xp, full);
        Assert.Equal((BotKitStepKind.Pack, 0x80000004u, SidePack), (move.Kind, move.Item, move.Container));
    }

    [Fact]
    public void Then_it_wears_its_armour_and_moves_its_materials_into_the_side_pack()
    {
        var plan = Plan();
        var unworn = Raised(plan, new BotHeld(0x80000001, 6003, 1, false, Bot, 0x200), new BotHeld(SidePack, BotKit.PackWcid, 1, false, Bot, 0, SidePack: true), new BotHeld(0x80000003, BuffBotWire.TaperWcid, 500, false, Bot, 0));
        var wear = BotKitSteps.Next(plan, Xp, unworn);
        Assert.Equal((BotKitStepKind.Wield, 0x80000001u, 0x200u), (wear.Kind, wear.Item, wear.Mask));

        var worn = unworn with { Held = [new BotHeld(0x80000001, 6003, 1, true, 0, 0x200), unworn.Held[1], unworn.Held[2]] };
        var move = BotKitSteps.Next(plan, Xp, worn);
        Assert.Equal((BotKitStepKind.Pack, 0x80000003u, SidePack), (move.Kind, move.Item, move.Container));

        var packed = worn with { Held = [worn.Held[0], worn.Held[1], new BotHeld(0x80000003, BuffBotWire.TaperWcid, 500, false, SidePack, 0)] };
        var give = BotKitSteps.Next(plan, Xp, packed);
        Assert.Equal(BotKitStepKind.AllowGive, give.Kind);
        Assert.Equal(BotKitSteps.AllowGiveOption, give.Mask & BotKitSteps.AllowGiveOption);

        Assert.Equal(BotKitStepKind.Done, BotKitSteps.Next(plan, Xp, packed with { Options1 = 0x1 | BotKitSteps.AllowGiveOption }).Kind);
    }

    [Fact]
    public void Everything_else_in_the_main_pack_goes_to_the_side_pack_but_a_banked_piece_and_another_side_pack()
    {
        // The first live kit (2026-11-22): the creation's letter, training wand and the like sat in the main pack, the bank's slots. They go to the side pack; a banked piece and the creation's Sack stay.
        var plan = Plan();
        const uint Letter = 0x80000004, Banked = 0x80000005, Sack = 0x80000006;
        var bot = Raised(
            plan,
            new BotHeld(0x80000001, 6003, 1, true, 0, 0x200),
            new BotHeld(SidePack, BotKit.PackWcid, 1, false, Bot, 0, SidePack: true),
            new BotHeld(0x80000003, BuffBotWire.TaperWcid, 500, false, SidePack, 0),
            new BotHeld(Sack, 166, 1, false, Bot, 0, SidePack: true),
            new BotHeld(Banked, 2367, 1, false, Bot, 0),
            new BotHeld(Letter, 30985, 1, false, Bot, 0)) with { Banked = new HashSet<uint> { Banked } };
        var move = BotKitSteps.Next(plan, Xp, bot);
        Assert.Equal((BotKitStepKind.Pack, Letter, SidePack), (move.Kind, move.Item, move.Container));
        Assert.Contains("not banked", move.Label, StringComparison.Ordinal);

        var packed = bot with { Held = [.. bot.Held.Where(h => h.Guid != Letter), new BotHeld(Letter, 30985, 1, false, SidePack, 0)] };
        Assert.Equal(BotKitStepKind.AllowGive, BotKitSteps.Next(plan, Xp, packed).Kind);

        // A Pack the read model does not show as a side pack is no place for its materials: a fault by name, never a move into itself.
        var notASidePack = bot with { Held = [.. bot.Held.Where(h => h.Guid != SidePack), new BotHeld(SidePack, BotKit.PackWcid, 1, false, Bot, 0)] };
        var fault = BotKitSteps.Next(plan, Xp, notASidePack);
        Assert.Equal(BotKitStepKind.Fault, fault.Kind);
        Assert.Contains("side pack", fault.Label, StringComparison.Ordinal);
    }

    [Fact]
    public void A_piece_with_no_place_to_be_worn_and_a_missing_or_unbought_stat_are_faults_by_name()
    {
        var plan = Plan();
        var noPlace = Raised(plan, new BotHeld(0x80000001, 6003, 1, false, Bot, 0), new BotHeld(SidePack, BotKit.PackWcid, 1, false, Bot, 0, SidePack: true), new BotHeld(0x80000003, BuffBotWire.TaperWcid, 500, false, SidePack, 0));
        Assert.Equal(BotKitStepKind.Fault, BotKitSteps.Next(plan, Xp, noPlace).Kind);

        var stats = Stats(plan, top: false);
        stats.Remove((BotRaiseKind.Attribute, MageTemplate.Focus));
        var missing = BotKitSteps.Next(plan, Xp, Bare(plan) with { Stats = stats });
        Assert.Equal(BotKitStepKind.Fault, missing.Kind);
        Assert.Contains("Focus", missing.Label, StringComparison.Ordinal);

        var untrained = Stats(plan, top: false);
        untrained[(BotRaiseKind.Skill, MageTemplate.LifeMagic)] = new BotStat(0, 0, true);
        var unbought = BotKitSteps.Next(plan, Xp, Bare(plan) with { Stats = untrained, AvailableXp = plan.Xp });
        Assert.Equal(BotKitStepKind.Fault, unbought.Kind); // before any experience is asked or spent: the creation did not buy it
        Assert.Contains("Life Magic", unbought.Label, StringComparison.Ordinal);
    }

    [Fact]
    public void The_creation_credits_buy_the_three_skills_in_order_or_fail_by_name()
    {
        var (picks, left) = BotKit.Credits(52, id => id == MageTemplate.ManaConversion ? 6 : 8, id => id == MageTemplate.LifeMagic ? 20 : 16);
        Assert.Equal([MageTemplate.CreatureEnchantment, MageTemplate.LifeMagic, MageTemplate.ManaConversion], picks.Select(p => p.Skill));
        Assert.Equal(10, left);
        Assert.Throws<InvalidDataException>(() => BotKit.Credits(30, _ => 6, _ => 16));
        Assert.Throws<InvalidDataException>(() => BotKit.Credits(52, _ => 0, _ => 16));
    }
}
