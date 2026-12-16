using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Scheduling;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using static Lifestone.Client.Tests.Movement.MovementTestKit;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The autopilot's own reconnect builds the player again: a new collision streamer and world, the old streamer disposed. Live sprint run m6r13b, 2026-12-11 10:47:44 to 10:48:02 UTC
/// ("reconnected after 1 try", then 53 walks failed "Cannot access a disposed object. Object name: 'Lifestone.Client.Movement.CollisionStreamer'"): the journey host kept the tile feeder it made
/// over the first player's streamer. The feeds follow the streamer and world they are given.
/// </summary>
public sealed class PlayerBodyFeedsTests
{
    private static readonly LandblockCoord Centre = new(0x50, 0x50);

    private static uint Cell(LandblockCoord coord) => ((uint)coord.X << 24) | ((uint)coord.Y << 16) | 0x01;

    private static CollisionStreamer NewStreamer(PhysicsWorld world, WorkerPool workers) => new(world, (c, _) => Flat(c), workers, NullLogSink.Instance);

    [Fact]
    public void After_a_reconnect_the_walk_gets_a_feeder_over_the_new_streamer()
    {
        using var workers = new WorkerPool(2);
        using var feeds = new PlayerBodyFeeds(workers, NullLogSink.Instance);
        var worldBefore = new PhysicsWorld();
        var before = NewStreamer(worldBefore, workers);
        var first = feeds.StreamerFor(worldBefore, before);
        first.SetCorridor([], 1);
        Assert.Same(first, feeds.StreamerFor(worldBefore, before)); // no reconnect: the same feeder and map
        var mapBefore = feeds.Map;

        before.Dispose(); // PlayerController._ExitTree of the player the reconnect replaced
        Assert.Throws<ObjectDisposedException>(() => first.SetCorridor([], 1)); // the cause: the old feeder's walk

        var worldAfter = new PhysicsWorld();
        using var after = NewStreamer(worldAfter, workers);
        var second = feeds.StreamerFor(worldAfter, after);
        Assert.NotSame(first, second);
        Assert.Same(after, second.Collision);
        Assert.NotSame(mapBefore, feeds.Map);
        Assert.Equal(1, feeds.Rebuilds);
        after.SetFocus(Cell(Centre));
        second.SetCorridor([], 1); // threw ObjectDisposedException before
        second.PumpTiles();
    }

    [Fact]
    public void The_confirmer_follows_the_players_world()
    {
        using var workers = new WorkerPool(1);
        using var feeds = new PlayerBodyFeeds(workers, NullLogSink.Instance);
        var world = new PhysicsWorld();
        var confirmer = feeds.ConfirmerFor(world, HumanSetup);
        Assert.Same(confirmer, feeds.ConfirmerFor(world, HumanSetup));
        Assert.NotSame(confirmer, feeds.ConfirmerFor(new PhysicsWorld(), HumanSetup));
    }
}
