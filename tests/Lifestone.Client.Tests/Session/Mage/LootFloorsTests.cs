using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The owner's loot floors (<see cref="LootFloors"/>, her settings file's <c>[Loot]</c> section; docs/loot-table.md, "Her loot floors"): which line a ground takes, the pair after the cut-over from the buff bot, the same figures
/// whether the fight starts with them or lays them at a corpse, the payout a burden unit and the smallest coin pile in the plan, the lines a first file carries, and the offline search behind the lines.
/// </summary>
public sealed class LootFloorsTests
{
    private const uint Money = 0x40;

    private const string Holding = "tusker-holding";
    private const string Armory = "tusker-armory";
    private const string Dryreach = "dryreach-tumerok-siege";

    [Fact]
    public void A_level_95_kill_task_rejects_the_Dryreach_cup_but_keeps_valuable_and_protected_finds()
    {
        var state = new GameState { Policy = CharacterPolicy.Of(AutopilotSettingsFile.Sprint()) };
        state.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 95;
        BuffBotCover.For(state).SetSelfBuffs(true);
        var fight = new FightOptions { Ground = Dryreach, Loot = true, KillTask = true };
        var rules = new MageLootRules(fight.EffectiveLootThresholds).WithLiveFloors(state, fight.Ground, fight.QuestLoot);
        Assert.Equal(Armory, rules.Thresholds.OwnerFloor?.Key);
        var plan = rules.Plan("Corpse of Tumerok Gladiator", "Amy",
        [
            new MageLootItem(1, "Cup", 0x100, 383, 35, Wcid: 148),
            new MageLootItem(2, "Royal Atlatl", 0x100, 534, 345),
            new MageLootItem(3, "Leather Cuirass", 0x2, 21202, 453), // below 21000 at the town buyer
            new MageLootItem(4, "Ring", 0x8, 26000, 15),
            new MageLootItem(5, "Trophy", 0x80, 1, 5, KeepAside: MageLootRules.QuestWantPrefix + "123"),
            new MageLootItem(6, "Leather Sleeves", 0x2, 320, 80,
                Gear: new SelfEquipChoice(SelfEquipKind.Replace, 6, "Leather Sleeves", 0, 0, "upgrade")),
            new MageLootItem(7, "Spare", 0x1, 200, 30, Salvage: SalvageMode.On),
            new MageLootItem(8, "Rare", 0x80, 1, 5, Rare: true),
            new MageLootItem(9, "Pyreal", Money, 2000, 0),
        ], 0, 28950, 61);
        Assert.Equal([4u, 5u, 6u, 7u, 8u], plan.Kept.Order());
        Assert.Equal(MageLootVerdict.Payout, plan.VerdictOf(1));
        Assert.Equal(MageLootVerdict.SmallCoinPile, plan.VerdictOf(9));
    }

    [Fact]
    public void Quest_floors_follow_level_buffs_and_reload_without_changing_an_unlisted_plain_hunt()
    {
        var state = new GameState { Policy = CharacterPolicy.Of(AutopilotSettingsFile.Sprint()) };
        var fight = JourneyStations.DenFightOptions(QuestStation.FightSpec("hunt", Dryreach, [123], "item:123x1"), new FightOptions(), []);
        var rules = new MageLootRules(fight.EffectiveLootThresholds);
        MageLootThresholds Read() => rules.WithLiveFloors(state, fight.Ground, fight.QuestLoot).Thresholds;

        state.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 35;
        Assert.Equal("tusker-abode", Read().OwnerFloor?.Key);
        state.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 95;
        Assert.Equal(12500L, Read().MinPayout);
        BuffBotCover.For(state).SetSelfBuffs(true);
        Assert.Equal(21000L, Read().MinPayout);
        Assert.Null(rules.WithLiveFloors(state, Dryreach, quest: false).Thresholds.OwnerFloor);
        state.Policy = Policies.Of("plays_as = climber", "[Loot]", "tusker-armory = 16000, 15");
        Assert.Equal(16000L, Read().MinPayout);
        state.Policy = Policies.Of("plays_as = climber", "[Loot]", "tusker-armory = 16000, 15", "default = 7000, 3");
        Assert.Equal(7000L, Read().MinPayout);
        state.Policy = Policies.Of("plays_as = climber", "[Loot]", "tusker-armory = 16000, 15", "default = 7000, 3", Dryreach + " = 0, 0");
        Assert.Equal(Dryreach, Read().OwnerFloor?.Key);
        Assert.Equal(0L, Read().MinPayout);
        state.Policy = Policies.Of("plays_as = climber", "[Loot]", "smallest_coin_pile = off");
        Assert.Null(Read().OwnerFloor);
    }

