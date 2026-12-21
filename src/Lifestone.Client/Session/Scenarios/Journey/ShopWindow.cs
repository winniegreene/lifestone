using System.Numerics;
using System.Runtime.CompilerServices;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Lifestone.Data.Physics;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>Find a customer's place on the street. A shop's outside portal may belong to a window recess several cells away from the vendor's cell.</summary>
internal sealed class ShopWindow(DatSet dats)
{
    private static readonly ConditionalWeakTable<DatSet, ShopWindow> Shops = new();
    private readonly JourneyLegPlanner _planner = new(dats);
    private readonly Dictionary<uint, CellRoutePlanner> _rooms = [];

    internal static ShopWindow? For(DatSet? data) => data is null ? null : Shops.GetValue(data, d => new ShopWindow(d));

    private CellRoutePlanner Rooms(uint cell)
    {
        var block = cell >> 16;
        if (!_rooms.TryGetValue(block, out var rooms))
        {
            _rooms[block] = rooms = new CellRoutePlanner(_planner.CellsOf(cell));
        }

        return rooms;
    }

    internal bool Visible(CellFrame from, CellFrame to)
    {
        lock (_rooms)
        {
            return Rooms(to.CellId).ClearAtEyeLevel(from, to);
        }
    }

    // The outdoor mesh follows terrain under roofs. For a short level approach on a roof
    // the vendor Use can finish the walk on the actual surface. Sight is checked separately.
    internal bool OnSharedPlatform(CellFrame customer, CellFrame vendor) =>
        customer.IsOutdoor && customer.CellId == vendor.CellId &&
        Math.Abs(customer.Origin.Z - vendor.Origin.Z) <= CellRoutePlanner.StepUpMetres &&
        customer.Distance(vendor) <= QuestStepLeg.UseReachMetres &&
        AboveTerrain(customer) && AboveTerrain(vendor);

    private bool AboveTerrain(CellFrame at) =>
        at.Origin.Z - HeadlessBody.TerrainZ(dats, at.CellId, at.Origin.X, at.Origin.Y) > CellRoutePlanner.StepUpMetres;

    /// <summary>For a hidden stop, look for a clear place on the vendor's level, including the room behind a balcony.</summary>
    internal CellFrame? Beside(CellFrame target, CellFrame? customer, double reach = double.MaxValue)
    {
        lock (_rooms)
        {
            var rooms = Rooms(target.CellId);
            // A balcony can be an outdoor cell above street level. Outdoor routing would
            // stop on the street beneath it. Approach it from the adjoining upstairs room.
            var elevated = target.IsOutdoor && Math.Abs(HeadlessBody.TerrainZ(dats, target.CellId, target.Origin.X, target.Origin.Y) - target.Origin.Z) > CellRoutePlanner.StepUpMetres;
            CellFrame? platform = null;
            var platformCost = float.MaxValue;
            CellFrame? best = null;
            var cost = float.MaxValue;
            // Sample around the vendor at a spacing of at most one body width.
            var first = (float)Math.Min(ShopLeg.StandOff + NavGoal.DefaultStopTolerance, reach - NavGoal.DefaultStopTolerance);
            for (var radius = Math.Max(first, 2 * CellRoutePlanner.HumanHalfWidth); radius <= Math.Min(2 * ShopLeg.StandOff, reach); radius += NavGoal.DefaultStopTolerance)
            {
                var samples = (int)MathF.Ceiling(MathF.Tau * radius / (2 * CellRoutePlanner.HumanHalfWidth));
                for (var i = 0; i < samples; i++)
                {
                    var (y, x) = MathF.SinCos(MathF.Tau * i / samples);
                    var point = target.Origin + new Vector3(x, y, 0) * radius;
                    var candidate = rooms.IndoorStand(point);
                    if (candidate is null && target.IsOutdoor)
                    {
                        candidate = rooms.OutsideStand(NavMap.ToCellFrame(new NavPoint(target.CellId & 0xFFFF0000u, point)));
                    }

                    if (candidate is not { } at || customer?.Distance(at) < NavGoal.DefaultStopTolerance || !rooms.ClearAtEyeLevel(at, target))
                    {
                        continue;
                    }

                    var score = radius + (customer?.Distance(at) ?? 0);
                    if (elevated && at.IsOutdoor)
                    {
                        // Open platforms without an adjoining room still need a stop.
                        if (score < platformCost)
                        {
                            platform = at;
                            platformCost = score;
                        }
                    }
                    else if (score < cost)
                    {
                        cost = score;
                        best = at;
                    }
                }
            }

            return best ?? platform;
        }
    }

    internal CellFrame? Find(GroundVendor vendor)
    {
        if (!LandDefs.IsEnvCell(vendor.Cell))
        {
            return null;
        }

        lock (_rooms)
        {
            var rooms = Rooms(vendor.Cell);
            var target = new CellFrame(vendor.Cell, new AcFrame(vendor.Point, Quaternion.Identity));
            var cells = _planner.CellsOf(vendor.Cell);
            var eye = Vector3.UnitZ * RouteConfirmer.EyeHeightMetres;
            CellVisibility? views = null;
            // Limit the search to twice the usual stand-off.
            // The live radius and sight line are checked again from the actual arrival.
            var best = 2 * ShopLeg.StandOff;
            CellFrame? result = null;
            foreach (var cell in cells.Cells)
            {
                foreach (var portal in cell.Portals)
                {
                    if (!portal.LeadsOutside || !rooms.IsUpright(cell, portal) || rooms.DoorwayOf(cell, portal) is not { } opening)
                    {
                        continue;
                    }

                    var sill = opening.Sill - vendor.Point.Z;
                    if (sill <= CellRoutePlanner.StepUpMetres || sill >= RouteConfirmer.EyeHeightMetres ||
                        Vector3.Dot(opening.Centre - vendor.Point, opening.Outward) <= 0)
                    {
                        continue;
                    }

                    // Prefer the centre of the opening. At a wide counter the seller
                    // may stand off to one side, so also try standing opposite them.
                    var centre = opening.Centre + opening.Outward * ShopLeg.StandOff;
                    var depth = Vector3.Dot(opening.Centre - vendor.Point, opening.Outward);
                    var opposite = vendor.Point + opening.Outward * (depth + CellRoutePlanner.HumanHalfWidth + NavGoal.DefaultStopTolerance + CellRoutePlanner.BodyStandsSlackMetres);
                    foreach (var spot in new[] { centre, opposite })
                    {
                        var point = spot with { Z = vendor.Point.Z };
                        if (Vector3.Distance(point, vendor.Point) > best)
                        {
                            continue;
                        }

                        var street = NavMap.ToCellFrame(new NavPoint(vendor.Cell & 0xFFFF0000u, point));
                        if (rooms.OutsideStand(street) is not { } stand || stand.Distance(target) > best || !rooms.ClearAtEyeLevel(stand, target))
                        {
                            continue;
                        }

                        views ??= PortalVisibility.FromInside(cells, vendor.Cell, target.Origin + eye);
                        if (views.OutsideViews.Any(view => view.Contains(stand.Origin + eye)))
                        {
                            result = stand;
                            best = stand.Distance(target);
                            break;
                        }
                    }
                }
            }

            return result;
        }
    }
}
