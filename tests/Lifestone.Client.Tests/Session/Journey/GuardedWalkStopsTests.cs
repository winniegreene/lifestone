using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Xunit;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>The way left at the stops of a walk through a dungeon, on a corridor 60 m out, 10 m across and 60 m back to a goal 10 m from where it starts.</summary>
public sealed class GuardedWalkStopsTests
{
    private const uint Room = 0x018F010A;

    private static readonly CellPosition Goal = new(Room, Vector3.Zero);

    private readonly GuardedWalkStops _walk = new();

    [Fact]
    public void A_stop_reads_the_rest_of_the_walks_own_plan_after_its_leg_took_it_down()
    {
        Planned(At(10, 0));
        _walk.Watch(null, Goal);

        Assert.Equal(110, _walk.RouteLeft(At(10, 20), Goal)!.Value, 3);
        Assert.Null(new GuardedWalkStops().RouteLeft(At(10, 20), Goal)); // a walk with no plan yet
    }

    /// <summary>The third stop on the way to the Halls of the Lost Light came 2.1 s into the walk, before its plan, with him drawn off the old one by the fight (lifestone.log 2026-12-28 19:25:09 UTC).</summary>
    [Fact]
    public void Attacked_again_before_the_next_plan_he_stands_where_the_last_stop_was()
    {
        Planned(At(10, 0));
        Stopped(At(10, 20), 110);

        Stopped(At(17, 20), 110);

        Planned(At(17, 20));
        Assert.Null(_walk.RouteLeft(At(24, 40), Goal)); // he has walked since, and not on the plan
    }

    [Fact]
    public void A_stop_before_the_walks_first_plan_was_made_where_that_plan_starts()
    {
        Stopped(At(10, 0), null);
        Planned(At(10, 0));
        Stopped(At(10, 20), 110);
        Planned(At(10, 20));

        Assert.Equal([130, 110], _walk.All.Select(s => Math.Round(s.RouteMetres!.Value, 3)));

        _walk.Begin();
        Assert.Empty(_walk.All);
        Assert.Null(_walk.RouteLeft(At(10, 20), Goal));
    }

    private void Planned(CellFrame from) =>
        _walk.Watch(new NavPath(NavPathStatus.Found, [new(from, false), new(At(10, 60), false), new(At(0, 60), false), new(At(0, 0), false)], null, []), Goal);

    private void Stopped(CellFrame at, double? routeLeft)
    {
        var left = _walk.RouteLeft(at, Goal);
        Assert.Equal(routeLeft, left is { } metres ? Math.Round(metres, 3) : null);
        _walk.Add(at.Origin.Length(), 1, 1, left);
    }

    private static CellFrame At(float x, float y) => new(Room, new AcFrame(new(x, y, 0), Quaternion.Identity));
}
