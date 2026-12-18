using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Tests.Session.Quartermaster;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// The stock of a hunt for a dropped item (<see cref="HuntStockRule"/>; the owner's ruling of 2026-11-26: enough Prismatic Tapers to all but guarantee the Atlan wand's 16 Pyreal Motes in one hunt). The live case is the sprint's
/// (cache/m6/sprint/run-fresh-r2/step3-levelup.log, 2026-11-26 UTC): three hunts for the motes, the first two ended on supplies (18:39:17 at 298 tapers, 20:22:13 at 299, under the trip line 300); the first, 17:10:12 to
/// 18:39:17, burned 439 tapers (737 to 298) over 222 Nubilous Golem kills. Proved, with no luck in it: the binomial's rows, the open hunt of the quest file from what she holds, the carrier the ground's spawn data reaches,
/// her own measure, the budget's hold with its cap by burden, and the counters' raise and its return. Not proved here: the model on her live sheet and the live buy (the lead's run).
/// </summary>
public sealed class HuntStockTests
{
    private const uint Mote = 6353, Bar = 6329, Nubilous = 23082, Magma = 199;
    private const uint Taper = GearKit.PrismaticTaperWcid;

    /// <summary>The first hunt's burn: 439 tapers over 222 Nubilous Golem kills.</summary>
    private static readonly HuntBurn Hunt1 = new(439.0 / 222, true, "the sprint's first hunt");

    private static Quest Atlan => QuestCatalog.All.First(q => q.Key == "atlan-wand");

    private static QuestStep Hunt => Atlan.Steps.First(s => s.Kind == QuestStepKind.HuntUntil);

    private static QuestCarrier Carrier => Hunt.Carriers!.First(c => c.Wcid == Nubilous);

    /// <summary>The fewest corpses for 16 motes at the quest file's shade 0.04: the count is the smallest whose chance reaches the confidence.</summary>
    [Theory]
    [InlineData(16, 0.04, 0.50, 392)]
    [InlineData(16, 0.04, 0.95, 574)]
    [InlineData(16, 0.04, 0.99, 663)]
    [InlineData(6, 0.04, 0.99, 324)] // 10 of the 16 held
    [InlineData(1, 0.04, 0.99, 113)]
    [InlineData(0, 0.04, 0.99, 0)]
    [InlineData(3, 1.0, 0.99, 3)] // a certain drop: one corpse an item
    public void The_fewest_corpses_is_the_smallest_count_whose_chance_reaches_the_confidence(int missing, double shade, double confidence, int corpses)
    {
        Assert.Equal(corpses, HuntStockRule.CorpsesFor(missing, shade, confidence));
        Assert.True(HuntStockRule.ChanceOf(corpses, shade, missing) >= confidence);
        if (corpses > missing)
        {
            Assert.True(HuntStockRule.ChanceOf(corpses - 1, shade, missing) < confidence);
        }
    }

    [Fact]
    public void The_chance_is_the_binomials_upper_tail_and_no_count_reaches_what_cannot_be_reached()
    {
        Assert.Equal(0.0176, HuntStockRule.ChanceOf(222, 0.04, 16), 4); // what she carried in the first hunt: 222 golem kills
        Assert.Equal(0.9901, HuntStockRule.ChanceOf(663, 0.04, 16), 4);
        Assert.Equal(0.04, HuntStockRule.ChanceOf(1, 0.04, 1), 9);
        Assert.Equal(1 - (0.96 * 0.96), HuntStockRule.ChanceOf(2, 0.04, 1), 9);
        Assert.Equal(0, HuntStockRule.ChanceOf(15, 0.04, 16)); // fewer corpses than items
        Assert.Equal(1, HuntStockRule.ChanceOf(0, 0.04, 0));
        Assert.Equal(0, HuntStockRule.ChanceOf(1000, 0, 1));
        Assert.Null(HuntStockRule.CorpsesFor(1, 0, 0.99)); // a shade of 0 never drops
        Assert.Null(HuntStockRule.CorpsesFor(1, 0.04, 1.0)); // certainty is never reached under a shade of 1
        Assert.Equal(0.99, HuntStockRule.Confidence);
    }

