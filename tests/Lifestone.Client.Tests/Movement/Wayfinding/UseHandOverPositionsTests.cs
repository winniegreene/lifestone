using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Xunit;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The hand-over's log of the position events sent during ACE's walk-to-use (<see cref="UseHandOverPositions"/>), at the Facility Hub's Tusker Abode portal. Its numbers: UseRadius -0.1
/// (weenie 42175, weenie_properties_float type 54), DefaultScale 0.8 (type 39), Setup 0x020001B3 radius 1.9191 and height 2.714, her Setup 0x02000001 radius 0.6788 and height 1.835 (the dats).
/// The rows' points are the live stalls' (m6r5/m6r6 <c>one-window.log</c>: the hand-over spot near (80, -22.3) at 2026-12-06T08:41:44.551, the stuck spot of the MoveTo's no-progress line at
/// 2026-12-06T13:10:16, and the recovery's arrival at 2026-12-07T12:56:36.930).
/// </summary>
public sealed class UseHandOverPositionsTests
{
    private const uint PortalCell = 0x8A020123;
    private static readonly Vector3 PortalAt = new(88.309f, -48.327f, -12.0504f);
    private static readonly UseReach Abode = UseReach.Of(-0.1f, magic: false, 1.9190878f * 0.8f, 2.714f * 0.8f, 0.6788225f, 1.835f);

    private static readonly Vector3 HandOverSpot = new(79.969f, -22.262f, -11.995f);
    private static readonly Vector3 StuckSpot = new(86.29f, -46.80f, -11.995f);
    private static readonly Vector3 RecoverySpot = new(87.041f, -47.735f, -11.995f);

    /// <summary>Dora's six position events of the hop the Abode took at 2026-12-07T23:28:43.412 (<c>cache/dora/ki-tonight/game-console.txt</c>, 23:28:39.798 to 23:28:43.397).</summary>
    private static readonly Vector3[] TakenHop =
    [
        new(79.029f, -25.008f, -11.995f), new(81.292f, -30.927f, -11.995f), new(82.906f, -35.136f, -11.995f), new(85.084f, -40.818f, -11.995f), new(86.706f, -45.047f, -11.995f), new(90.792f, -48.482f, -11.995f),
    ];

