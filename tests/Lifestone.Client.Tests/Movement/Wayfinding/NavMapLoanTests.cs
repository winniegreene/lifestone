using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using static Lifestone.Client.Tests.Movement.Wayfinding.S2TileKit;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The walk map lent to a plan on the thinking thread (<see cref="NavMap.Lend"/>, docs/thinking-thread.md): while lent every attach and detach waits, the version stands, and the return applies them in the order they came;
/// loans nest; a second return of a loan does nothing. And the NPC bodies' refresh split for the thread: the feed's read, then the rebuild from it, gives what the refresh gives.
/// </summary>
public sealed class NavMapLoanTests
{
    [Fact]
    public void While_lent_attaches_and_detaches_wait_and_the_return_applies_them_in_order()
    {
        var map = new NavMap();
        var a = Flat(Block(0x10, 0x20)).Clear();
        var b = Flat(Block(0x11, 0x20)).Clear();
        map.Attach(a);
        Assert.False(map.IsLent);

        var loan = map.Lend();
        Assert.True(map.IsLent);
        Assert.True(loan.Out);
        map.Attach(b);
        Assert.True(map.Detach(Block(0x10, 0x20))); // attached now: the answer is today's
        Assert.False(map.Detach(Block(0x12, 0x20)));
        Assert.Equal(1, map.Version);
        Assert.Equal([Block(0x10, 0x20)], map.AttachedLandblocks);
        Assert.Equal(3, map.HeldChanges);
        Assert.True(map.TryGetTile(Block(0x10, 0x20), out _)); // reads see the map as it was

        loan.Return();
        Assert.False(map.IsLent);
        Assert.False(loan.Out);
        Assert.Equal(0, map.HeldChanges);
        Assert.Equal([Block(0x11, 0x20)], map.AttachedLandblocks);
        Assert.Equal(3, map.Version); // b attached, a detached; the third landblock was never attached

        loan.Return(); // a second return does nothing
        Assert.Equal(3, map.Version);
        map.Attach(a); // and the map is the game thread's again
        Assert.Equal(4, map.Version);
    }

    [Fact]
    public void Loans_nest_and_the_map_is_back_with_the_last()
    {
        var map = new NavMap();
        var a = Flat(Block(0x10, 0x20)).Clear();
        var first = map.Lend();
        var second = map.Lend();
        map.Attach(a);
        first.Return();
        Assert.True(map.IsLent);
        Assert.Empty(map.AttachedLandblocks);

        second.Dispose();
        Assert.False(map.IsLent);
        Assert.Equal([Block(0x10, 0x20)], map.AttachedLandblocks);
    }

    [Fact]
    public void An_attach_then_a_detach_of_one_landblock_while_lent_leave_it_detached()
    {
        var map = new NavMap();
        var a = Flat(Block(0x10, 0x20)).Clear();
        using (map.Lend())
        {
            map.Attach(a);
            map.Detach(a.LandblockId);
        }

        Assert.Empty(map.AttachedLandblocks);
        Assert.Equal(2, map.Version); // applied in order: the attach counts, then the detach of what it attached
    }

    [Fact]
    public void The_bodies_rebuilt_from_the_feeds_read_are_the_refreshs()
    {
        var map = Map(Flat(MovementTestKit.Block.LandBlockId));
        var goal = NavPoint.At(MovementTestKit.Block.LandBlockId, 130f, 96.5f).Global;
        var start = NavPoint.At(MovementTestKit.Block.LandBlockId, 60f, 96.5f).Global;
        NavBody[] bodies =
        [
            new(1, "outdoors", NavPoint.At(MovementTestKit.Block.LandBlockId, 95f, 96.5f).Global, 0.68f, 0f, Outdoor: true),
            new(2, "in a room", NavPoint.At(MovementTestKit.Block.LandBlockId, 100f, 90f).Global, 0.68f, 0f, Outdoor: false),
            new(3, "on a balcony", NavPoint.At(MovementTestKit.Block.LandBlockId, 110f, 96f).Global, 0.68f, 4f, Outdoor: true),
            new(4, "at the goal", goal, 0.68f, 0f, Outdoor: true),
            new(5, "the goal's own", NavPoint.At(MovementTestKit.Block.LandBlockId, 120f, 80f).Global, 0.68f, 0f, Outdoor: true),
        ];
        var feed = new Bodies(bodies);
        var refreshed = new NpcBodies();
        refreshed.Refresh(feed, start, 200f, ignore: 5, goal, map);
        refreshed.SelectNear(start, goal);

        var split = new NpcBodies();
        split.Fill(feed, start, 200f);
        split.Rebuild(ignore: 5, goal, map);
        split.SelectNear(start, goal);
        split.Rebuild(ignore: 5, goal, map); // again from the same read: the same lists, the stamped cleared
        split.SelectNear(start, goal);

        Assert.Equal(refreshed.Seen.Select(b => b.Guid), split.Seen.Select(b => b.Guid));
        Assert.Equal(refreshed.SeenIndoor.Select(b => b.Guid), split.SeenIndoor.Select(b => b.Guid));
        Assert.Equal(refreshed.Stamped.Select(b => b.Guid), split.Stamped.Select(b => b.Guid));
        Assert.Equal((refreshed.AtGoal, refreshed.OffLevel, refreshed.Indoor), (split.AtGoal, split.OffLevel, split.Indoor));
        Assert.Equal(2, feed.Reads); // one read each; the rebuilds read nothing
    }

    private sealed class Bodies(IReadOnlyList<NavBody> bodies) : INavBodyFeed
    {
        public int Reads { get; private set; }

        public void Fill(Vector2 from, float maxMetres, List<NavBody> into)
        {
            Reads++;
            into.Clear();
            into.AddRange(bodies.Where(b => Vector2.Distance(b.Centre, from) <= maxMetres));
        }
    }
}
