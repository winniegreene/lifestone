using System.Globalization;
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
/// The every-attribute floor (the owner's ruling of 2026-11-23: every attribute gets experience, Coordination included) and each attribute's worth. What these prove: the planner gives each of the six attributes a target within the floor
/// and its cap once experience is earned, and none without the floor; the walk on a sheet like Qwinnie's at level 74 raises Coordination and Quickness from 0 within the allocation's account; the worth names what each attribute feeds by the dats' formulas.
/// </summary>
public sealed class AttributeFloorTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const MageStatKind A = MageStatKind.Attribute, V = MageStatKind.Vital, S = MageStatKind.Skill;

    private static readonly StatCap Cap = LadderLoader.WarMage.StatCap!;

    [Theory]
    [InlineData(10_000)]
    [InlineData(100_000)]
    [InlineData(400_000)]
    public void Every_attribute_gets_a_target_within_the_floor_and_its_cap_once_experience_is_earned(int total)
    {
        var table = ScriptedMage.SyntheticTable(); // an attribute rank costs 110
        var floorXp = AttributeFloor.FloorXp(Cap, (ulong)total);
        Assert.Equal((ulong)total / 40, floorXp); // a quarter of the 10% cap: 2.5%
        var plan = MageSpendingPlanner.Compute(table, (ulong)total, [], MageShares.Climber, MageBuild.Traditional, cap: Cap, everyAttribute: true);
        var without = MageSpendingPlanner.Compute(table, (ulong)total, [], MageShares.Climber, MageBuild.Traditional, cap: Cap);
        Assert.Empty(without.AttributeFloors);
        Assert.DoesNotContain(without.Targets, t => t.Kind == A && t.Id is MageTemplate.Coordination or MageTemplate.Quickness or MageTemplate.Strength); // the split of before gives these three nothing

        var list = table.AttributeXpList;
        foreach (var (id, name) in AttributeFloor.Attributes)
        {
            var ranks = plan.Targets.Where(t => t.Kind == A && t.Id == id).Max(t => (int?)t.Ranks) ?? 0;
            Assert.True(ranks > 0, $"{name} has no ranks at {total}");
            Assert.True(list[ranks] <= Cap.Limit(A, id, (ulong)total), $"{name} {list[ranks]} passes its cap at {total}");
            var floor = Assert.Single(plan.AttributeFloors, t => t.Id == id);
            Assert.True(list[floor.Ranks] <= floorXp && list[floor.Ranks + 1] > floorXp, $"{name}'s floor {floor.Ranks} ranks ({list[floor.Ranks]}) is not the last within {floorXp}");
            Assert.Contains(floor, plan.Targets);
        }

        Assert.True(plan.Spent <= plan.TotalXp);
        Assert.Equal((ulong)total, plan.TotalXp);
    }

    [Theory]
    [InlineData(MageTemplate.Strength, "burden capacity +150", "health regeneration +1/600")]
    [InlineData(MageTemplate.Endurance, "Max Health +1/2", "Max Stamina +1", "health regeneration +2/600")]
    [InlineData(MageTemplate.Coordination, "Melee Defense +1/3", "Missile Defense +1/5", "Alchemy +1/3")]
    [InlineData(MageTemplate.Quickness, "Melee Defense +1/3", "Missile Defense +1/5", "Run +1")]
    [InlineData(MageTemplate.Focus, "War Magic +1/4", "Mana Conversion +1/6", "Arcane Lore +1/3", "Magic Defense +1/7", "Alchemy +1/3")]
    [InlineData(MageTemplate.Self, "War Magic +1/4", "Mana Conversion +1/6", "Magic Defense +1/7", "Max Mana +1")]
    public void Each_attributes_worth_names_what_a_point_of_it_feeds(uint attribute, params string[] feeds)
    {
        var worth = AttributeFloor.Worth(attribute, null);
        output.WriteLine($"{attribute}: {worth}");
        Assert.All(feeds, f => Assert.Contains(f, worth, StringComparison.Ordinal));
        Assert.NotEqual("nothing", worth);
    }

    [RequiresDatsFact]
    public void Each_skill_reader_is_the_dats_SkillTable_formula_and_class()
    {
        var skills = SkillTableData.Load(fixture.Dats);
        foreach (var r in AttributeFloor.Readers.Where(r => r.Kind == S))
        {
            Assert.True(skills.TryGetSkill(r.Id, out var row), r.Name);
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{r.Name} ({r.Id}): {row.Formula} min_level {row.MinLevel}"));
            Assert.Equal(row.Formula.Divisor, r.Formula.Divisor);
            Assert.Equal(row.MinLevel, r.MinLevel);
            foreach (var (id, name) in AttributeFloor.Attributes)
            {
                Assert.Equal(new AttributeReader(S, r.Id, r.Name, row.Formula, row.MinLevel).PerPoint(id), r.PerPoint(id)); // the attributes' order in a formula may differ: the slope of each is what counts
            }
        }
    }

    /// <summary>Qwinnie as saved (the shard's rows read 2026-11-23: level 74, 346,994,486 earned, 914,123 unassigned), each stat on its rank's boundary.</summary>
    private static int HerRanks(StatTarget t) => (t.Kind, t.Id) switch
    {
        (A, MageTemplate.Strength) => 129,
        (A, MageTemplate.Endurance) => 121,
        (A, MageTemplate.Focus) => 128,
        (A, MageTemplate.Self) => 127,
        (V, MageTemplate.MaxHealth) => 126,
        (V, MageTemplate.MaxStamina) => 125,
        (V, MageTemplate.MaxMana) => 135,
        (S, MageTemplate.WarMagic) or (S, MageTemplate.LifeMagic) => 178,
        (S, MageTemplate.CreatureEnchantment) => 145,
        (S, MageTemplate.ItemEnchantment) => 144,
        (S, MageTemplate.ManaConversion) => 133,
        (S, MageTemplate.ArcaneLore) => 91,
        (S, MageTemplate.MagicDefense) => 22,
        (S, MageTemplate.Jump) or (S, MageTemplate.Run) or (S, MageTemplate.Loyalty) or (S, MageTemplate.Salvaging) => 5,
        _ => 0,
    };

    private const ulong HerTotal = 346_994_486;
    private const long HerPool = 914_123;

    private (Server Server, XpSpendRule Rule, ActionHarness H) Spend(XpTableData table, bool everyAttribute)
    {
        var h = new ActionHarness();
        h.Present();
        var server = new Server(
            h,
            HerTotal,
            HerPool,
            start: t => (t.Kind == S && t.Id == MageTemplate.MeleeDefense ? 0 : HerRanks(t), t.Kind == S && t.Id == MageTemplate.MeleeDefense),
            ints: new Dictionary<uint, int> { [PlayerQualities.LevelProperty] = 74 },
            table: table,
            classOf: t => t.Kind != S ? 0u : t.Id == MageTemplate.MeleeDefense ? 1u : t.Id is MageTemplate.WarMagic or MageTemplate.LifeMagic ? 3u : 2u,
            attributeStart: id => id is MageTemplate.Strength or MageTemplate.Quickness or MageTemplate.Coordination ? 10u : 100u);
        var rule = new XpSpendRule(table, h.R.Log, maxRaises: 100_000, maxSeconds: 100_000, followLevel: true, healthLadder: LadderLoader.WarMage, everyAttribute: everyAttribute);
        rule.Begin(new View(h));
        XpSpendRuleTests.Frames(h, server, rule.Tick);
        return (server, rule, h);
    }

    private static long Raised(Server server, MageStatKind kind, uint id) => server.Raised.Where(r => r.Kind == kind && r.Id == id).Sum(r => (long)r.Xp);

    [RequiresDatsFact]
    public void On_a_sheet_like_hers_the_floor_raises_Coordination_and_Quickness_within_the_account_and_every_cap_holds()
    {
        var table = XpTableData.Load(fixture.Dats);
        var (before, beforeRule, _) = Spend(table, everyAttribute: false);
        Assert.Equal((0, 0), (Raised(before, A, MageTemplate.Coordination), Raised(before, A, MageTemplate.Quickness))); // the split of before: nothing, whatever is banked
        output.WriteLine("without the floor: " + beforeRule.SharesNote);

        var (server, rule, h) = Spend(table, everyAttribute: true);
        Assert.Null(rule.Failure);
        foreach (var line in h.Log.Lines.Where(l => l.Contains("xp: raise", StringComparison.Ordinal) || l.Contains("xp: attributes:", StringComparison.Ordinal) || l.Contains("xp: shares:", StringComparison.Ordinal) || l.Contains("xp: held:", StringComparison.Ordinal)))
        {
            output.WriteLine(line); // what her allocation buys
        }

        var list = table.AttributeXpList;
        foreach (var (id, name) in AttributeFloor.Attributes)
        {
            var spent = (long)list[(int)server.RanksOf(A, id)];
            Assert.True(spent > 0, $"{name} holds nothing");
            Assert.True((ulong)spent <= Cap.Limit(A, id, HerTotal) || Raised(server, A, id) == 0, $"{name} was raised past its cap"); // her Strength, Focus and Self are under it; none is raised past it
            var here = server.Raised.Where(r => r.Kind == A && r.Id == id).Select(r => (long)r.Xp).ToList();
            var share = HerPool * Cap.LimitPercent(A, id) / 100;
            Assert.True(here.Count <= 1 || here.Sum() <= share, $"{name} took {here.Sum()} of this allocation, past its {share}");
        }

        Assert.True(Raised(server, A, MageTemplate.Coordination) > 0);
        Assert.True(Raised(server, A, MageTemplate.Quickness) > 0);
        Assert.Contains(h.Log.Lines, l => l.Contains("(the every-attribute floor: 2.5% of the experience earned each, before the shares)", StringComparison.Ordinal));
        Assert.Contains("| Coordination 10 run 0.0%/10% floor raises ranks 0 -> ", rule.AttributesNote, StringComparison.Ordinal);
        Assert.Contains("gives Melee Defense +1/3 (untrained, counted)", rule.AttributesNote, StringComparison.Ordinal);
        Assert.Contains("| Strength 139 run ", rule.AttributesNote, StringComparison.Ordinal);
        Assert.Equal(0, rule.OffListed);
        Assert.Contains("Coordination", rule.Held); // the account holds it to its 10% of the allocation; the floor fills over allocations
    }
}