    [Fact]
    public void A_swordsmans_quest_floors_are_his_own_ladders()
    {
        var state = new GameState { Policy = Policies.Of("plays_as = fighter", "[Loot]", "tusker-cave = 6500, 0", "tusker-abode = 12500, 0") };
        var fight = JourneyStations.DenFightOptions(QuestStation.FightSpec("hunt", Dryreach, [123], "item:123x1"), new FightOptions(), []);
        var rules = new MageLootRules(fight.EffectiveLootThresholds);
        foreach (var (level, ground, floor) in new[] { (15, "tusker-cave", 6500L), (32, "tusker-abode", 12500L) })
        {
            state.Self.Qualities.Ints[PlayerQualities.LevelProperty] = level;
            var laid = rules.WithLiveFloors(state, fight.Ground, fight.QuestLoot).Thresholds;
            Assert.Equal((ground, floor), (laid.OwnerFloor?.Key, laid.MinPayout));
            Assert.Null(rules.WithLiveFloors(state, fight.Ground, quest: false).Thresholds.OwnerFloor);
        }
    }

    private static LootFloors Floors(bool groundLine, bool defaultLine, long coin = 0) => new(
        coin,
        groundLine ? new Dictionary<string, LootFloorLine>(StringComparer.Ordinal) { [Holding] = LootFloorLine.Parse("12750, 10 | 21000, 15")!, [Armory] = LootFloorLine.Parse("12500, 10")! } : new Dictionary<string, LootFloorLine>(StringComparer.Ordinal),
        defaultLine ? LootFloorLine.Parse("9000, 5 | 18000, 20") : null);

    /// <summary>
    /// One rule through two callers: the fight's starting figures (<see cref="FightOptions.LootThresholdsFor"/>) and the corpse plan's lay with the live cut-over (<see cref="MageLootRules.WithFloors"/> over the fight's
    /// <see cref="FightOptions.EffectiveLootThresholds"/>) give the same figures: the ground's own line, else the default, else the loot rule's own default floor and no payout floor; the second pair once she buffs herself.
    /// </summary>
    [Theory]
    [InlineData(Holding, true, true, false, 12750L, 10, "tusker-holding")]
    [InlineData(Holding, true, true, true, 21000L, 15, "tusker-holding")]
    [InlineData(Armory, true, false, true, 12500L, 10, "tusker-armory")] // a line with one pair keeps it after the cut-over
    [InlineData(Holding, false, true, false, 9000L, 5, "default")]
    [InlineData(Holding, false, true, true, 18000L, 20, "default")]
    [InlineData(Holding, false, false, true, 0L, 0, null)] // neither: no payout floor, the rule's own value per burden floor
    public void A_ground_takes_its_line_else_the_default_else_its_own_figures_by_both_callers(string ground, bool groundLine, bool defaultLine, bool selfBuffs, long payout, int perBurden, string? key)
    {
        var floors = Floors(groundLine, defaultLine);
        var fight = new FightOptions { Loot = true, Ground = ground, LootFloors = floors };
        var atStart = fight.LootThresholdsFor(selfBuffs);
        var atCorpse = new MageLootRules(fight.EffectiveLootThresholds).WithFloors(floors, ground, selfBuffs).Thresholds;

        foreach (var t in new[] { atStart, atCorpse })
        {
            Assert.Equal((payout, (double)perBurden, key), (t.MinPayout, t.MinPayoutPerBurden, t.OwnerFloor?.Key));
            Assert.Equal(key is null ? MageLootThresholds.DefaultMinValuePerBurden : 0.0, t.MinValuePerBurden); // a line replaces the value per burden floor; the rule's default stands without one
            Assert.Equal(selfBuffs && key is not null && (key != Armory), t.OwnerFloor?.OwnBuffs ?? false);
        }

        Assert.Equal((atStart.ToString(), atStart.OwnerFloor), (atCorpse.ToString(), atCorpse.OwnerFloor));
        var other = new FightOptions { Loot = true, Ground = ground }.EffectiveLootThresholds;
        Assert.Equal((other.MaxItemBurden, other.LoadLinePercent, other.SellableItemTypes, other.SlotsKeptFree), (atStart.MaxItemBurden, atStart.LoadLinePercent, atStart.SellableItemTypes, atStart.SlotsKeptFree)); // every other figure stays
    }

