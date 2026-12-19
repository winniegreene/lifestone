using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Physics;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class ShopSightDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void Every_catalog_shop_has_a_visible_customer_position_and_windows_also_pass_the_renderers_portal_test()
    {
        var geometry = ShopWindow.For(fixture.Dats)!;
        var planner = new JourneyLegPlanner(fixture.Dats);
        var catalog = ScrivenerCatalog.Default;
        var merchant = LockpickFacts.Merchant;
        var vendors = GroundCatalog.All.SelectMany(g => g.Vendors.Concat(g.TownStock.Select(t => t.Vendor)))
            .Concat(catalog.Scriveners.SelectMany(s => s.Places.Select(p => At(s.Name, s.Wcid, p))))
            .Concat(catalog.ScarabSellers.SelectMany(s => s.Places.Select(p => At(s.Name, s.Wcid, p))))
            .Append(new GroundVendor(merchant.Name, merchant.Wcid, merchant.Guid, merchant.Cell, merchant.Point, merchant.Cell, null, 0, []))
            .Append(LeatherSet.Default!.Vendor)
            // Quest-only purchases on the roof and inside the tower (Atlan Wand and Lady Aerfalle).
            // The roof is outdoors. Resolve the landblock instance's zero low word from its point.
            .Append(new GroundVendor("Silencia the Archmage", 2498, 0x790D0003, 0x90D00015, new(59.0085f, 107.151f, 297.207f), 0x90D00015, new(58.2f, 110.8f, 297.2f), 0, []))
            .Append(new GroundVendor("Geldeb Finol the Weaponsmith", 2499, 0x790D0004, 0x90D00100, new(57.2708f, 105.264f, 282.005f), 0x90D00100, new(60f, 107f, 282f), 0, []))
            .DistinctBy(v => v.Guid).ToArray();
        var windows = 0;
        foreach (var v in vendors)
        {
            var target = Frame(v.Cell, v.Point);
            var stop = geometry.Find(v);
            if (stop is { } outside)
            {
                windows++;
                Assert.True(outside.IsOutdoor);
                var eye = Vector3.UnitZ * RouteConfirmer.EyeHeightMetres;
                var views = PortalVisibility.FromInside(planner.CellsOf(v.Cell), v.Cell, target.Origin + eye);
                Assert.True(views.OutsideViews.Any(view => view.Contains(outside.Origin + eye)), $"{v.Name} 0x{v.Guid:X8} window");
                output.WriteLine($"{v.Name} 0x{v.Guid:X8} through the window at {outside}");
            }
            else if (v.StopPoint is { } point && geometry.Visible(Frame(v.StopCell, point), target))
            {
                stop = Frame(v.StopCell, point);
            }
            else
            {
                stop = geometry.Beside(target, null);
            }

            Assert.True(stop is { } stand && geometry.Visible(stand, target), $"{v.Name} 0x{v.Guid:X8} at {target}");
        }

        output.WriteLine($"{vendors.Length} shops, {windows} windows");
        Assert.NotEmpty(vendors);

        static GroundVendor At(string name, uint wcid, ScrivenerPlace place) =>
            new(name, wcid, place.Guid, place.Cell, place.Point, place.StopCell ?? place.Cell, place.StopPoint, 0, []);
    }

    [RequiresDatsFact]
    public void A_floor_between_customer_and_seller_blocks_automated_opens_buys_and_sales()
    {
        var vendor = GroundCatalog.Get("black-spawn-den-aluvian").Vendors.Single(v => v.Name == "Archmage Cindrue");
        var rig = new VendorRig();
        var world = ServerObjectPhysicsTests.HoltburgWorld(fixture.Dats);
        var walker = OfflineWalker.Create(fixture.Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(230));
        rig.Api.Move.Bind(walker.Controller, false);
        Assert.True(walker.Place(Frame(vendor.StopCell, vendor.StopPoint!.Value)));
        rig.PlaceAt(vendor.Guid, vendor.Name, vendor.Cell, vendor.Point, 3f, vendor.Wcid);
        Assert.False(rig.Api.Move.SeesVendor(rig.State.Objects, vendor.Guid));
        var open = rig.Api.OpenVendor(vendor.Guid, ActionSource.Host);
        var buy = rig.Api.Buy(vendor.Guid, [(1u, 1u)], ActionSource.Automation);
        var sell = rig.Api.Sell(vendor.Guid, [1u], ActionSource.Automation);
        rig.Tick();
        foreach (var action in new ActionHandle[] { open, buy, sell })
        {
            Assert.Equal(ActionOutcomeKind.Refused, action.Outcome?.Kind);
            Assert.Contains("out of sight", action.Outcome?.Detail, StringComparison.Ordinal);
        }
    }

    [RequiresDatsFact]
    public void A_door_closing_between_the_request_and_the_send_stops_the_open()
    {
        var vendor = GroundCatalog.Get("black-spawn-den-aluvian").Vendors.Single(v => v.Name == "Shopkeeper Renald the Elder");
        var rig = new VendorRig();
        var world = ServerObjectPhysicsTests.HoltburgWorld(fixture.Dats);
        var walker = OfflineWalker.Create(fixture.Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(230));
        rig.Api.Move.Bind(walker.Controller, false);
        var stand = ShopWindow.For(fixture.Dats)!.Find(vendor)!.Value;
        Assert.True(walker.Place(stand));
        rig.PlaceAt(vendor.Guid, vendor.Name, vendor.Cell, vendor.Point, 5f, vendor.Wcid);
        Assert.True(rig.Api.Move.SeesVendor(rig.State.Objects, vendor.Guid));
        Assert.False(rig.Api.Move.SeesVendor(rig.State.Objects, vendor.Guid, requireFacing: true));
        Assert.True(walker.Place(new CellFrame(stand.CellId, new AcFrame(stand.Origin, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI)))));
        Assert.True(rig.Api.Move.SeesVendor(rig.State.Objects, vendor.Guid, requireFacing: true));
        var open = rig.Api.OpenVendor(vendor.Guid, ActionSource.Host);
        Assert.Null(open.Outcome);
        rig.PlaceAt(0x71234567, "Door", stand.CellId, Vector3.Lerp(stand.Origin, vendor.Point, 0.5f), descriptionFlags: DoorCrossings.DoorFlag);
        Assert.False(rig.Api.Move.SeesVendor(rig.State.Objects, vendor.Guid));
        rig.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, open.Outcome?.Kind);
        Assert.Contains("out of sight", open.Outcome?.Detail, StringComparison.Ordinal);
    }

    private static CellFrame Frame(uint cell, Vector3 point) => new(cell, new AcFrame(point, Quaternion.Identity));
}