    [Fact]
    public void The_open_hunt_is_the_quest_files_hunt_until_counted_in_the_chains_equivalents()
    {
        var none = HuntStockRule.OpenHunt(Atlan, _ => 0);
        Assert.NotNull(none);
        Assert.Equal((Mote, 16, 0), (none.Value.Step.Item!.Wcid!.Value, none.Value.Step.Count!.Value, none.Value.Held));
        Assert.Equal("crater-caves", none.Value.Step.Ground);

        Assert.Equal(10, HuntStockRule.OpenHunt(Atlan, w => w == Mote ? 10 : 0)!.Value.Held);
        Assert.Equal(10, HuntStockRule.OpenHunt(Atlan, w => w == Bar ? 1 : w == Mote ? 2 : 0)!.Value.Held); // a bar is 8 motes: the station's own count
        Assert.Null(HuntStockRule.OpenHunt(Atlan, w => w == Mote ? 16 : 0)); // held already: no hunt, so no stock and no trip for it
        Assert.Null(HuntStockRule.OpenHunt(Atlan, w => w == Bar ? 2 : 0));
        Assert.Null(HuntStockRule.OpenHunt(WithoutCarriers(), _ => 0)); // a hunt that names no carriers has no shade to size by
    }

    private static Quest WithoutCarriers() => Atlan with
    {
        Steps = [.. Atlan.Steps.Select(s => s.Kind == QuestStepKind.HuntUntil ? s with { Carriers = null } : s)],
    };

    [Fact]
    public void The_carrier_is_the_highest_shade_the_hunts_walk_reaches()
    {
        var caves = GroundCatalog.Get("crater-caves");
        var nubilous = HuntBurnModel.SlotsReached(caves, Nubilous);
        Assert.Equal(24, nubilous); // the profile's respawn slots of 23082 in walkable cells (the quest file: "the 24 Nubilous Golems the walk reaches")
        var best = HuntStockRule.BestCarrier(Hunt.Carriers!, w => HuntBurnModel.SlotsReached(caves, w), out var why);
        Assert.Equal((Nubilous, 0.04), (best.Wcid, best.Shade));
        Assert.Contains("the highest shade among the carriers the walk reaches, 24 of its slots", why, StringComparison.Ordinal);

        var onlyMagma = HuntStockRule.BestCarrier(Hunt.Carriers!, w => w == Magma ? 3 : 0, out _);
        Assert.Equal((Magma, 0.01), (onlyMagma.Wcid, onlyMagma.Shade)); // a ground whose walk reaches the lesser carrier alone sizes on it
        var nowhere = HuntStockRule.BestCarrier(Hunt.Carriers!, _ => 0, out var named);
        Assert.Equal(Nubilous, nowhere.Wcid);
        Assert.Contains("places none of them on the walk", named, StringComparison.Ordinal);
    }

