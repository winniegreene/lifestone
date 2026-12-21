using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

public abstract partial class StationLeg
{
    private CellFrame? Customer => S.Actions.Move.BodyPosition ?? S.State.Self.Position;

    protected CellFrame? WindowFor(GroundVendor vendor)
    {
        if (Customer is not { } here || here.CellId == vendor.Cell ||
            ShopWindow.For(Context.Dats) is not { } windows || windows.Find(vendor) is not { } stand)
        {
            return null;
        }

        if (S.State.Objects.TryGet(vendor.Guid, out var live) && live.Position is { } at &&
            (at.CellId != vendor.Cell || stand.Distance(at) + NavGoal.DefaultStopTolerance > ShopLeg.ReachOf(live) || !windows.Visible(stand, at)))
        {
            return null;
        }

        return stand;
    }

    private bool InSight(WorldObject vendor, CellFrame me, CellFrame there) =>
        S.Actions.Move.SeesVendor(S.State.Objects, vendor.Guid) ?? ShopWindow.For(Context.Dats)?.Visible(me, there)
            ?? Context.Travel is not JourneyTravel; // Scripted travel has neither a physical body nor world geometry.

    /// <summary>One visit, including a possible change of position. Only the actual arrival and the live vendor decide whether to trade.</summary>
    protected IEnumerable<ActionHandle?> MeetShop(GroundVendor vendor, Action<uint> found, Action<string>? unreachable = null, Action<GroundVendor>? walking = null)
    {
        var logged = false;
        var crowded = false;
        if (S.State.Objects.TryGet(vendor.Guid, out var known) && known.Position is { } start && Customer is { } here)
        {
            LogLive(start);
            var distance = here.Distance(start);
            crowded = distance < ShopLeg.StandOff - NavGoal.DefaultStopTolerance;
            var inReach = distance <= ShopLeg.ReachOf(known);
            if (!crowded && (inReach || ShopWindow.For(Context.Dats)?.OnSharedPlatform(here, start) == true) &&
                InSight(known, here, start))
            {
                Log(inReach ? $"vendor: already at {vendor.Name}, staying here"
                    : $"vendor: reach=use on the same platform as {vendor.Name} at {distance:0.00} m, the open walks the last steps");
                found(vendor.Guid);
                yield break;
            }
        }

        walking?.Invoke(vendor);
        var window = WindowFor(vendor);
        for (var walk = 0; walk < 2; walk++)
        {
            S.State.Objects.TryGet(vendor.Guid, out var live);
            var street = walk == 0 ? window : null;
            var request = street is { } stand
                ? new TravelRequest(Destination(vendor.Name, stand.CellId, stand.Origin), TravelPurpose.Vendor)
                : CounterRequest(vendor, live, closer: crowded || (walk > 0 && window is null));
            if (street is not null)
            {
                Log($"vendor: walking to {vendor.Name}'s outside window at {street}");
            }

            var walkFrom = Customer;
            foreach (var h in TravelTo(request, $"vendor:{vendor.Name}", optional: true)) { yield return h; }

            if (LastTravelFailure is { } composed && walkFrom is { } from &&
                ResupplyPlanner.NeedsWayOut(from.CellId, request.Destination.Location.Position.CellId, Context.Dungeon.Home.LifestoneCell))
            {
                var home = Context.Dungeon.Home;
                Log($"walking: purpose=vendor:{vendor.Name} (the way out: {composed}, out to {home.Town}'s lifestone first)");
                var outside = Destination("way-out:" + vendor.Name, home.LifestoneCell, home.LifestonePoint);
                foreach (var h in TravelTo(new TravelRequest(outside, TravelPurpose.Vendor, Range: ShopLeg.UnseenVendorReachMetres), $"vendor:{vendor.Name} (the way out)", optional: true)) { yield return h; }

                if (LastTravelFailure is { } outWhy)
                {
                    unreachable?.Invoke($"the way out: {outWhy} (after the composed walk: {composed})");
                    yield break;
                }

                foreach (var h in TravelTo(request, $"vendor:{vendor.Name}", optional: true)) { yield return h; }
            }

            if (LastTravelFailure is { } why)
            {
                if (street is not null)
                {
                    Log($"vendor: {vendor.Name}'s window walk failed ({why}), trying the counter");
                    continue;
                }

                if (walk == 0 && Context.Dats is not null && !crowded)
                {
                    Log($"vendor: {vendor.Name}'s approach failed ({why}), looking for another position");
                    continue;
                }

                unreachable?.Invoke(why);
                yield break;
            }

            foreach (var h in Until(() => S.State.Objects.TryGet(vendor.Guid, out var o) && o.Position is not null, NpcSeconds)) { yield return h; }

            if (!S.State.Objects.TryGet(vendor.Guid, out var met) || met.Position is not { } there || Customer is not { } me)
            {
                if (street is not null)
                {
                    Log($"vendor: {vendor.Name} missing at the window, trying the counter");
                    continue;
                }

                yield break;
            }

            // A balcony door can be between the stop and the seller without being
            // on the walk itself. Only use an unlocked door already within reach.
            if (VendorSight.ClosedDoor(S.State.Objects, me, there) is { Unusable: false, Locked: not true } door &&
                me.Distance(door.At) <= (door.UseRadius ?? NavRunnerOptions.Default.DoorUseReachMetres) &&
                ShopWindow.For(Context.Dats)?.Visible(me, there) == true)
            {
                yield return S.Actions.Use(door.Guid, ActionSource.Automation);
                foreach (var h in Until(() => VendorSight.ClosedDoor(S.State.Objects, me, there) is null, NavRunnerOptions.Default.DoorOpenSeconds)) { yield return h; }

                if (!S.State.Objects.TryGet(vendor.Guid, out met) || met.Position is not { } after || Customer is not { } hereNow)
                {
                    yield break;
                }

                there = after;
                me = hereNow;
            }

            LogLive(there);
            var distance = me.Distance(there);
            var clear = InSight(met, me, there);
            if (clear && distance <= ShopLeg.ReachOf(met) && (street is null || (me.IsOutdoor && there.CellId == vendor.Cell)))
            {
                Log($"vendor: met {vendor.Name} at {distance:0.00} m{(street is null ? string.Empty : " through the window")}");
                found(vendor.Guid);
                yield break;
            }

            var reason = clear ? $"outside the requested stop or reach ({distance:0.00} m)" : "out of sight";
            Log($"vendor: {vendor.Name} {reason}, {(walk == 0 ? "trying another position" : "skipping the shop")}");
            if (walk == 1)
            {
                unreachable?.Invoke(reason);
            }
        }

        void LogLive(CellFrame at)
        {
            if (logged)
            {
                return;
            }

            logged = true;
            var off = at.Distance(new CellFrame(vendor.Cell, new AcFrame(vendor.Point, Quaternion.Identity)));
            Log(string.Create(CultureInfo.InvariantCulture, $"vendor: {vendor.Name} live 0x{at.CellId:X8} ({at.Origin.X:0.0}, {at.Origin.Y:0.0}, {at.Origin.Z:0.0}), profile 0x{vendor.Cell:X8} ({vendor.Point.X:0.0}, {vendor.Point.Y:0.0}, {vendor.Point.Z:0.0}), off by {off:0.0} m"));
        }
    }