public sealed partial class ResupplyStationTests
{
    [RequiresDatsFact]
    public void Resupply_sells_through_the_window_and_keeps_a_good_position_for_the_next_visit()
    {
        using var dats = Lifestone.Data.Dat.DatSet.Open();
        var vendor = GroundCatalog.Get(Den).Vendors.Single(v => v.Name == "Shopkeeper Renald the Elder");
        var window = ShopWindow.For(dats)!.Find(vendor)!.Value;
        foreach (var alreadyThere in new[] { false, true })
        {
            var home = new Home(Den, 1000) { Dats = dats };
            if (alreadyThere)
            {
                home.Vendor.StandAt(window.CellId, window.Origin);
            }

            var shirt = home.Own("Shirt", 130, ClothingType, 100);
            var run = home.Start(new ResupplyOptions(true, () => [shirt]));
            Assert.Equal(ScenarioStatus.Succeeded, home.Run(run));
            Assert.Equal(1, run.Sold);
            if (alreadyThere)
            {
                Assert.DoesNotContain(home.Travel.Requests, r => r.Destination.Name == vendor.Name);
                Assert.True(home.Logged("staying here"));
                continue;
            }

            var walk = Assert.Single(home.Travel.Requests, r => r.Destination.Name == vendor.Name);
            Assert.Equal(window.CellId, walk.Destination.Location.Position.CellId);
            Assert.Equal(window.Origin, walk.Destination.Location.Position.Local);
        }
    }
}
