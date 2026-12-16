using Lifestone.Client.Diagnostics;
using Lifestone.Client.Scheduling;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>
/// What a host builds over the player's own collision for its walks: the nav map, the tile feeder over the player's <see cref="CollisionStreamer"/> and the
/// <see cref="RouteConfirmer"/> over her physics world. A reconnect builds a new player, and so a new streamer and a new world, and disposes the old streamer;
/// each getter therefore hands back what belongs to the streamer or world it is given now, and drops the one that belonged to the last (docs/session.md, section 26).
/// </summary>
public sealed class PlayerBodyFeeds : IDisposable
{
    private readonly WorkerPool _workers;
    private readonly ILogSink _log;
    private PhysicsWorld? _confirmerWorld;

    /// <summary>Feeds that build their tile feeder on <paramref name="workers"/>.</summary>
    /// <param name="workers">The host's worker pool.</param>
    /// <param name="log">Where the feeder logs.</param>
    public PlayerBodyFeeds(WorkerPool workers, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(workers);
        ArgumentNullException.ThrowIfNull(log);
        (_workers, _log) = (workers, log);
    }

    /// <summary>The nav map of the current feeder, or null before the first one.</summary>
    public NavMap? Map { get; private set; }

    /// <summary>The current tile feeder, or null before the first.</summary>
    public HeadlessStreamer? Streamer { get; private set; }

    /// <summary>How many times a new player's streamer replaced the last one's.</summary>
    public int Rebuilds { get; private set; }

    /// <summary>The tile feeder over <paramref name="collision"/>, made again (with a new map) when the player's streamer is not the one the last feeder watched.</summary>
    /// <param name="world">The player's physics world.</param>
    /// <param name="collision">The player's collision streamer.</param>
    public HeadlessStreamer StreamerFor(PhysicsWorld world, CollisionStreamer collision)
    {
        if (Streamer is not null && !ReferenceEquals(Streamer.Collision, collision))
        {
            Streamer.Dispose();
            Streamer = null;
            Rebuilds++;
            _log.Info(LogCategory, "the player's collision streamer is a new one (a reconnect built the player again): the tile feeder and its map are made again over it");
        }

        if (Streamer is null)
        {
            Map = new NavMap();
            Streamer = new HeadlessStreamer(world, collision, _workers, Map, _log);
        }

        return Streamer;
    }

    /// <summary>The route confirmer over <paramref name="world"/>, made again when the player's world is not the one the last was made over.</summary>
    /// <param name="world">The player's physics world.</param>
    /// <param name="body">The body's collision.</param>
    public RouteConfirmer ConfirmerFor(PhysicsWorld world, PhysicsSetup body)
    {
        if (_confirmer is null || !ReferenceEquals(_confirmerWorld, world))
        {
            _confirmer?.Dispose();
            _confirmer = new RouteConfirmer(world, body, _log);
            _confirmerWorld = world;
        }

        return _confirmer;
    }

    private RouteConfirmer? _confirmer;

    private const string LogCategory = "journey-runner";

    /// <inheritdoc/>
    public void Dispose()
    {
        Streamer?.Dispose();
        Streamer = null;
    }
}