    /// <summary>
    /// Every ground prices an item at its buyers' rates, with a loot section in its profile or without one, as the offline search that works out the lines does (tools/loot-table Sampler prices at the ground's buyers):
    /// a line's least payout is the same payout on the Armory and the Abode, which have no loot section, as on the Holding, which has one. A 12,500 Silver Pea at the six Holtburg buyers' 0.9 (the profiles' buy_price)
    /// pays 11,250, under the Armory's 12,500. Both callers.
    /// </summary>
    [Theory]
    [InlineData(Armory)]
    [InlineData("tusker-abode")]
    [InlineData(Holding)]
    public void Every_ground_prices_an_item_at_its_buyers_rates_by_both_callers(string ground)
    {
        var floors = Floors(groundLine: true, defaultLine: true);
        var fight = new FightOptions { Loot = true, Ground = ground, LootFloors = floors };
        var atStart = fight.LootThresholdsFor(selfBuffs: false);
        var atCorpse = new MageLootRules(fight.EffectiveLootThresholds).WithFloors(floors, ground, selfBuffs: false).Thresholds;
        var buyers = Lifestone.Client.Session.Grounds.GroundCatalog.Get(ground).LootBuyers;
        Assert.NotEmpty(buyers);

        foreach (var t in new[] { atStart, atCorpse })
        {
            Assert.Equal(buyers, t.Buyers);
            Assert.All(buyers, b => Assert.Equal(11250L, t.PayoutOf(b.ItemTypes & (~b.ItemTypes + 1), 12500)));
        }
    }

    /// <summary>A plain fight, with no settings file, has no floors of a ground's own: the loot rule's default floor and no payout floor on every ground, the den's too.</summary>
    [Theory]
    [InlineData(Holding)]
    [InlineData("black-spawn-den-aluvian")]
    [InlineData("holtburg-outskirts")]
    public void A_fight_with_no_settings_file_keeps_the_rule_s_own_floors_on_every_ground(string ground)
    {
        var t = new FightOptions { Loot = true, Ground = ground }.EffectiveLootThresholds;
        Assert.Equal((MageLootThresholds.DefaultMinValuePerBurden, 0L, 0, null), (t.MinValuePerBurden, t.MinPayout, t.MinPayoutPerBurden, t.OwnerFloor));
    }

