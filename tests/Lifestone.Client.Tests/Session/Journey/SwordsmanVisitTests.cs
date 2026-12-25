using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Client.Tests.Session.Mage;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>What a swordsman's town visit leaves him to heal with, when the coin comes from the loot he sells on it (docs/hazzard.md, "What he carries").</summary>
[Collection(SharedComponentNeedsCollection.Name)]
public sealed class SwordsmanVisitTests : IDisposable
{
    private const uint Handy = 628;
    private const uint Adept = 629;
    private const uint Ruby = 2413;
    private const uint Writable = 0x2000;
    private const string Lodge = "tusker-lodge";
    private const string Cave = "tusker-cave";
    private const string Redoubt = "holtburg-redoubt";

    private readonly BurnPlan _before = ComponentNeeds.Shared.Plan;

    public SwordsmanVisitTests() => ComponentNeeds.Shared.StatePlan(BurnPlan.Empty);

    public void Dispose() => ComponentNeeds.Shared.StatePlan(_before);

    /// <summary>
    /// A trip on the Lodge may spend 60 percent of the purse, and one on the Cave all of it. On arrival the coin pays no Adept kit or a few, and the sale brings more, for the kits he keeps and for his drinks behind them. The two scrolls he
    /// would learn, at 50 each, take what none of these costs.
    /// </summary>
    [Theory]
    [InlineData(Cave, 30, 10_000, 2)]
    [InlineData(Cave, 0, 10_000, 2)]
    [InlineData(Cave, 150, 1_000, 0)]
    [InlineData(Lodge, 150, 1_000, 0)]
    [InlineData(Lodge, 200, 800, 2)] // the 108 left after 4 kits and 4 stamina drinks pay no health drink
    [InlineData(Lodge, 0, 10_000, 2)]
    public void The_sale_pays_for_his_kits_and_then_his_drinks_whatever_he_came_with(string ground, int coins, uint loot, int scrolls)
    {
        var visit = Visit.Of(ground, coins, loot: loot);

        Assert.Equal((true, true), (visit.Before.IsTrip, visit.Before.IsUnderStop));
        Assert.Equal((4, 0), (visit.Held(Adept), visit.Held(Handy)));
        Assert.True(loot < 10_000 || new[] { RemedyKind.Stamina, RemedyKind.Health }.All(k => visit.Counters.RemedyLines!.Choice(k) is { } c && c.Held >= c.Keep));
        Assert.False(visit.After.IsTrip, visit.After.Reason);
        Assert.Equal(scrolls, visit.Lines.Count(l => l.Contains("resupply: bought 1 ", StringComparison.Ordinal) && l.Contains(" at Apprentice Scrivener ", StringComparison.Ordinal)));
        Assert.DoesNotContain(visit.Lines, l => l.Contains("walked to more than once", StringComparison.Ordinal));
    }

    /// <summary>The loot is worth less than the lines counted on: the gems turn out unsellable, so the coin alone chooses, and it pays a few of the cheap kits.</summary>
    [Fact]
    public void What_could_not_be_sold_does_not_choose_his_kits()
    {
        var visit = Visit.Of(Cave, 60, loot: 10_000, refused: true);

        Assert.Equal((4, 0), (visit.Held(Handy), visit.Held(Adept)));
    }

    /// <summary>He keeps two trips of kits, which is 200 uses, and holds 580. The healer buys the spare ones on the stop where he sells him the drinks.</summary>
    [Theory]
    [InlineData(Cave)]
    [InlineData(Lodge)]
    [InlineData(Redoubt)]
    public void The_healer_who_sells_him_his_drinks_buys_his_spare_kits(string ground)
    {
        var visit = Visit.Of(ground, 3_000, kits: [.. Enumerable.Repeat(Handy, 24), .. Enumerable.Repeat(Adept, 4)], run: true);

        Assert.True(visit.Held(Handy) < 24, string.Join('\n', visit.Lines));
        Assert.True(visit.Counters.RemedyLines!.Choice(RemedyKind.Stamina) is { Held: > 0 });
        Assert.Equal(1, visit.Lines.Count(l => l.Contains("walking: purpose=vendor:Thelnoth Cort the Healer", StringComparison.Ordinal)));
    }

