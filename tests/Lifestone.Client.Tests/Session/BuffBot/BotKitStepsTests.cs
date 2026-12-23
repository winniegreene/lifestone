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

    // The Pack's 24 item slots: world weenie 136, PropertyInt 6 (a read-only SELECT).
    private static readonly BotHeld ThePack = new(SidePack, BotKit.PackWcid, 1, false, Bot, 0, SidePack: true, Capacity: 24);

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
    public void The_full_spellbook_is_taught_in_bounded_batches_and_resumes_at_the_first_missing_spell()
    {
        var plan = Plan() with { Spells = BotSpellbook.Complete(BuffBotWire.AllSpells, _ => true) };
        var known = BuffBotWire.AllSpells.ToHashSet();
        var snapshot = Bare(plan) with { Known = known };
        while (known.Count < plan.Spells.Count)
        {
            var step = BotKitSteps.SpellsOnly(plan, snapshot);
            Assert.Equal(BotKitStepKind.Learn, step.Kind);
            Assert.NotNull(step.Spells);
            Assert.InRange(step.Spells.Count, 1, PlayerTools.MaxSpellIds);
            Assert.Equal(plan.Spells.Where(id => !known.Contains(id)).Take(PlayerTools.MaxSpellIds), step.Spells);
            known.UnionWith(step.Spells);
        }

        Assert.Equal(BotKitStepKind.Done, BotKitSteps.SpellsOnly(plan, snapshot).Kind);
    }

    [Fact]
    public void Spells_only_leaves_XP_supplies_and_equipment_unchanged_even_on_a_bare_bot()
    {
        var plan = Plan();
        var before = Bare(plan) with { Known = plan.Spells.Skip(1).ToHashSet() };
        var step = BotKitSteps.SpellsOnly(plan, before);
        Assert.Equal(BotKitStepKind.Learn, step.Kind);
        Assert.Equal([plan.Spells[0]], step.Spells);
        Assert.Equal(BotKitStepKind.Done, BotKitSteps.SpellsOnly(plan, before with { Known = plan.Spells.ToHashSet() }).Kind);
    }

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

        var some = Raised(plan, new BotHeld(0x80000001, 6003, 1, false, Bot, 0x200), ThePack, new BotHeld(0x80000003, BuffBotWire.TaperWcid, 200, false, Bot, 0));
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
            ThePack,
            new BotHeld(0x80000003, BuffBotWire.TaperWcid, 3, false, SidePack, 0, MaxStack: 1000),
            new BotHeld(0x80000004, BuffBotWire.TaperWcid, 497, false, Bot, 0, MaxStack: 1000));
        var merge = BotKitSteps.Next(plan, Xp, topUp);
        Assert.Equal((BotKitStepKind.Merge, 0x80000004u, 0x80000003u, 497L), (merge.Kind, merge.Item, merge.Container, merge.Amount));

        var full = topUp with { Held = [topUp.Held[0], topUp.Held[1], topUp.Held[2] with { Stack = 1000 }, topUp.Held[3]] };
        var move = BotKitSteps.Next(plan, Xp, full);
        Assert.Equal((BotKitStepKind.Pack, 0x80000004u, SidePack), (move.Kind, move.Item, move.Container));
    }

    [Fact]
    public void A_piece_goes_onto_a_stack_with_room_in_any_side_pack_then_into_one_with_a_free_slot_and_never_into_a_full_one()
    {
        // Koji's kit of 2026-12-07 09:56 UTC (koji-kit-20261207T0956Z.log): the item verb made 664 tapers in his main pack, and the pack step sent them to his Pack, 24 of 24 items, which the server
        // refused, while his Sack held his 336-taper stack with 23 slots free. His packs and their items are his desk picture's and a read-only SELECT on the shard; the bank notebook held no pieces.
        const uint Koji = 0x5000010C, Pack = 0x80006B54, Sack = 0x80006185, NewTapers = 0x80006FEA, SackTapers = 0x800078D6, Scarab = 0x80000B3A;
        const uint Taper = BuffBotWire.TaperWcid, Fee = BuffBotWire.FeeWcid, Pyreal = BotKit.PyrealWcid;
        var plan = Plan(
            new(6003, 1, "worn", false),
            new(BotKit.PackWcid, 1, "its side pack", false),
            new(15268, 1, "the Foci of Enchantment", true),
            new(Fee, 10, "Platinum Scarab", true),
            new(Taper, 1000, "Prismatic Taper", true),
            new(Pyreal, 50000, "its purse", true));
        BotHeld In(uint container, uint guid, uint wcid, int stack, int max) => new(guid, wcid, stack, false, container, 0, MaxStack: max);
        BotHeld[] packItems =
        [
            In(Pack, 0x800003AF, Fee, 1, 100), In(Pack, 0x80000408, Fee, 1, 100), In(Pack, 0x8000097D, Fee, 1, 100), In(Pack, 0x80000B4C, Fee, 1, 100), In(Pack, 0x80001905, Fee, 1, 100),
            In(Pack, 0x80001CA4, Fee, 13, 100), In(Pack, 0x80002015, Fee, 1, 100), In(Pack, 0x80002BC7, Fee, 1, 100), In(Pack, 0x800037E6, Fee, 1, 100), In(Pack, 0x8000595F, 30985, 1, 0),
            In(Pack, 0x80005A45, 20646, 1, 1), In(Pack, 0x80005A7A, 259, 1, 100), In(Pack, 0x80005A8B, Fee, 1, 100), In(Pack, 0x8000617A, 31000, 1, 1), In(Pack, 0x800061CA, Fee, 1, 100),
            In(Pack, 0x80006301, 33613, 1, 100), In(Pack, 0x800063AB, Pyreal, 10000, 25000), In(Pack, 0x8000674E, Pyreal, 15000, 25000), In(Pack, 0x800067B4, 691, 10, 100), In(Pack, 0x80006807, 5084, 1, 1),
            In(Pack, 0x80006A81, Fee, 10, 100), In(Pack, 0x80006D1D, Pyreal, 25000, 25000), In(Pack, 0x80007A97, Fee, 1, 100), In(Pack, 0x800165BC, Fee, 1, 100),
        ];
        BotKitSnapshot Live(int sackTapers, int sackFillers, bool newTapers, Func<BotHeld, BotHeld>? pack = null) => Raised(
            plan,
            [
                .. newTapers ? [In(Koji, NewTapers, Taper, 664, 1000)] : Array.Empty<BotHeld>(),
                In(Koji, Scarab, Fee, 1, 100),
                In(Koji, 0x80009F75, Fee, 1, 100),
                new BotHeld(0x80000001, 6003, 1, true, 0, 0x200),
                new BotHeld(0x80005916, 15268, 1, false, Koji, 0, SidePack: true),
                new BotHeld(Pack, BotKit.PackWcid, 1, false, Koji, 0, SidePack: true, Capacity: 24),
                .. packItems.Select(pack ?? (h => h)),
                new BotHeld(Sack, 166, 1, false, Koji, 0, SidePack: true, Capacity: 24),
                In(Sack, SackTapers, Taper, sackTapers, 1000),
                .. Enumerable.Range(0, sackFillers).Select(i => In(Sack, 0x8000F000 + (uint)i, 30985, 1, 0)),
            ]) with { Self = Koji };

        // Pyreals short by a stack and a half, his Pack 24 of 24 and his Sack too: only what his pyreal stacks still take is asked.
        BotHeld Spent(BotHeld h) => h.Guid == 0x800063AB ? h : h.Wcid == Pyreal ? In(Pack, h.Guid, 30985, 1, 0) : h;
        var noSlot = Live(1000, 23, newTapers: false, Spent);
        var noRoom = Live(1000, 23, newTapers: false, h => h.Guid == 0x800063AB ? h with { Stack = 25000 } : Spent(h));

        var table = new (string Case, BotKitSnapshot Bot, BotKitStepKind Kind, uint Wcid, uint Item, uint Container, long Amount)[]
        {
            ("the run: the new stack merges onto his Sack's", Live(336, 0, newTapers: true), BotKitStepKind.Merge, 0, NewTapers, SackTapers, 664),
            ("his Sack's stack whole: into the Sack's free slot", Live(1000, 0, newTapers: true), BotKitStepKind.Pack, 0, NewTapers, Sack, 0),
            ("both packs full: a fault before any move", Live(1000, 23, newTapers: true), BotKitStepKind.Fault, 0, 0, 0, 0),
            ("the tapers in: a scarab in the bank merges onto a scarab stack", Live(1000, 0, newTapers: false), BotKitStepKind.Merge, 0, Scarab, 0x800003AF, 1),
            ("before the spawn: the whole shortfall, for his Sack has room", Live(336, 0, newTapers: false), BotKitStepKind.Spawn, Taper, 0, 0, 664),
            ("no free slot: only what his stacks take", noSlot, BotKitStepKind.Spawn, Pyreal, 0, 0, 15000),
            ("no free slot and no stack with room: a fault before any spawn", noRoom, BotKitStepKind.Fault, 0, 0, 0, 0),
        };
        foreach (var row in table)
        {
            var step = BotKitSteps.Next(plan, Xp, row.Bot);
            Assert.Equal((row.Case, row.Kind, row.Wcid, row.Item, row.Container, row.Amount), (row.Case, step.Kind, step.Wcid, step.Item, step.Container, step.Amount));
            if (row.Kind == BotKitStepKind.Fault)
            {
                Assert.Contains("no side pack has room", step.Label, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Then_it_wears_its_armour_and_moves_its_materials_into_the_side_pack()
    {
        var plan = Plan();
        var unworn = Raised(plan, new BotHeld(0x80000001, 6003, 1, false, Bot, 0x200), ThePack, new BotHeld(0x80000003, BuffBotWire.TaperWcid, 500, false, Bot, 0));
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
            ThePack,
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
        var noPlace = Raised(plan, new BotHeld(0x80000001, 6003, 1, false, Bot, 0), ThePack, new BotHeld(0x80000003, BuffBotWire.TaperWcid, 500, false, SidePack, 0));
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
