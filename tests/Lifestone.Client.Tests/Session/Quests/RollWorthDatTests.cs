using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>The skill a roll is worth raising to, on the dats' own prices of a rank, and what the level-up spend makes of it: the Atlan sword's last combine (docs/hazzard.md, "His goals").</summary>
public sealed class RollWorthDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Difficulty = 150; // recipe 789
    private const uint Trained = 170; // his Alchemy at 60 with no rank and the bot's lines on him: 5 + (Coordination 255 + Focus 239) / 3, the simulator's sheet

    private static double Total(IReadOnlyList<uint> prices, int ranks, double again)
    {
        var chance = RecipeChance.Of(Trained + (uint)ranks, Difficulty);
        return prices[ranks] + (again * (1 - chance) / chance);
    }

    /// <summary>The hours of sixteen motes and the experience an hour they are taken from: 1.8 h with a sword of cold and 10 h with one that slashes, at 6.87 M (the simulator's kill times and his ground's rating at 60).</summary>
    [RequiresDatsTheory]
    [InlineData(1.8, 6_870_000, 249)]
    [InlineData(10.0, 6_870_000, 265)]
    [InlineData(1.0, 1_200_000, 224)]
    public void The_best_skill_is_where_one_more_rank_costs_more_than_the_lost_rolls_it_saves(double hours, double perHour, uint skill)
    {
        var prices = XpTableData.Load(fixture.Dats).TrainedSkillXpList;
        var again = hours * perHour;

        var best = RollWorth.Best(prices, 0, Trained, Difficulty, again)!;

        Assert.Equal((skill, (int)(skill - Trained), (long)prices[best.Ranks]), (best.Skill, best.Ranks, best.Price));
        Assert.Equal(Total(prices, best.Ranks, again), best.Price + best.Lost, 3);
        Assert.All(Enumerable.Range(0, prices.Count - 1).Except([best.Ranks]), ranks => Assert.True(Total(prices, ranks, again) > Total(prices, best.Ranks, again)));
        Assert.True(Total(prices, (int)(RecipeChance.SkillFor(Difficulty, RecipeChance.RollFloor) - Trained), again) > 1.5 * Total(prices, best.Ranks, again)); // the floor of 0.80 is far from it

        // from ranks already bought the same skill is the best, and past it nothing more is worth its price
        Assert.Equal(best.Skill, RollWorth.Best(prices, best.Ranks - 10, best.Skill - 10, Difficulty, again)!.Skill);
        Assert.Equal(0, RollWorth.Best(prices, best.Ranks + 5, best.Skill + 5, Difficulty, again)!.Ranks);
    }

    [RequiresDatsFact]
    public void With_no_cost_of_a_lost_roll_nothing_is_said()
    {
        var prices = XpTableData.Load(fixture.Dats).TrainedSkillXpList;
        Assert.All(new[] { 0, -1, double.NaN, double.PositiveInfinity }, again => Assert.Null(RollWorth.Best(prices, 0, Trained, Difficulty, again)));
        Assert.Null(RollWorth.Best(prices, prices.Count, Trained, Difficulty, 1));
    }

    /// <summary>
    /// The level-up spend buys the ranks to that skill for a role that says so, when the points reach them; it falls back on the errand's floor when they do not, and it stops at the floor for whoever names no cost.
    /// </summary>
    [RequiresDatsFact]
    public void The_spend_goes_to_that_skill_when_the_points_reach_it_and_else_to_the_floor()
    {
        var table = XpTableData.Load(fixture.Dats);
        var q = new PlayerQualities { IsKnown = true };
        q.Ints[PlayerQualities.LevelProperty] = 60;
        q.Int64s[PlayerQualities.TotalExperienceProperty] = (long)table.CharacterLevelXpList[60];
        q.Skills[MageTemplate.Alchemy] = new SkillDesc(MageTemplate.Alchemy, 0, 1, SkillRules.TrainedClass, 0, 5, 0, 0);
        var floor = (int)(RecipeChance.SkillFor(Difficulty, RecipeChance.RollFloor) - Trained);
        var facts = new RecipeSpendFacts(MageTemplate.Alchemy, Trained, Difficulty, "atlan-sword") { Again = 1.8 * 6_870_000 };

        var push = RecipeSpend.Push(table, q, facts, pool: 5_000_000, owed: 0, out var line)!;
        Assert.Equal((MageTemplate.Alchemy, 79, "atlan-sword's roll to 0.95"), (push.Skill, push.Ranks, push.Why));
        Assert.Contains("skill 249, chance 0.951) for 299,911, in reach of", line, StringComparison.Ordinal);

        Assert.Equal(floor, RecipeSpend.Push(table, q, facts with { Again = null }, pool: 5_000_000, owed: 0, out _)!.Ranks);
        q.Skills[MageTemplate.Alchemy] = q.Skills[MageTemplate.Alchemy] with { Ranks = 80 };
        Assert.Null(RecipeSpend.Push(table, q, facts with { Current = Trained + 80 }, pool: 5_000_000, owed: 0, out line));
        Assert.Contains("at or over the 0.80 floor", line, StringComparison.Ordinal);
    }
}
