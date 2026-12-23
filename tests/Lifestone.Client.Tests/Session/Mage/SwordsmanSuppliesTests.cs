using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>What only casts burn calls no trip for a role that casts nothing in the field (<see cref="CharacterRole.CastsInTheField"/>).</summary>
public sealed class SwordsmanSuppliesTests
{
    private const int Level = 5;
    private const int Coins = 10_000;

    [Fact]
    public void His_starter_pack_calls_no_trip_on_any_ground_of_his_ladder_and_a_mages_would()
    {
        var keys = LadderLoader.For(CharacterRole.Fighter).Rungs
            .SelectMany(r => r.Alternates.Where(a => !a.Pending).Select(a => a.GroundKey).Prepend(r.Pending ? null : r.GroundKey))
            .OfType<string>().Distinct().ToList();
        Assert.NotEmpty(keys);
        var (components, scrolls) = (0, 0);
        foreach (var ground in keys.Select(GroundCatalog.Get))
        {
            var counters = new LogisticsCounters(ground);
            var state = StarterPack(Policies.Swordsman());
            var verdict = counters.Check(state);
            scrolls += counters.LearnDue(state) is null ? 0 : 1; // the plan names one and it calls no trip

            Assert.True(verdict.Kind == LogisticsKind.None, $"{ground.Key}: {verdict.Reason}");
            Assert.Equal(-1, counters.FirstCarriedShort());
            for (var i = 0; i < counters.LineCount; i++)
            {
                if (FociComponents.IsFociSlot(counters.LineAt(i).Wcid))
                {
                    components++;
                    Assert.True(counters.IsSuspended(i));
                    Assert.Equal((StockRule.NotCast, StockCall.None), (counters.OutlookOf(i).Rule, counters.OutlookOf(i).Call));
                }
            }
        }

        Assert.NotEqual(0, components);
        Assert.NotEqual(0, scrolls);
        Assert.Contains(keys.Select(GroundCatalog.Get), g => new LogisticsCounters(g).Check(StarterPack(Policies.Climber())).IsTrip);
    }

    [Fact]
    public void The_bots_fee_line_stands_from_the_fees_level_and_a_role_that_casts_keeps_every_line()
    {
        uint[] wcids = [691, 20631, BuffBotWire.FeeWcid]; // Lead Scarab, Prismatic Taper, the fee's Platinum Scarab
        Assert.Equal([true, true, true], wcids.Select(w => LogisticsCounters.IsNotCast(w, CharacterRole.Fighter, BuffBotWire.FeeLevel - 1)));
        Assert.Equal([true, true, false], wcids.Select(w => LogisticsCounters.IsNotCast(w, CharacterRole.Fighter, BuffBotWire.FeeLevel)));
        Assert.Equal([false, false, false], wcids.Select(w => LogisticsCounters.IsNotCast(w, CharacterRole.WarMage, Level)));
        Assert.False(LogisticsCounters.IsNotCast(SwordsmanSheet.HealingKit.Wcid, CharacterRole.Fighter, Level));
    }

    [Fact]
    public void No_mana_potion_is_carried_for_casts_he_does_not_make()
    {
        Assert.False(ManaPotionRule.Carries(StarterPack(Policies.Swordsman())));
        Assert.True(ManaPotionRule.Carries(StarterPack(Policies.Climber())));
    }

    private static GameState StarterPack(CharacterPolicy policy)
    {
        var r = new WorldActionRig();
        r.H.Describe(SwordsmanSheet.Description(level: Level, coins: Coins));
        r.H.State.Policy = policy;
        SwordsmanSheet.StarterPack(new HandsServer(r));
        return r.H.State;
    }
}