    /// <summary>He has kits to spare and next to no coin. What the healer pays for them is a part of what the drinks cost, so his stop comes after the jeweler's, where the gems go.</summary>
    [Theory]
    [InlineData(Cave)]
    [InlineData(Lodge)]
    public void The_healer_waits_for_the_other_sales_although_he_buys_too(string ground)
    {
        var visit = Visit.Of(ground, 30, loot: 10_000, kits: [.. Enumerable.Repeat(Handy, 24), .. Enumerable.Repeat(Adept, 4)], run: true);

        Assert.True(visit.Held(Handy) < 24, string.Join('\n', visit.Lines));
        Assert.All([RemedyKind.Stamina, RemedyKind.Health], k => Assert.True(visit.Counters.RemedyLines!.Choice(k) is { } c && c.Held >= c.Keep, $"{k}"));
        Assert.Equal(1, visit.Lines.Count(l => l.Contains("walking: purpose=vendor:Thelnoth Cort the Healer", StringComparison.Ordinal)));
    }

    /// <summary>One visit of the swordsman to his home town and what it left him.</summary>
    private sealed class Visit
    {
        private readonly GameState _state;

        private Visit(GameState state, LogisticsCounters counters, LogisticsVerdict before, IReadOnlyList<string> lines)
        {
            (_state, Counters, Before, Lines) = (state, counters, before, lines);
            After = counters.Check(state);
        }

        public LogisticsCounters Counters { get; }

        public LogisticsVerdict Before { get; }

        public LogisticsVerdict After { get; }

        public IReadOnlyList<string> Lines { get; }

        public int Held(uint wcid) => GearInventory.CountOf(_state, [], wcid);

        /// <param name="ground">The ground he comes from.</param>
        /// <param name="coins">His coin.</param>
        /// <param name="loot">What the five gems in his pack are worth together.</param>
        /// <param name="refused">True when the gems cannot be sold, which only the shop says.</param>
        /// <param name="kits">New kits he holds.</param>
        /// <param name="run">True to make the visit when nothing calls for one.</param>
        public static Visit Of(string ground, int coins, uint loot = 0, bool refused = false, uint[]? kits = null, bool run = false)
        {
            var trip = new LogisticsStationTests.Trip(ground, coins, held: _ => 0, inGround: true, xp: 0, sidePacks: 3, notes: false).WithOutput(new Quiet());
            var state = trip.Vendor.State;
            trip.Vendor.H.Describe(SwordsmanSheet.Grown(coins, level: 12));
            trip.Vendor.Coins(coins);
            state.Policy = Policies.Swordsman();
            trip.Own("Foci of Artifice", 15269, 0x80, 500);
            foreach (var i in Enumerable.Range(0, loot == 0 ? 0 : 5))
            {
                trip.Own("Ruby " + i, Ruby, 0x800, loot / 5);
            }

            foreach (var kit in kits ?? [])
            {
                var ware = HealerCatalog.Default.Ware(kit)!;
                trip.Own(ware.Name, kit, 0x80, (uint)ware.Value);
            }

            foreach (var vendor in refused ? trip.Ground.Vendors : [])
            {
                trip.Shops.Get(vendor.Guid).Unsellable.Add(Ruby);
            }

            foreach (var scrivener in trip.Ground.Scriveners)
            {
                trip.Vendor.PlaceAt(scrivener.Guid, scrivener.Name, scrivener.Cell, scrivener.Point, 3f, scrivener.Wcid);
                var shop = trip.Shops.Add(scrivener.Guid, scrivener.BuysItemTypes);
                shop.Rows.AddRange(scrivener.Sells.Select(w => (-1, trip.Vendor.NextGuid(), w.Name, w.Wcid, Writable, w.Price)));
            }

            var counters = TripDesk.For(state).On(trip.Ground);
            var before = counters.Check(state);
            Assert.True(run || before.IsTrip, before.Reason);
            trip.Run(new LogisticsStation(true, new ResupplyOptions { Loot = loot > 0 || kits is not null }).Start(new JourneyContext { Character = "Hazzard", Account = "hazzard", Log = trip.Vendor.H.Log, Travel = trip.Travel, Spells = new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>(), Dungeon = trip.Ground }));
            return new Visit(state, counters, before, [.. trip.Lines]);
        }
    }

    private sealed class Quiet : ITestOutputHelper
    {
        public void WriteLine(string message)
        {
        }

        public void WriteLine(string format, params object[] args)
        {
        }
    }
}
