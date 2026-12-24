using Lifestone.Client.Session.Mage;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session;

public sealed class WrenSpendingTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void Resume_trains_four_skills_once_even_with_zero_available_XP()
    {
        var h = new ActionHarness();
        h.Present();
        var table = SkillTableData.Load(fixture.Dats);
        var server = new XpSpendRuleTests.Server(h, 0, 0,
            ints: new Dictionary<uint, int> { [PlayerQualities.AvailableSkillCreditsProperty] = 58 },
            untrainedSkills: [44, 21, 6, 48]);
        var view = new XpSpendRuleTests.View(h);
        var training = new WrenTraining(h.R.Log);
        XpSpendRuleTests.Frames(h, server, () => !training.Advance(view, table));
        Assert.False(training.Pending);
        Assert.Equal([(44u, 6), (21u, 6), (6u, 10), (48u, 2)], server.TrainedSkills);
        Assert.Equal(34, server.Credits);
        Assert.All(WrenTraining.Skills, id => Assert.Equal(2u, server.ClassOf(MageStatKind.Skill, id)));
        Assert.False(new WrenTraining(h.R.Log).Advance(view, table));
    }

    [RequiresDatsFact]
    public void An_unconfirmed_debit_stops_the_sequence_without_replaying_it()
    {
        var h = new ActionHarness();
        h.Present();
        var server = new XpSpendRuleTests.Server(h, 0, 0,
            ints: new Dictionary<uint, int> { [PlayerQualities.AvailableSkillCreditsProperty] = 58 },
            untrainedSkills: [44, 21, 6, 48]) { CreditsDrift = 1 };
        var view = new XpSpendRuleTests.View(h);
        var table = SkillTableData.Load(fixture.Dats);
        var training = new WrenTraining(h.R.Log);
        XpSpendRuleTests.Frames(h, server, () => !training.Advance(view, table));
        Assert.False(training.Advance(view, table));
        Assert.Single(server.TrainedSkills);
        Assert.Contains(h.Log.Lines, line => line.Contains("training stopped", StringComparison.Ordinal));
    }

    [RequiresDatsFact]
    public void Combat_spending_is_finite_and_returns_to_the_workshop_after_the_last_rank()
    {
        var xp = XpTableData.Load(fixture.Dats);
        var q = Wren(316_000_000, 30_000_000, 184, 79_000_000);
        q.Ints[PlayerQualities.LevelProperty] = 72;
        q.Attributes[3] = new AttributeDesc(3, 0, 10, 0);
        q.Vitals[1] = new VitalDesc(1, 0, 0, 0, 114);
        foreach (var id in new uint[] { 44, 21, 6, 48, 15, 24 })
        {
            ushort ranks = (ushort)(id is 15 or 24 ? 5 : 0);
            q.Skills[id] = new SkillDesc(id, ranks, 1, 2, xp.TrainedSkillXpList[ranks], 0, 0, 0);
        }
        Assert.Null(WrenScenario.NextSpend(q, xp, trainMelee: false));
        var count = 0;
        while (WrenScenario.NextSpend(q, xp) is { } pick)
        {
            Assert.True(++count <= 830);
            q.Int64s[PlayerQualities.AvailableExperienceProperty] -= pick.Cost;
            var id = pick.Id;
            if (pick.Kind == MageStatKind.Skill)
            {
                var s = q.Skills[id];
                q.Skills[id] = s with { Ranks = (ushort)(s.Ranks + 1), Experience = s.Experience + pick.Cost };
            }
            else if (pick.Kind == MageStatKind.Attribute)
            {
                var a = q.Attributes[id];
                q.Attributes[id] = a with { Ranks = a.Ranks + 1, Experience = a.Experience + pick.Cost };
            }
            else
            {
                var v = q.Vitals[id];
                q.Vitals[id] = v with { Ranks = v.Ranks + 1, Experience = v.Experience + pick.Cost };
            }
        }
        Assert.Equal(830, count);
        Assert.Equal(100u, q.Vitals[1].Ranks);
        Assert.Equal(100u, q.Attributes[3].Ranks);
        Assert.Equal(120, q.Skills[44].Ranks);
        Assert.Equal(120, q.Skills[6].Ranks);
        Assert.Equal(100, q.Skills[21].Ranks);
        Assert.Equal(30_000_000L - (2L * xp.TrainedSkillXpList[120] + 4L * xp.TrainedSkillXpList[100]
            - 2L * xp.TrainedSkillXpList[5] + xp.AttributeXpList[100] + xp.VitalXpList[100]), q.AvailableExperience);
        q.Skills[29] = new SkillDesc(29, 143, 1, 2, xp.TrainedSkillXpList[143], 0, 0, 0);
        Assert.Equal(29u, WrenScenario.NextSpend(q, xp)!.Value.Id);
    }

    [RequiresDatsFact]
    public void Never_raise_an_untrained_skill_or_spend_the_Leadership_share_on_combat()
    {
        var xp = XpTableData.Load(fixture.Dats);
        var q = Wren(400, 200, 3, 100);
        q.Ints[PlayerQualities.LevelProperty] = 72;
        q.Skills[44] = new SkillDesc(44, 0, 1, 1, 0, 0, 0, 0);
        Assert.Null(WrenScenario.NextSpend(q, xp));
        q.Vitals[1] = new VitalDesc(1, 0, 0, 0, 114);
        q.Int64s[PlayerQualities.TotalExperienceProperty] += 4;
        Assert.Equal(WrenScenario.Leadership, WrenScenario.NextSpend(q, xp)!.Value.Id);
    }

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
        Assert.Equal((WrenScenario.Leadership, MageStatKind.Skill, 1u), WrenScenario.NextSpend(Wren(4, 4, 0, 0), xp));
        Assert.Null(WrenScenario.NextSpend(Wren(7, 6, 0, 1), xp));
        Assert.Equal((WrenScenario.Leadership, MageStatKind.Skill, 1u), WrenScenario.NextSpend(Wren(8, 7, 0, 1), xp));
        Assert.Equal((WrenScenario.Leadership, MageStatKind.Skill, 2u), WrenScenario.NextSpend(Wren(100, 2, 0, 1), xp));
    }

    [RequiresDatsFact]
    public void The_remaining_three_quarters_can_buy_workshop_skills_even_if_Leadership_has_the_best_weight()
    {
        var xp = XpTableData.Load(fixture.Dats);
        var q = Wren(400, 300, 3, 100);
        q.Skills[WrenScenario.Armor] = new SkillDesc(WrenScenario.Armor, 5, 1, 2, xp.TrainedSkillXpList[5], 0, 0, 0);
        Assert.Equal((WrenScenario.Armor, MageStatKind.Skill, xp.TrainedSkillXpList[6] - xp.TrainedSkillXpList[5]),
            WrenScenario.NextSpend(q, xp));
    }

    [RequiresDatsFact]
    public void The_last_preferred_payment_stops_at_100M_then_normal_weights_resume()
    {
        var xp = XpTableData.Load(fixture.Dats);
        const uint limit = 100_000_000;
        Assert.InRange(limit, xp.SpecializedSkillXpList[186] + 1, xp.SpecializedSkillXpList[187] - 1);
        Assert.Equal((WrenScenario.Leadership, MageStatKind.Skill, 100u),
            WrenScenario.NextSpend(Wren(420_000_000, 20_000_000, 186, limit - 100), xp));
        var q = Wren(420_000_000, 20_000_000, 186, limit);
        Assert.Equal((WrenScenario.Leadership, MageStatKind.Skill, xp.SpecializedSkillXpList[187] - limit),
            WrenScenario.NextSpend(q, xp));
        q.Skills[WrenScenario.Armor] = new SkillDesc(WrenScenario.Armor, 5, 1, 2, xp.TrainedSkillXpList[5], 0, 0, 0);
        Assert.Equal(WrenScenario.Armor, WrenScenario.NextSpend(q, xp)!.Value.Id);
    }
}
