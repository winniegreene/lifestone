using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Rating;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

public sealed class HuntSessionTests
{
    private static SpotKill Fight => new(1, "first", 100, 6, 15, 12, [0, 0])
    {
        ManaPerKill = 20, LossPerKill = 10, ManaPerSecond = 4, ManaPerHealth = 2, HealthPerSecond = 2,
    };

    private static SpotHer Hunter(SpotKill fight) => new("test", 8, "test", 0.01,
        new Dictionary<uint, SpotKill> { [1] = fight, [2] = fight with { Wcid = 2 } });

    [Fact]
    public void Only_outstanding_loss_and_mana_require_extra_time()
    {
        var kill = Fight with { PassiveHealth = 1, PassiveMana = 1 };
        // 8 s pass while casting and looting. Healing the remaining 2 HP takes
        // 1 s and 4 mana. Nine mana came back, so the bar still owes 15.
        Assert.Equal(1 + (15.0 / 4), kill.RestSeconds(2));
        Assert.Equal(0, kill.RestSeconds(14));
        Assert.Equal(15, Fight.RestSeconds(2)); // legacy ACE files have no passive rates
        Assert.Null((kill with { HealthPerSecond = 0 }).RestSeconds(2));
        Assert.Null((kill with { ManaPerSecond = 0 }).RestSeconds(2));
        Assert.Equal(0, (kill with { ManaPerSecond = 0 }).RestSeconds(14));
        var leveling = kill with { LevelHealth = 2, LevelMana = 8 };
        Assert.Equal(1, leveling.RestSeconds(2));
        Assert.Equal(0, leveling.RestSeconds(6));
    }

    [Fact]
    public void Healed_simulation_keeps_its_own_damage_costs_and_clock()
    {
        var actual = Hunter(Fight);
        var policy = Hunter(Fight with
        {
            ManaPerKill = 2, LossPerKill = 0, SecondsPerKill = 13, ManaPerSecond = 7, PassiveMana = 0.5,
        });
        var merged = RatedSpotHer.ForSimulation(actual, policy);
        Assert.Same(policy, merged.TargetPolicy);
        Assert.Equal(Fight with { ManaPerSecond = 7, PassiveMana = 0.5, Death = merged.Kills[1].Death }, merged.Kills[1]);
        Assert.Equal(4, actual.Kills[1].ManaPerSecond);
        Assert.Throws<ArgumentException>(() => RatedSpotHer.ForSimulation(actual, policy with { RunSkill = 9 }));
        Assert.Throws<ArgumentException>(() => RatedSpotHer.ForSimulation(actual, policy with { Level = 9 }));
        Assert.Throws<ArgumentException>(() => RatedSpotHer.ForSimulation(actual, policy with { Character = "other" }));
    }

    [Fact]
    public void The_simulation_times_the_live_targets_even_when_one_variant_rolls_slower()
    {
        var ground = GroundCatalog.Get("tusker-burrow") with { Targets = [] };
        MapSlot Slot(int i, uint id) => new(i, 1, id, "creature", 1, ground.Arrival.Cell, default, false);
        MapSlot[] slots = [Slot(1, 236), Slot(2, 22589)];
        SpotHer Sheet(double seconds, double risk) => Hunter(Fight) with
        {
            Kills = new Dictionary<uint, SpotKill>
            {
                [236] = Fight with { Wcid = 236 },
                [22589] = Fight with { Wcid = 22589, SecondsPerKill = seconds, Death = [risk] },
            },
        };

        var live = Sheet(6, 0);
        var slower = Sheet(6.5, 0);
        Assert.Single(RatedTargets.ForHunt(ground, slots, slower, 0)!);
        var matched = RatedSpotHer.ForSimulation(slower, live);
        Assert.Equal(2, RatedTargets.ForHunt(ground, slots, matched, 0)!.Count);
        Assert.Equal(6.5, matched.Kills[22589].SecondsPerKill);
        var rejected = RatedSpotHer.ForSimulation(Sheet(6.5, 0.02), live);
        Assert.Equal(236u, Assert.Single(RatedTargets.ForHunt(ground, slots, rejected, 0)!));
    }

    [Fact]
    public void Both_models_must_allow_the_pull()
    {
        var safe = Hunter(Fight);
        var risky = Hunter(Fight with { Death = [0, 0.02] });
        foreach (var combined in new[] { RatedSpotHer.ForSimulation(safe, risky), RatedSpotHer.ForSimulation(risky, safe) })
        {
            Assert.True(SpotRanking.Survives([1], combined));
            Assert.False(SpotRanking.Survives([1, 1], combined));
            Assert.False(SpotRanking.Survives([3], combined));
        }
    }

    [Fact]
    public void A_missing_mixed_fight_is_requested_and_a_measured_loss_is_respected()
    {
        var raw = Hunter(Fight);
        var planned = raw with { PackDeaths = new Dictionary<string, double> { ["1x1,2x1"] = 0 } };
        var asked = new HashSet<string>();
        Assert.Null(SpotRanking.Judge([2, 1], RatedSpotHer.ForSimulation(raw, planned), asked));
        Assert.Contains("1x1,2x1", asked);
        var unsafePack = raw with { PackDeaths = new Dictionary<string, double> { ["1x1,2x1"] = 0.02 } };
        Assert.False(SpotRanking.Survives([1, 2], RatedSpotHer.ForSimulation(unsafePack, planned)));
        Assert.False(SpotRanking.Survives([1, 2], RatedSpotHer.ForSimulation(planned, unsafePack)));
    }
}