    /// <summary>The factory's fights carry the policy's floors, so the den hunt, a quest's sub-fight and the death station's composed fight read the same section.</summary>
    [Fact]
    public void The_policy_s_floors_reach_the_journey_s_fight_options()
    {
        static FightOptions Fight(IStationFactory factory) => (FightOptions)factory.GetType().GetField("_fight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(factory)!;
        var settings = AutopilotSettingsFile.FirstClimber();
        settings.LootLines[Armory] = LootFloorLine.Parse("12000, 15")!;
        var floors = Fight(JourneyStations.Create(JourneyPlans.Climber, [], null, null, null, CharacterPolicy.Of(settings))).LootFloors;
        Assert.Equal((new LootFloorPair(12000, 15), new LootFloorPair(0, 9)), (floors!.LineFor(Armory)!.Value.Line.WithBot, floors.LineFor("holtburg-outskirts")!.Value.Line.WithBot));
        Assert.Null(Fight(JourneyStations.Create(JourneyPlans.Climber, [], null, null, null, CharacterPolicy.Other)).LootFloors);
    }

    [Theory]
    [InlineData(299L, MageLootVerdict.SmallCoinPile)]
    [InlineData(300L, MageLootVerdict.Pyreals)]
    [InlineData(5000L, MageLootVerdict.Pyreals)]
    public void A_coin_pile_under_the_smallest_is_left_with_its_reason(long pile, MageLootVerdict verdict)
    {
        var rules = new MageLootRules(new MageLootThresholds()).WithFloors(new LootFloors(300, new Dictionary<string, LootFloorLine>(), null), Armory, false);
        var plan = rules.Plan("Corpse of Armored Tusker", "Amy", [new MageLootItem(1, "Pyreal", Money, pile, 0)], 0, 1500, 5);
        Assert.Equal(verdict, plan.VerdictOf(1));
        if (verdict == MageLootVerdict.SmallCoinPile)
        {
            Assert.Empty(plan.Kept);
            Assert.Contains("a coin pile under 300 pyreals (smallest_coin_pile)", Assert.Single(plan.DecisionLines()), StringComparison.Ordinal);
            Assert.Contains("small_coin_piles=1", plan.Summary(), StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal([1u], plan.Kept);
        }
    }

    [Fact]
    public void The_mote_hunt_filters_plain_sales_without_losing_motes_or_upgrades()
    {
        var floors = AutopilotSettingsFile.Sprint().LootFloorsOf();
        var fight = new FightOptions { Loot = true, Ground = "crater-caves", LootFloors = floors };
        var thresholds = fight.LootThresholdsFor(selfBuffs: false);
        Assert.Equal((10500L, 50.0), (thresholds.MinPayout, thresholds.MinPayoutPerBurden));
        var rules = new MageLootRules(fight.EffectiveLootThresholds).WithFloors(floors, fight.Ground, true);
        var plan = rules.Plan("Corpse of Nubilous Golem", "Amy",
        [
            new MageLootItem(1, "Ring", 0x8, 2371, 15),
            new MageLootItem(2, "Heavy Mail", 0x2, 13000, 400),
            new MageLootItem(3, "Ring", 0x8, 13000, 15),
            new MageLootItem(4, "Pyreal Mote", 0x80, 10, 1) { KeepAside = MageLootRules.QuestWantPrefix + "mote" },
            new MageLootItem(5, "Leather Sleeves", 0x2, 10528, 437,
                Gear: new SelfEquipChoice(SelfEquipKind.Replace, 5, "Leather Sleeves", 0, 0, "replaces the worn sleeves")),
        ], 21305, 24000, 74);
        Assert.Equal(MageLootVerdict.Payout, plan.VerdictOf(1));
        Assert.Equal(MageLootVerdict.Payout, plan.VerdictOf(2));
        Assert.Equal([3u, 4u, 5u], plan.Kept.Order());
    }

    [Fact]
    public void Coin_off_leaves_every_pile_whatever_its_size()
    {
        var rules = new MageLootRules(new MageLootThresholds()).WithFloors(new LootFloors(MageLootThresholds.NoCoin, new Dictionary<string, LootFloorLine>(), null), Armory, false);
        var plan = rules.Plan("Corpse of Armored Tusker", "Amy", [new MageLootItem(1, "Pyreal", Money, 4953, 0), new MageLootItem(2, "Pyreal", Money, null, 0)], 0, 1500, 5);
        Assert.Equal((MageLootVerdict.SmallCoinPile, MageLootVerdict.SmallCoinPile), (plan.VerdictOf(1), plan.VerdictOf(2)));
        Assert.Empty(plan.Kept);
        Assert.All(plan.DecisionLines(), l => Assert.Contains("coin is left (smallest_coin_pile = off)", l, StringComparison.Ordinal));
    }

    [Fact]
    public void A_line_s_payout_a_burden_unit_leaves_a_heavy_item_that_pays_enough_and_names_the_line()
    {
        var rules = new MageLootRules(new MageLootThresholds()).WithFloors(Floors(true, false), Armory, false); // 12500, 10
        var plan = rules.Plan("Corpse of Armored Tusker", "Amy", [new MageLootItem(1, "Heavy Mail", 0x2, 13000, 1400), new MageLootItem(2, "Ring", 0x8, 13000, 20), new MageLootItem(3, "Cheap Ring", 0x8, 12000, 20)], 0, 5000, 20);
        Assert.Equal((MageLootVerdict.Payout, MageLootVerdict.Keep, MageLootVerdict.Payout), (plan.VerdictOf(1), plan.VerdictOf(2), plan.VerdictOf(3)));
        Assert.Contains("under her [Loot] line tusker-armory: payout at least 12500 and 10 a burden unit", plan.DecisionLines().First(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The lines a first file carries are one list (<see cref="AutopilotSettingsFile.FirstLootLines"/>): Qwinnie's, Winnie's and Dora's files hold the same lines, every one a ground of the catalog. The grounds whose old figures
    /// were carried take them as payout: the value a burden unit times the buyers' 0.9, the least payout as it was. Only the coin differs: Qwinnie's is off (the owner, 2026-12-17).
    /// </summary>
    [Fact]
    public void Every_first_file_carries_the_same_lines_and_the_old_ground_figures_as_payout()
    {
        static string Lines(AutopilotSettings s) => string.Join("; ", s.LootLines.Select(l => l.Key + " = " + l.Value));
        var sprint = AutopilotSettingsFile.Sprint();
        Assert.Equal(Lines(sprint), Lines(AutopilotSettingsFile.FirstClimber()));
        Assert.Equal(Lines(sprint), Lines(AutopilotSettingsFile.FirstTestClimber()));
        Assert.Equal(AutopilotSettingsFile.FirstLootLines.Select(l => l.Ground + " = " + l.Line), sprint.LootLines.Select(l => l.Key + " = " + l.Value));
        Assert.All(sprint.LootLines.Keys, k => Assert.NotNull(Lifestone.Client.Session.Grounds.GroundCatalog.Get(k)));
        Assert.Equal("0, 4", sprint.LootLines["holtburg-redoubt"].ToString());
        Assert.All(new[] { "holtburg-outskirts", "tusker-retreat", "tusker-burrow" }, k => Assert.Equal("0, 9", sprint.LootLines[k].ToString()));
        Assert.Equal("4000, 54", sprint.LootLines["black-spawn-den-sho"].ToString());
        Assert.All(Lifestone.Client.Session.Grounds.GroundCatalog.Get("black-spawn-den-sho").LootBuyers, b => Assert.Equal(0.9, b.Rate)); // the rate the conversion used
        Assert.Equal((MageLootThresholds.NoCoin, 0L, 0L), (sprint.SmallestCoinPile, AutopilotSettingsFile.FirstClimber().SmallestCoinPile, AutopilotSettingsFile.FirstTestClimber().SmallestCoinPile));
    }

    /// <summary>
    /// The search over a hand-made table of 10 corpses: a 6000 ring of burden 10 (600 a burden unit), a 5000 gem of burden 500 (10), a 2000 trinket of burden 10 (200), and a 9000 component that takes no slot. Over 10 corpses
    /// with 2 sale slots the best is the ring and the gem (11000) at the lowest least payout that leaves the trinket, 2250, and any payout a burden unit up to 10; a tie goes to the higher, so 10. With a burden room under
    /// the gem's 510 with the ring, a payout a burden unit over 10 leaves the gem and keeps the ring and the trinket (8000), the best that fits; every step from 15 to 50 keeps the same, so the tie takes 50.
    /// </summary>
    [Fact]
    public void The_search_keeps_the_most_payout_that_fits_and_a_tie_takes_the_higher_payout_a_burden_unit()
    {
        var table = new LootTable
        {
            Ground = "test",
            Creatures = ["1 a creature x1"],
            Corpses = 10,
            Seed = 0,
            Source = "hand-made",
            ItemsPerCorpse = 0.4,
            PayoutPerCorpse = 2200,
            Rows = [],
            Steps = [],
            Sold = [[6000, 10, 1], [5000, 500, 1], [2000, 10, 1], [9000, 5, 0]],
        };
        Assert.Equal(new LootFloorPick(new LootFloorPair(2250, 10), 2, 510, 11000), LootFloorSearch.Best(table, 10, 2, 20000));
        Assert.Equal(new LootFloorPick(new LootFloorPair(0, 50), 2, 20, 8000), LootFloorSearch.Best(table, 10, 2, 400));
        Assert.Null(LootFloorSearch.Best(table, 10, -1, 20000));
        Assert.Equal(new LootFloorPick(new LootFloorPair(0, 10), 6, 1040, 26000), LootFloorSearch.Best(table, 20, 6, 20000)); // twice the corpses: every slot-using item twice, the tie to 10

        // The sale slots: 78 free at the start, 21 of the 102 left empty at 80%, 0.0506 a corpse kept to look over 217 corpses, 2 for salvage bags (run m6r18's Armory row).
        Assert.Equal(78 - 21 - (0.0506 * 217) - 2, LootFloorSearch.SaleSlots(78, 0.0506, 217, 80), 9);
    }
}
