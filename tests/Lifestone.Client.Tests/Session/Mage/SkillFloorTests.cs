using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Xunit.Abstractions;
using Server = Lifestone.Client.Tests.Session.Mage.XpSpendRuleTests.Server;
using View = Lifestone.Client.Tests.Session.Mage.XpSpendRuleTests.View;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The every-skill floor (the owner's ruling of 2026-11-24: every trained or specialised skill gets at least 0.5% of the experience earned). What these prove, on the retail XpTable: the planner raises a trained skill at no experience to the first
/// rank at or over the floor, in the floor's order (least spent first, then the id), gives a skill already over the floor nothing from it and is asked nothing for an untrained one; the walk raises Jump and Loyalty from 0 as far as the
/// pool covers, Jump's ranks first, names the floor on each raise and the skipped skills by name on its line, and never raises the untrained skill.
/// </summary>
public sealed class SkillFloorTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const MageStatKind S = MageStatKind.Skill;

    /// <summary>The experience earned on the brief's sheet.</summary>
    private const ulong Earned = 395_475_631;

    private static readonly StatCap Cap = LadderLoader.WarMage.StatCap!;

    [Fact]
    public void The_floor_is_five_thousandths_of_the_experience_earned()
    {
        Assert.Equal(1_977_378UL, SkillFloor.FloorXp(Earned)); // 395,475,631 x 5 / 1000 = 1,977,378.155, rounded down
        Assert.Equal("0.5%", SkillFloor.PercentText);
    }

    [RequiresDatsFact]
    public void The_planner_raises_each_trained_skill_under_the_floor_to_it_in_order_and_gives_one_over_it_nothing()
    {
        var table = XpTableData.Load(fixture.Dats);
        var floorXp = SkillFloor.FloorXp(Earned);
        var trained = table.TrainedSkillXpList;
        var spent = new Dictionary<(MageStatKind Kind, uint Id), ulong>
        {
            [(S, MageTemplate.Loyalty)] = 0,
            [(S, MageTemplate.Jump)] = 0,
            [(S, MageTemplate.WarMagic)] = table.SpecializedSkillXpList[178], // far over the floor
        };
        IReadOnlyList<StatTarget> held =
        [
            new(S, MageTemplate.Loyalty, "Loyalty", false, 0),
            new(S, MageTemplate.WarMagic, "War Magic", true, 0),
            new(S, MageTemplate.Jump, "Jump", false, 0),
        ];
        var plan = MageSpendingPlanner.Compute(table, Earned, [], MageShares.Climber, MageBuild.Traditional, cap: Cap, spentByStat: spent, skillFloor: held);
        var without = MageSpendingPlanner.Compute(table, Earned, [], MageShares.Climber, MageBuild.Traditional, cap: Cap, spentByStat: spent);
        Assert.Empty(without.SkillFloors);
        Assert.DoesNotContain(without.Targets, t => t.Kind == S && t.Id is MageTemplate.Jump or MageTemplate.Loyalty); // the split of before gives them nothing

        Assert.Equal(floorXp, plan.SkillFloorXp);
        Assert.Equal([MageTemplate.Jump, MageTemplate.Loyalty], plan.SkillFloors.Select(f => f.Id).ToList()); // both at 0 spent: by id, Jump (22) before Loyalty (36); War Magic is over the floor
        foreach (var floor in plan.SkillFloors)
        {
            output.WriteLine($"{floor.Name}: ranks 0 -> {floor.Ranks}, {trained[floor.Ranks]:N0} for the floor's {floorXp:N0} (rank {floor.Ranks - 1}: {trained[floor.Ranks - 1]:N0})");
            Assert.True(trained[floor.Ranks] >= floorXp && trained[floor.Ranks - 1] < floorXp, $"{floor.Name}'s {floor.Ranks} ranks are not the first at or over {floorXp}");
            Assert.Contains(floor, plan.Targets);
        }

        Assert.True(plan.Spent <= plan.TotalXp);
        Assert.Equal(Earned, plan.TotalXp);
    }

    [Fact]
    public void The_order_is_least_spent_first_then_the_id()
    {
        StatTarget T(uint id) => new(S, id, MageTemplate.SkillName(id), false, 0);
        var spent = new Dictionary<uint, ulong> { [MageTemplate.Run] = 500, [MageTemplate.Loyalty] = 0, [MageTemplate.Jump] = 0, [MageTemplate.Salvaging] = 10 };
        var order = SkillFloor.Order([T(MageTemplate.Run), T(MageTemplate.Salvaging), T(MageTemplate.Loyalty), T(MageTemplate.Jump)], id => spent[id]);
        Assert.Equal([MageTemplate.Jump, MageTemplate.Loyalty, MageTemplate.Salvaging, MageTemplate.Run], order.Select(t => t.Id).ToList());
    }

    /// <summary>A sheet at level 74 with the magic far over the floor, Jump and Loyalty trained at 0, Alchemy untrained.</summary>
    private static int Ranks(StatTarget t) => (t.Kind, t.Id) switch
    {
        (MageStatKind.Attribute, MageTemplate.Strength) => 129,
        (MageStatKind.Attribute, MageTemplate.Endurance) => 121,
        (MageStatKind.Attribute, MageTemplate.Focus) => 128,
        (MageStatKind.Attribute, MageTemplate.Self) => 127,
        (MageStatKind.Vital, MageTemplate.MaxHealth) => 126,
        (MageStatKind.Vital, MageTemplate.MaxStamina) => 125,
        (MageStatKind.Vital, MageTemplate.MaxMana) => 135,
        (S, MageTemplate.WarMagic) or (S, MageTemplate.LifeMagic) => 178,
        (S, MageTemplate.CreatureEnchantment) => 145,
        (S, MageTemplate.ItemEnchantment) => 144,
        (S, MageTemplate.ManaConversion) => 133,
        (S, MageTemplate.ArcaneLore) => 91,
        (S, MageTemplate.MagicDefense) => 22,
        (S, MageTemplate.Run) or (S, MageTemplate.Salvaging) => 5,
        _ => 0,
    };

    private (Server Server, XpSpendRule Rule, ActionHarness H) Spend(XpTableData table, long pool,
        int level = 74, ulong earned = Earned, OwnerFigures? figures = null, int loyalty = 0)
    {
        var h = new ActionHarness();
        h.Present();
        h.State.OwnerFigures = figures ?? OwnerFigures.Defaults;
        var server = new Server(
            h,
            earned,
            pool,
            start: t => (t.Kind == S && t.Id == MageTemplate.Loyalty ? loyalty : Ranks(t), t.Kind == S && t.Id == MageTemplate.MeleeDefense),
            ints: new Dictionary<uint, int> { [PlayerQualities.LevelProperty] = level },
            table: table,
            classOf: t => t.Kind != S ? 0u : t.Id == MageTemplate.MeleeDefense ? 1u : t.Id is MageTemplate.WarMagic or MageTemplate.LifeMagic ? 3u : 2u,
            attributeStart: id => id is MageTemplate.Strength or MageTemplate.Quickness or MageTemplate.Coordination ? 10u : 100u,
            untrainedSkills: [MageTemplate.Alchemy]);
        var rule = new XpSpendRule(table, h.R.Log, maxRaises: 100_000, maxSeconds: 100_000, followLevel: true, healthLadder: LadderLoader.WarMage, everySkill: true);
        rule.Begin(new View(h));
        XpSpendRuleTests.Frames(h, server, rule.Tick, frames: 200_000);
        foreach (var line in h.Log.Lines.Where(l => l.Contains("xp: skills:", StringComparison.Ordinal) || l.Contains("every-skill floor", StringComparison.Ordinal) || l.Contains("xp: ended", StringComparison.Ordinal)))
        {
            output.WriteLine(line);
        }

        return (server, rule, h);
    }

    private static int FirstRaise(Server server, uint id) => server.Raised.FindIndex(r => r.Kind == S && r.Id == id);

    private static int LastRaise(Server server, uint id) => server.Raised.FindLastIndex(r => r.Kind == S && r.Id == id);

    [RequiresDatsFact]
    public void The_walk_raises_Jump_and_Loyalty_to_the_floor_in_order_and_skips_the_untrained_skill_by_name()
    {
        var table = XpTableData.Load(fixture.Dats);
        var floorXp = SkillFloor.FloorXp(Earned);
        var trained = table.TrainedSkillXpList;
        var (server, rule, h) = Spend(table, pool: 20_000_000);
        Assert.Null(rule.Failure);
        var plan = rule.Plan!;
        foreach (var id in new[] { MageTemplate.Jump, MageTemplate.Loyalty })
        {
            var floor = Assert.Single(plan.SkillFloors, f => f.Id == id);
            Assert.Equal((uint)floor.Ranks, server.RanksOf(S, id)); // the whole floor: the pool covers it
            Assert.True(trained[floor.Ranks] >= floorXp && trained[floor.Ranks - 1] < floorXp);
        }

        Assert.True(LastRaise(server, MageTemplate.Jump) < FirstRaise(server, MageTemplate.Loyalty), "Jump's ranks come before Loyalty's");
        Assert.DoesNotContain(plan.SkillFloors, f => f.Id is MageTemplate.WarMagic or MageTemplate.LifeMagic or MageTemplate.Alchemy); // over the floor, and untrained
        Assert.Equal(-1, FirstRaise(server, MageTemplate.Alchemy));
        Assert.Contains(h.Log.Lines, l => l.Contains("xp: raise Jump 0 -> 1 ", StringComparison.Ordinal) && l.Contains("(the every-skill floor: 0.5% of the experience earned each, before the shares)", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Log.Lines, l => l.Contains("xp: raise War Magic", StringComparison.Ordinal) && l.Contains("every-skill floor", StringComparison.Ordinal));
        Assert.StartsWith("skills: floor=0.5% of the 395,475,631 earned each (1,977,378; ", rule.SkillsNote, StringComparison.Ordinal);
        Assert.Contains("| Jump spent 0 (0.00%) floor raises ranks 0 -> ", rule.SkillsNote, StringComparison.Ordinal);
        Assert.Contains("| War Magic spent ", rule.SkillsNote, StringComparison.Ordinal);
        Assert.Contains("floor met", rule.SkillsNote, StringComparison.Ordinal);
        Assert.Contains("untrained, skipped: ", rule.SkillsNote, StringComparison.Ordinal);
        Assert.Contains("Alchemy", rule.SkillsNote!.Split("untrained, skipped: ")[1], StringComparison.Ordinal);
        Assert.Equal(0, rule.OffListed);
    }

    [RequiresDatsFact]
    public void The_sprint_switches_at_80_and_buys_only_the_remaining_whole_Loyalty_ranks()
    {
        var table = XpTableData.Load(fixture.Dats);
        var sprint = OwnerFigures.Of(AutopilotSettingsFile.Sprint());
        var total = table.CharacterLevelXpList[80];
        var (_, before, _) = Spend(table, 50_000_000, 79, total - 1, sprint);
        Assert.Null(before.Plan!.LoyaltyBudget);
        var (server, rule, h) = Spend(table, 50_000_000, 80, total, sprint, loyalty: 110);
        Assert.Null(rule.Failure);
        Assert.Equal(total / 50, rule.Plan!.LoyaltyBudget);
        Assert.Equal(127u, server.RanksOf(S, MageTemplate.Loyalty));
        Assert.Equal(17, server.Raised.Count(r => r.Id == MageTemplate.Loyalty));
        Assert.Contains(h.Log.Lines, l => l.Contains("Loyalty budget: up to 2%", StringComparison.Ordinal));
        Assert.True(rule.Plan.Spent <= total);

        var (again, resumed, _) = Spend(table, 50_000_000, 80, total, sprint, loyalty: 127);
        Assert.Equal(127u, again.RanksOf(S, MageTemplate.Loyalty));
        Assert.DoesNotContain(resumed.Plan!.SkillFloors, t => t.Id == MageTemplate.Loyalty);
        var (later, _, _) = Spend(table, 50_000_000, 89, 850_468_970, sprint, loyalty: 117);
        Assert.Equal(135u, later.RanksOf(S, MageTemplate.Loyalty));
        var (_, other, _) = Spend(table, 50_000_000, 80, total, OwnerFigures.Of(AutopilotSettingsFile.FirstClimber()));
        Assert.Null(other.Plan!.LoyaltyBudget);
    }

    [RequiresDatsFact]
    public void A_short_pool_goes_to_Jump_first_and_Loyalty_waits()
    {
        var table = XpTableData.Load(fixture.Dats);
        var (full, _, _) = Spend(table, pool: 20_000_000);
        var jumpRanks = full.RanksOf(S, MageTemplate.Jump);
        var throughJump = full.Raised.Take(LastRaise(full, MageTemplate.Jump) + 1).Sum(r => (long)r.Xp); // the floors before it (health; the skill 20 the harness holds trained at 0, by id before Jump) and Jump's own floor
        var (server, rule, _) = Spend(table, pool: throughJump);
        Assert.Null(rule.Failure);
        Assert.Equal(jumpRanks, server.RanksOf(S, MageTemplate.Jump));
        Assert.Equal(0u, server.RanksOf(S, MageTemplate.Loyalty)); // nothing left: Loyalty waits for the next allocation
        Assert.True(full.RanksOf(S, MageTemplate.Loyalty) > 0);
    }
}