    private TravelRequest CounterRequest(GroundVendor vendor, WorldObject? live, bool closer)
    {
        var target = live?.Position ?? new CellFrame(vendor.Cell, new AcFrame(vendor.Point, Quaternion.Identity));
        var geometry = ShopWindow.For(Context.Dats);
        if (!closer && target.CellId == vendor.Cell && vendor.StopPoint is { } point)
        {
            var saved = new CellFrame(vendor.StopCell, new AcFrame(point, Quaternion.Identity));
            if (geometry?.Visible(saved, target) != false)
            {
                return new TravelRequest(Destination(vendor.Name, saved.CellId, saved.Origin), TravelPurpose.Vendor);
            }

            Log($"vendor: {vendor.Name} is hidden from the saved stop, looking for a clear view");
            closer = true;
        }

        if (closer && geometry?.Beside(target, Customer, live is null ? double.MaxValue : ShopLeg.ReachOf(live)) is { } beside)
        {
            return new TravelRequest(Destination(vendor.Name, beside.CellId, beside.Origin), TravelPurpose.Vendor);
        }

        var destination = Destination(vendor.Name, target.CellId, target.Origin);
        return live?.Position is null
            ? new TravelRequest(destination, TravelPurpose.Vendor, Range: ShopLeg.UnseenVendorReachMetres)
            : new TravelRequest(destination, TravelPurpose.Vendor, vendor.Guid, closer ? Math.Min(ShopLeg.UnseenVendorReachMetres, ShopLeg.UseRadiusOf(live)) : ShopLeg.UseRadiusOf(live));
    }
}