    [Fact]
    public void The_live_case_needs_1312_tapers_over_the_trip_line_and_ten_held_needs_641()
    {
        var need = HuntStockRule.Need("atlan-wand", Hunt, 0, Carrier, "test", Taper, "Prismatic Taper", Hunt1, 100)!;
        Assert.Equal((16, 663, 1312), (need.Missing, need.Corpses, need.Wares)); // 663 x 439 / 222 = 1311.07, rounded up
        Assert.Equal(0.99, need.Confidence);
        Assert.Equal(220, need.CorpsesWith(737 - 300)); // what she carried: 437 over the trip line 300
        Assert.Equal(0.0163, need.ChanceWith(737 - 300), 4);
        Assert.True(need.ChanceWith(need.Wares) >= 0.99);
        Assert.Equal(0, need.ChanceWith(-5)); // at or under the trip line no corpse is looted

        var partly = HuntStockRule.Need("atlan-wand", Hunt, 10, Carrier, "test", Taper, "Prismatic Taper", Hunt1, 100)!;
        Assert.Equal((6, 324, 641), (partly.Missing, partly.Corpses, partly.Wares));

        var line = need.Line();
        Assert.Contains("room kept under the load line for what the errand gains: 190 burden, none for Pyreal Bar (6329) (no copy held, so its burden is not known)", (need with { GainBurden = 190, GainUnknown = "Pyreal Bar (6329)" }).Line(), StringComparison.Ordinal);
        foreach (var part in new[] { "16 Pyreal Mote (6353)", "16 missing", "Nubilous Golem 23082 at 0.04", "create-list row 46840", "663 corpses", "0.99", "2026-11-26", "Prismatic Taper a corpse 1.977", "the sprint's first hunt", "burns 1312", "what the errand gains: 0 burden" })
        {
            Assert.Contains(part, line, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Her_own_measure_replaces_the_model_once_it_holds_the_corpses_one_item_takes()
    {
        var state = QuartersState.MageOf(60, 330, QuartersState.Book(6, fireSeven: false)).State;
        var memory = HuntStockMemory.For(state);
        Assert.Equal(25, HuntStockMemory.LeastCorpses(0.04));
        Assert.Null(memory.Measured("crater-caves", Taper, "Prismatic Taper", Carrier, out var none));
        Assert.Contains("no hunt on crater-caves has looted a Nubilous Golem corpse", none, StringComparison.Ordinal);

        memory.Begin("crater-caves", Taper, 737);
        var held = 737;
        for (var i = 0; i < 24; i++)
        {
            memory.Looted(Nubilous, held -= 2);
        }

        Assert.Null(memory.Measured("crater-caves", Taper, "Prismatic Taper", Carrier, out var few));
        Assert.Contains("48 Prismatic Taper over 24 looted Nubilous Golem corpse(s), under the 25", few, StringComparison.Ordinal);

        memory.Looted(Magma, held -= 3); // the other carrier's corpse: its casts' tapers count, its corpse does not
        memory.Looted(Nubilous, held += 100); // a stack looted: the count rose, nothing is added
        var burn = memory.Measured("crater-caves", Taper, "Prismatic Taper", Carrier, out _)!;
        Assert.True(burn.Measured);
        Assert.Equal(51.0 / 25, burn.PerCorpse, 9);
        Assert.Contains("51 burned over 25 looted Nubilous Golem corpses", burn.Source, StringComparison.Ordinal);
        Assert.Null(memory.UseOn("tusker-armory", Taper, Nubilous)); // another ground's hunts are not this one's

        memory.Begin("crater-caves", Taper, 1000); // the next hunt adds to the same record
        memory.Looted(Nubilous, 990);
        Assert.Equal((26, 61), (memory.UseOn("crater-caves", Taper, Nubilous)!.Corpses, memory.UseOn("crater-caves", Taper, Nubilous)!.Burned));
    }

    [Fact]
    public void The_models_corpse_is_each_kinds_slots_over_the_carriers_times_its_casts_and_its_burn()
    {
        var carrier = new HuntBurnKind("Nubilous Golem", 24, "Lightning Bolt VI", 2.5, 0.8);
        var wisp = new HuntBurnKind("Cursed Wisp", 4, "Whirling Blade VI", 3.0, 0.8);
        Assert.Equal(2.0, HuntBurnModel.PerCorpse(24, [carrier]), 9);
        Assert.Equal(2.0 + (4.0 / 24 * 3.0 * 0.8), HuntBurnModel.PerCorpse(24, [carrier, wisp]), 9);
        Assert.Equal(2.5 * 0.8, HuntBurnModel.PerCorpse(0, [carrier with { Slots = 1 }]), 9); // no slot data: the carrier alone
    }

    // ------------------------------------------------------------------------------------------------ the visit's budget

    private const int Capacity = 22_500;

    /// <summary>The visit of 16:51:29 UTC before the first hunt: "her burden 23612 less the loot to sell 7908 and the supplies weighed 5790 leaves 9914 fixed".</summary>
    private const long Fixed = 9_914, Sale = 7_908;

    /// <summary>The lines of that visit that held anything: 481 tapers of keep 850 over the trip line 300 (burden 6 each), 98 Pyreal and 28 Platinum Scarabs, the four foci.</summary>
    private static IReadOnlyList<PackLine> Lines(int tapers = 481) =>
    [
        new(Taper, "Prismatic Taper", PackLineKind.Stock, tapers, 850, 300, 6, false),
        new(690, "Pyreal Scarab", PackLineKind.Town, 98, 100, 3, 4, false),
        new(8897, "Platinum Scarab", PackLineKind.Town, 28, 100, 6, 4, false),
        new(15268, "Foci of Enchantment", PackLineKind.Held, 1, 1, 0, 400, false),
        new(15269, "Foci of Artifice", PackLineKind.Held, 1, 1, 0, 400, false),
        new(15270, "Foci of Verdancy", PackLineKind.Held, 1, 1, 0, 400, false),
        new(15271, "Foci of Strife", PackLineKind.Held, 1, 1, 0, 400, false),
    ];

    /// <summary>That visit's measure: 54.5 minutes, 317 tapers and 2 of each scarab used, the loot wanted 8,848.</summary>
    private static PackUseMeasure Measure => new(54.5, new Dictionary<uint, int> { [Taper] = 317, [690] = 2, [8897] = 2 }, 8_848, 8_848, 0, 0, 0);

    private static PackBudget Plan(int capacity, IReadOnlyList<PackLine> lines, PackErrandNeed? errand, PackUseMeasure? measure) =>
        PackBudgetRule.Plan(capacity, 100, Fixed + Sale + lines.Sum(l => (long)l.Held * l.Unit), Sale, lines, measure, errand: errand);

    [Fact]
    public void The_visit_before_the_hunt_buys_to_the_trip_line_plus_the_need_instead_of_75_minutes_of_her_use()
    {
        var without = Plan(Capacity, Lines(), null, Measure);
        Assert.Equal(737, without.Cuts.First(c => c.Line.Wcid == Taper).Target); // the live line: "cut Prismatic Taper (20631, Stock): 850 -> 737"
        Assert.Null(without.Errand);
        Assert.Null(without.ErrandKeep);

        var with = Plan(Capacity, Lines(), new PackErrandNeed(Taper, 1312, 100, "atlan-wand"), Measure);
        var hold = with.Errand!;
        Assert.Equal((1612, 1612, 737), (hold.Want, hold.Least, hold.Without)); // its line 300 and the hunt's 1312
        Assert.False(hold.LoadCapped);
        Assert.Equal(1612, with.ErrandKeep);
        Assert.True(with.Fixed + with.Planned <= with.Line); // never over the load line
        var line = hold.Line(with.ErrandKeep!.Value);
        Assert.Contains("its line 300 and the hunt's 1312 = 1612", line, StringComparison.Ordinal);
        Assert.Contains("this visit buys to 1612, not 737", line, StringComparison.Ordinal);
        Assert.DoesNotContain("capped", line, StringComparison.Ordinal);
        Assert.Empty(with.Holds); // the errand's hold is not the scarab stock's
    }

    [Fact]
    public void The_load_line_caps_the_buy_by_name_with_what_fits()
    {
        // Strength 20 points lower: a capacity of 19,500 (150 a point)
        var capped = Plan(19_500, Lines(), new PackErrandNeed(Taper, 1312, 100, "atlan-wand"), Measure);
        var hold = capped.Errand!;
        Assert.True(hold.LoadCapped);
        Assert.Equal(1612, hold.Want);
        Assert.InRange(hold.Least, 738, 1611);
        Assert.Equal(hold.Fits, hold.Least);
        Assert.Equal(hold.Least, capped.ErrandKeep);
        Assert.True(capped.Fixed + capped.Planned <= capped.Line);
        Assert.True(capped.Line - capped.Fixed - capped.Planned < 6); // not one more taper fits
        Assert.Contains($"capped by burden: the load line 19500 holds {hold.Fits}, {1612 - hold.Fits} short of the need", hold.Line(hold.Least), StringComparison.Ordinal);

        // the confidence the capped stock gives, from the same need the autopilot stated
        var need = HuntStockRule.Need("atlan-wand", Hunt, 0, Carrier, "test", Taper, "Prismatic Taper", Hunt1, 100)!;
        var chance = need.ChanceWith(hold.Least - 300);
        Assert.InRange(chance, 0.0164, 0.9899);

        // the burden the errand's own steps gain is left free under the line: two Pyreal Bars, 200 by the world DB's burdens, are 34 tapers' room
        var reserved = Plan(19_500, Lines(), new PackErrandNeed(Taper, 1312, 100, "atlan-wand", Reserve: 200), Measure);
        Assert.Equal(hold.Fits - 34, reserved.Errand!.Fits);
        Assert.True(reserved.Line - reserved.Fixed - reserved.Planned >= 200);
        Assert.Contains("200 burden kept for what the errand gains", reserved.Errand.Line(reserved.Errand.Least), StringComparison.Ordinal);

        // the hunt's own ground with a lower load line caps it too: the lower of the two lines is the cap
        var lower = Plan(Capacity, Lines(), new PackErrandNeed(Taper, 1312, 80, "atlan-wand"), Measure).Errand!;
        Assert.True(lower.LoadCapped);
        Assert.Equal(18_000, lower.LoadLine);
    }

    [Fact]
    public void Enough_held_or_a_small_need_raises_nothing_and_a_ware_no_line_holds_is_named()
    {
        var held = Plan(Capacity, Lines(tapers: 1700), new PackErrandNeed(Taper, 1312, 100, "atlan-wand"), Measure);
        Assert.Equal(1700, held.ErrandKeep); // never sold down: she holds more than the need
        Assert.Equal(1700, held.Errand!.Least);

        var small = Plan(Capacity, Lines(), new PackErrandNeed(Taper, 100, 100, "atlan-wand"), Measure);
        Assert.Equal((400, 737, 737), (small.Errand!.Want, small.Errand.Least, small.ErrandKeep)); // 75 minutes of her use already covers it

        var unmeasured = Plan(Capacity, Lines(), new PackErrandNeed(Taper, 1312, 100, "atlan-wand"), null);
        Assert.Equal(PackBudgetVerdict.Unmeasured, unmeasured.Verdict);
        Assert.Equal(1612, unmeasured.ErrandKeep); // the session's first visit: the profile's keeps, and the errand's stock over them

        var none = Plan(Capacity, Lines(), new PackErrandNeed(7299, 50, 100, "atlan-wand"), Measure);
        Assert.NotNull(none.Errand!.Unmet);
        Assert.Null(none.ErrandKeep);
        Assert.Contains("no line of the visit holds the ware", none.Errand.Line(0), StringComparison.Ordinal);
        var carried = Plan(Capacity, [.. Lines().Select(l => l.Wcid == Taper ? l with { Kind = PackLineKind.Held } : l)], new PackErrandNeed(Taper, 1312, 100, "atlan-wand"), Measure);
        Assert.Contains("not one a visit buys", carried.Errand!.Unmet, StringComparison.Ordinal);
    }

    [Fact]
    public void The_counters_keep_is_raised_for_the_visits_buy_list_and_comes_back_after_it()
    {
        var counters = new LogisticsCounters(GroundCatalog.Get("tusker-armory"));
        var i = Enumerable.Range(0, counters.LineCount).First(n => counters.LineAt(n).Wcid == Taper);
        Assert.Equal((850, 25), (counters.LineAt(i).Keep, counters.LineAt(i).TripUnder)); // the profile's keep and the default trip line, before any count reads her file
        Assert.False(counters.RaiseKeep(i, 850));
        Assert.True(counters.RaiseKeep(i, 1612));
        Assert.Equal(1612, counters.LineAt(i).Keep);
        counters.UncutKeeps();
        Assert.Equal(850, counters.LineAt(i).Keep);
        counters.UncutKeeps();
        Assert.Equal(850, counters.LineAt(i).Keep);

        Assert.True(counters.CutKeep(i, 737)); // a cut and a raise in one visit both come back
        Assert.True(counters.RaiseKeep(i, 900));
        counters.UncutKeeps();
        Assert.Equal(850, counters.LineAt(i).Keep);
    }
}

/// <summary>
/// The model of a corpse before she has hunted the ground (<see cref="HuntBurnModel"/>), on the retail SpellTable, against the simulator on her saved sheet: <c>pwsh -File tools\fight-sim.ps1 matchup 23082 --her Qwinnie</c>
/// (2026-11-26, level 69, War Magic 374; the Nubilous Golem of health 275 and Magic Defense 187): Lightning Bolt VI 2.51 casts a kill. The model reads 2.45 there (no caster in her hands here, so no mastery bonus, as on the simulator's sheet;
/// what the golem regenerates between her casts is not counted, <c>ApproachCost.BoltKill</c>), and the walk reaches 24 Nubilous Golem and 4 Cursed Wisp slots.
/// </summary>
public sealed class HuntBurnModelDatTests(Lifestone.Data.Tests.DatSetFixture fixture, Xunit.Abstractions.ITestOutputHelper output) : IClassFixture<Lifestone.Data.Tests.DatSetFixture>
{
    private const uint Nubilous = 23082, WarFocus = 15271;
    private const uint Taper = Lifestone.Data.Magic.SpellFormulaRules.PrismaticTaperId;

    [Lifestone.Data.Tests.RequiresDatsFact]
    public void The_model_reads_her_bolt_on_each_kind_the_walk_reaches_and_the_tapers_a_cast_burns()
    {
        var spells = Lifestone.Data.Magic.SpellTableData.Load(fixture.Dats).Spells;
        var caves = GroundCatalog.Get("crater-caves");
        var carrier = QuestCatalog.All.First(q => q.Key == "atlan-wand").Steps.First(s => s.Kind == QuestStepKind.HuntUntil).Carriers!.First(c => c.Wcid == Nubilous);
        var rig = QuartersState.MageOf(69, 374, QuartersState.Book(6, fireSeven: false));
        Assert.Null(HuntBurnModel.Of(rig.State, caves, carrier, spells, Taper, "Prismatic Taper", 0.95, out var noFocus));
        Assert.Contains("holds no War Magic focus", noFocus, StringComparison.Ordinal); // without the focus her bolts burn the account's formula: no model, said by name

        var focus = rig.NextGuid();
        rig.Arrive(focus, "Foci of Strife", WarFocus, 0x80, 1);
        rig.Put(focus);
        rig.Tick();
        var burn = HuntBurnModel.Of(rig.State, caves, carrier, spells, Taper, "Prismatic Taper", 0.95, out var why);
        Assert.True(burn is not null, why);
        Assert.False(burn.Measured);
        Assert.Contains(HuntBurnModel.OtherCasts, burn.Source, StringComparison.Ordinal); // what the model does not count is named in every line that uses it

        var number = @"(?<casts>[0-9.]+) casts of (?<bolt>[A-Za-z ]+) a kill, (?<burn>[0-9.]+) a cast";
        var golem = System.Text.RegularExpressions.Regex.Match(burn.Source, @"Nubilous Golem 24 slot\(s\), " + number);
        var wisp = System.Text.RegularExpressions.Regex.Match(burn.Source, @"Cursed Wisp 4 slot\(s\), " + number);
        Assert.True(golem.Success && wisp.Success, burn.Source);
        static double N(System.Text.RegularExpressions.Match m, string group) => double.Parse(m.Groups[group].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("Lightning Bolt VI", golem.Groups["bolt"].Value); // fire does nothing to it; the line that hits it hardest from her book
        Assert.InRange(N(golem, "casts"), 2.51 * 0.9, 2.51 * 1.1); // the simulator's 2.51 casts a kill

        // the tapers a cast: the foci formula's taper slots, each burned at ACE's ComponentLoss x CDM x Power / skill, from the dat's own rows
        var bolt = spells[WarSpellData.BoltLineIds["electric"][5]];
        Assert.Equal("Lightning Bolt VI", bolt.Name);
        Assert.True(Lifestone.Data.Magic.ComponentWeenies.TryGetByComponent(Taper, out var taper));
        var perCast = 4 * Math.Min(1.0, bolt.ComponentLoss * (double)taper.Cdm * bolt.Power / 374);
        Assert.Equal(perCast, Lifestone.Client.Session.Scenarios.GearCasts.FociBurnPerCast(bolt, Taper, 374), 9);
        Assert.Equal(perCast, N(golem, "burn"), 3);

        Assert.InRange(burn.PerCorpse - ((N(golem, "casts") * N(golem, "burn")) + (4.0 / 24 * N(wisp, "casts") * N(wisp, "burn"))), -0.01, 0.01); // the line prints its casts to two places
        output.WriteLine(burn.Source);
    }
}
