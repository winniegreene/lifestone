using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session;

public sealed class WrenSpendingTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static PlayerQualities Wren(long earned, long available, ushort ranks, uint spent)
    {
        var q = new GameState().Self.Qualities;
        q.Int64s[PlayerQualities.TotalExperienceProperty] = earned;
        q.Int64s[PlayerQualities.AvailableExperienceProperty] = available;
        q.Skills[WrenScenario.Leadership] = new SkillDesc(WrenScenario.Leadership, ranks, 1, 3, spent, 10, 0, 0);
        return q;
    }

    [RequiresDatsFact]
    public void Small_awards_accumulate_across_restarts_and_only_the_unpaid_quarter_is_due()
    {
        var xp = XpTableData.Load(fixture.Dats);
        Assert.Null(WrenScenario.NextSpend(Wren(3, 3, 0, 0), xp));
        Assert.Equal((WrenScenario.Leadership, false, 1u), WrenScenario.NextSpend(Wren(4, 4, 0, 0), xp));
        Assert.Null(WrenScenario.NextSpend(Wren(7, 6, 0, 1), xp));
        Assert.Equal((WrenScenario.Leadership, false, 1u), WrenScenario.NextSpend(Wren(8, 7, 0, 1), xp));
        Assert.Equal((WrenScenario.Leadership, false, 2u), WrenScenario.NextSpend(Wren(100, 2, 0, 1), xp));
    }

    [RequiresDatsFact]
    public void The_remaining_three_quarters_can_buy_workshop_skills_even_if_Leadership_has_the_best_weight()
    {
        var xp = XpTableData.Load(fixture.Dats);
        var q = Wren(400, 300, 3, 100);
        q.Skills[WrenScenario.Armor] = new SkillDesc(WrenScenario.Armor, 5, 1, 2, xp.TrainedSkillXpList[5], 0, 0, 0);
        Assert.Equal((WrenScenario.Armor, false, xp.TrainedSkillXpList[6] - xp.TrainedSkillXpList[5]),
            WrenScenario.NextSpend(q, xp));
    }

    [RequiresDatsFact]
    public void The_last_preferred_payment_stops_at_100M_then_normal_weights_resume()
    {
        var xp = XpTableData.Load(fixture.Dats);
        const uint limit = 100_000_000;
        Assert.InRange(limit, xp.SpecializedSkillXpList[186] + 1, xp.SpecializedSkillXpList[187] - 1);
        Assert.Equal((WrenScenario.Leadership, false, 100u),
            WrenScenario.NextSpend(Wren(420_000_000, 20_000_000, 186, limit - 100), xp));
        var q = Wren(420_000_000, 20_000_000, 186, limit);
        Assert.Equal((WrenScenario.Leadership, false, xp.SpecializedSkillXpList[187] - limit),
            WrenScenario.NextSpend(q, xp));
        q.Skills[WrenScenario.Armor] = new SkillDesc(WrenScenario.Armor, 5, 1, 2, xp.TrainedSkillXpList[5], 0, 0, 0);
        Assert.Equal(WrenScenario.Armor, WrenScenario.NextSpend(q, xp)!.Value.Id);
    }
}