    public static TheoryData<string, Vector3[], bool, int, float, string> Rows() => new()
    {
        { "one event inside the reach", [HandOverSpot, StuckSpot, RecoverySpot], true, 3, 1.40f, "inside_reach=yes inside_count=1" },
        { "none inside the reach", [HandOverSpot, StuckSpot], true, 2, 2.53f, "inside_reach=no inside_count=0" },
        { "no reach known", [HandOverSpot, StuckSpot], false, 2, 2.53f, "inside_reach=not-known" },
        { "no event sent", [], true, 0, float.NaN, "inside_reach=none inside_count=0" },
        { "the hop the portal took by its touch", TakenHop, true, 6, 2.49f, "closest_cylinder_m=0.28 use_radius_m=-0.10 inside_reach=no inside_count=0" },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void The_summary_counts_the_events_and_reads_ACEs_reach(string row, Vector3[] sent, bool reachKnown, int count, float closest, string verdict)
    {
        var p = NavMap.FromCellFrame(Frame(PortalAt));
        using var watch = new UseHandOverPositions(new Vector3(p.Global, p.Z), reachKnown ? Abode : null, _ => true);
        foreach (var at in sent)
        {
            watch.Enqueue(Frame(at));
        }

        var lines = 0;
        watch.Drain((_, _, _, _) => lines++);
        Assert.True(count == watch.Count, row);
        Assert.Equal(count, lines);
        if (float.IsNaN(closest))
        {
            Assert.True(float.IsNaN(watch.ClosestCentreMetres), row);
        }
        else
        {
            Assert.Equal(closest, watch.ClosestCentreMetres, 2);
        }

        Assert.Contains("sent=" + count, watch.Summary(), StringComparison.Ordinal);
        Assert.Contains(verdict, watch.Summary(), StringComparison.Ordinal);
    }

    /// <summary>The reach as ACE's chain sets it (<c>Player_Move.cs</c> <c>CreateMoveToChain</c>): no UseRadius is 0.6 m, and Magic stance takes 0.2 m off, never below 0.</summary>
    [Fact]
    public void The_use_radius_follows_ACEs_chain()
    {
        Assert.Equal(-0.1f, UseReach.Of(-0.1f, magic: false, 1f, 1f, 1f, 1f).UseRadius, 4);
        Assert.Equal(0f, UseReach.Of(-0.1f, magic: true, 1f, 1f, 1f, 1f).UseRadius, 4);
        Assert.Equal(UseReach.DefaultUseRadius, UseReach.Of(null, magic: false, 1f, 1f, 1f, 1f).UseRadius, 4);
        Assert.Equal(UseReach.DefaultUseRadius - UseReach.MagicCutMetres, UseReach.Of(null, magic: true, 1f, 1f, 1f, 1f).UseRadius, 4);
    }

    /// <summary>The live stall's stuck spot stands outside the Abode's reach by 0.42 m; the recovery's arrival, where the second Use was taken at once, inside.</summary>
    [Fact]
    public void The_stuck_spot_is_outside_and_the_recovery_inside()
    {
        var target = G(PortalAt);
        Assert.Equal(0.32, Abode.CylinderDistance(G(StuckSpot), target), 2);
        Assert.False(Abode.Within(G(StuckSpot), target));
        Assert.True(Abode.Within(G(RecoverySpot), target));
    }

    /// <summary>
    /// Why the Abode took Dora at 23:28:43 with no event inside the reach. ACE's walk-to-use chain passes on its own test (<c>Player.MoveToChain</c>, Player_Move.cs:99-152, through <c>Landblock.WithinUseRadius</c> and
    /// <c>WorldObject.IsWithinUseRadiusOf</c>, WorldObject_Use.cs:47-55): the cylinder distance within the portal's UseRadius, -0.1. It reads her position as last reported, so it only ever saw the events, and the nearest was 0.28 m out.
    /// The portal took her by its touch instead. ACE sweeps her from one reported position to the next (<c>Player.UpdatePlayerPosition</c>, Player_Tick.cs:411; <c>PhysicsObj.UpdateObjectInternalServer</c>'s transition, PhysicsObj.cs:1766-1782),
    /// and a portal it meets on the way takes her (<c>Player.OnCollideObject</c>, Player.cs:368-376; <c>Portal.OnCollideObject</c>, Portal.cs:103-106). The sweep from the fifth event to the sixth passes 1.48 m from the portal's centre seen from above,
    /// inside the hub portal's touch (its sphere at scale 0.8 and hers, <see cref="PortalKeepOff"/>).
    /// </summary>
    [Fact]
    public void The_hop_taken_with_no_event_inside_the_reach_was_the_portal_s_touch_on_the_sweep()
    {
        var target = G(PortalAt);
        Assert.All(TakenHop, at => Assert.False(Abode.Within(G(at), target)));
        Assert.Equal(0.28, Abode.CylinderDistance(G(TakenHop[^1]), target), 2);

        var (from, to) = (G(TakenHop[^2]), G(TakenHop[^1]));
        var (a, b, p) = (new Vector2(from.X, from.Y), new Vector2(to.X, to.Y), new Vector2(target.X, target.Y));
        var t = Math.Clamp(Vector2.Dot(p - a, b - a) / (b - a).LengthSquared(), 0f, 1f);
        var sweep = Vector2.Distance(p, a + ((b - a) * t));
        var touch = (PortalKeepOff.PortalSphereMetres * 0.8f) + PortalKeepOff.BodyRadiusMetres; // the hub's DefaultScale 0.8 (weenie 42175, PropertyFloat 39)
        Assert.Equal(1.48, sweep, 2);
        Assert.True(sweep < touch, $"{sweep:0.000} against the touch {touch:0.000}");
    }

    private static Vector3 G(Vector3 at)
    {
        var q = NavMap.FromCellFrame(Frame(at));
        return new Vector3(q.Global, q.Z);
    }

    /// <summary>Events from another controller are not counted.</summary>
    [Fact]
    public void Another_controllers_events_are_left_out()
    {
        using var watch = new UseHandOverPositions(PortalAt, Abode, _ => false);
        watch.OnSent(null!, Frame(StuckSpot));
        watch.Drain((_, _, _, _) => { });
        Assert.Equal(0, watch.Count);
    }

    private static CellFrame Frame(Vector3 at) => new(PortalCell, new AcFrame(at, Quaternion.Identity));
}
