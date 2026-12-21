using System.Collections.Immutable;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// An errand order the run has accepted and not yet taken keeps the pieces it names from every sale (<see cref="SaleContext.OrderKept"/>, docs/pack-rules.md, the <c>order-protected</c> row). The cause is commit 4569e096d's message:
/// with the town stop's sale on, "pack rule gear-loot (Gear): sell 'Third Ring'" and "town sale: check after: sold=1", so the model's equip found the ring gone (refused, not-held: <c>Kinds/Equip.cs</c>, its <c>Judge</c>). Here the
/// order is asked while the stop's sale runs, before its safe point: the stop's read and the sale itself keep the ring, the gem beside it is sold, and the equip's take finds the ring held.
/// </summary>
public sealed class OrderSaleHoldTests(ITestOutputHelper output)
{
    private const string Key = "order.e1.1";
    private const uint RingWcid = 9_413; // the test's own weenie: no quest file or kit line names it
    private const uint RingGuid = 0x8F7E0001; // a range of this file's own: the session's sale memory is one for the whole test run (as AutopilotTownSaleTests' gems)
    private const uint GemGuid = 0x8F7E0002;
    private const uint RingLocations = 0x40000 | 0x80000; // ACE's EquipMask.FingerWearLeft | FingerWearRight
    private const uint JewelryType = 0x8; // ACE's ItemType.Jewelry
    private const uint GemType = 0x800; // ACE's ItemType.Gem: Monyra the Jeweler buys both

    /// <summary>At home with everything proven and the kit held, an appraised plain ring (loot the gear score does not keep) and a gem in her pack: the stop's sale would sell both at Monyra the Jeweler.</summary>
    private ApWorld World()
    {
        var w = new ApWorld(Den, output)
        {
            Prime = c =>
            {
                c.Facts.LifestoneTied = true;
                c.Facts.SetPortalTie(Den, PortalTie.Tied);
            },
        };
        w.OwnKit();
        var vendor = w.Trip.Vendor;
        vendor.Arrive(RingGuid, "Third Ring", RingWcid, JewelryType, 100, validLocations: RingLocations);
        vendor.Put(RingGuid);
        vendor.R.H.R.Reducer.OnIdentifyResponse(vendor.R.H.R.Context, new GameEventHeader(VendorRig.Player, 7000, 0x00C9), new IdentifyResponseMsg(
            RingGuid, IdentifyResponseFlags.IntStatsTable, true, ImmutableDictionary<uint, int>.Empty, ImmutableDictionary<uint, long>.Empty, ImmutableDictionary<uint, bool>.Empty, ImmutableDictionary<uint, double>.Empty,
            ImmutableDictionary<uint, string>.Empty, ImmutableDictionary<uint, uint>.Empty, [], null, null, null, null, null, null, null, null)); // appraised: never kept for review, so the table sells it
        GearKeepMemory.For(vendor.State).Weighed.Add(RingGuid); // an outfit search has weighed it: the sale asks its own rules
        vendor.Arrive(GemGuid, "Black Garnet", 2394, GemType, 373);
        vendor.Put(GemGuid);
        // At 82% load the stop sells now, so the order arrives during the sale even when small sales can wait.
        vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute(1, 1, 0, 122, 0));
        vendor.R.PrivateInt(PlayerInventory.EncumbranceProperty, 15_000);
        vendor.Tick();
        w.Factory.Script = spec => spec.Kind == StationKinds.Quest && spec.Arguments.GetValueOrDefault(JourneyPlans.QuestArgument) is { } key && key.StartsWith(ErrandCompiler.KeyPrefix, StringComparison.Ordinal)
            ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => $"key={key} from={spec.Arguments[JourneyPlans.FromArgument]} steps=1/1 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none")
            : null;
        return w;
    }

    private static ScenarioOrder Equip() =>
        new("e1", ScenarioOrderKind.Errand, Key) { Errand = new ErrandAsk(Key, [new ErrandItem("e1.1", "equip", [$"0x{RingGuid:X8}"], $"equip 0x{RingGuid:X8}")]) };

    private static AutopilotOptions SaleOn() => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll([AutopilotOptions.TownSaleOption + "=on"]));

    [Fact]
    public void An_equip_order_asked_while_the_town_stops_sale_runs_keeps_its_ring_from_the_stops_read_and_the_sale_and_its_take_finds_it_held()
    {
        var w = World();
        var state = w.Trip.Vendor.State;
        var autopilot = w.Autopilot(SaleOn());
        w.Run(autopilot, _ => Kinds(w).Contains(StationKinds.TownSale));
        Assert.Equal(2, TownSale.Read(state, w.Ground, "the proof").Items); // before the order: the stop sells the ring and the gem
        var order = Equip();

        Assert.Null(autopilot.AskOrder(order));

        Assert.Equal(ScenarioOrderState.Waiting, order.State); // the stop's sale is running: the order waits for its safe point
        Assert.Equal(1, TownSale.Read(state, w.Ground, "the proof").Items); // the stop's read: the gem alone
        Assert.True(state.Objects.TryGet(RingGuid, out var ring));
        var verdict = SaleVerdict.Of(RingGuid, ring, false, SaleDesk.For(state).BookOn(w.Ground));
        Assert.Equal(("order-protected", PackAction.Keep), (verdict.Rule, verdict.Action));
        Assert.StartsWith($"{SaleVerdict.OrderKeptPrefix}{OrderSaleHolds.ReasonPrefix}the errand {Key} names it", verdict.Detail, StringComparison.Ordinal);

        w.Run(autopilot, _ => order.State != ScenarioOrderState.Waiting);

        var sold = w.Trip.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item).ToList();
        Assert.Contains(GemGuid, sold); // the sale ran: the gem no order names is sold
        Assert.DoesNotContain(RingGuid, sold);
        Assert.Contains(w.Lines, l => l.Contains($"sale: 'Third Ring' 0x{RingGuid:X8} is kept by an order ({OrderSaleHolds.ReasonPrefix}the errand {Key} names it", StringComparison.Ordinal)); // the trip's own sale says why
        Assert.True(state.Self.Inventory.Contains(RingGuid));
        Assert.True(order.State == ScenarioOrderState.Taken, $"{order.State} {order.Outcome}: {order.Detail}"); // the equip's take finds the ring held: no refused:not-held
        Assert.Equal(Key, OrderSaleHolds.For(state).HolderOf(RingWcid)); // taken, its call waits for her way out of town: the ring stays held until the errand starts
        w.Run(autopilot, _ => order.Ended);
        Assert.Null(OrderSaleHolds.For(state).HolderOf(RingWcid));
    }

    [Fact]
    public void An_order_taken_back_before_its_safe_point_releases_its_hold()
    {
        var w = World();
        var state = w.Trip.Vendor.State;
        var autopilot = w.Autopilot(SaleOn());
        w.Run(autopilot, _ => Kinds(w).Contains(StationKinds.TownSale));

        Assert.Null(autopilot.AskOrder(Equip()));
        Assert.Equal(Key, OrderSaleHolds.For(state).HolderOf(RingWcid));
        Assert.True(autopilot.CancelOrder("the proof"));

        Assert.Null(OrderSaleHolds.For(state).HolderOf(RingWcid));
        Assert.Equal(2, TownSale.Read(state, w.Ground, "the proof").Items);
    }
}
