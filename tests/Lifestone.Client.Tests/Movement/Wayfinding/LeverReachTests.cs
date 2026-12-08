using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The live door feed's lever reach (<see cref="SessionDoorFeed.LeverGap"/>): ACE's measure of a Use (<c>WorldObject.IsWithinUseRadiusOf</c>, <c>Position.CylinderDistance</c>: three-dimensional, edge to edge)
/// taken from where her body stands, not from the server's last echo of her (docs/wayfinding.md, "Lever doors").
/// </summary>
public sealed class LeverReachTests
{
    private const uint Self = 0x50000001;

    /// <summary>Copper Legion Keep's wall-torch lever (landblock_instance 0x70018008, weenie 7323 leverwalltorch, Setup 0x020001E5, PropertyFloat 54 UseRadius 2; SELECT on ace_world).</summary>
    private const uint Lever = 0x70018008;

    private const uint LeverSetup = 0x020001E5;

    private const uint HumanSetup = 0x02000001;

    private const float UseRadius = 2f;

    private const uint Cell = 0x001801D0;

    private static readonly Vector3 LeverAt = new(86f, -124.895f, 1.5f);

    /// <summary>
    /// One row a stand. The first four are where the walk to lever 0x70018008 ended in Dora's run at auto-copper-legion-keep-0018 (tag ending 0744-09, game-logs/lifestone.log, the "arrived: the object
    /// is in reach" line of each trip) and the gap that run refused on, measured from the echo; the echo here stands on the line from the lever through her body, as far out as that gap puts it.
    /// From her body the gap is within the use radius, so the Use goes; the last row stands beyond it however the echo stands, so it still refuses.
    /// </summary>
    /// <param name="x">Her body's x in cell 0x001801D0.</param>
    /// <param name="y">Her body's y.</param>
    /// <param name="echoGap">The gap the run logged, from the server's echo of her.</param>
    /// <param name="gap">ACE's measure from her body.</param>
    /// <param name="uses">True when the Use is sent (the gap is within the use radius).</param>
    [Theory]
    [InlineData(86.753f, -123.14f, 2.37f, 1.746f, true)] // 11:07:29.780
    [InlineData(85.806f, -122.92f, 2.29f, 1.806f, true)] // 11:09:10.242
    [InlineData(85.81f, -123.029f, 2.09f, 1.720f, true)] // 11:14:35.258
    [InlineData(87.655f, -123.934f, 2.20f, 1.750f, true)] // 11:19:56.998
    [InlineData(86f, -120f, 2.29f, 4.439f, false)]
    public void The_lever_is_measured_from_where_her_body_stands_not_from_the_servers_last_echo(float x, float y, float echoGap, float gap, bool uses)
    {
        var body = new Vector3(x, y, 0.005f);
        var h = new ActionHarness(offline: true);
        h.Api.UseShots(new Bodies());
        var echo = EchoAt(body, echoGap);
        h.State.Self.Guid = Self;
        h.State.Self.Position = echo;
        h.State.Objects.Set(Make(Self, HumanSetup, echo));
        h.State.Objects.Set(Make(Lever, LeverSetup, new CellFrame(Cell, new AcFrame(LeverAt, new Quaternion(0f, 0f, -1f, 0f)))));
        var feed = new SessionDoorFeed(new View(h));

        var measured = feed.LeverGap(Lever, new CellFrame(Cell, new AcFrame(body, Quaternion.Identity)));

        Assert.NotNull(measured);
        Assert.Equal(gap, measured.Value, 0.002f);
        Assert.Equal(uses, measured.Value <= UseRadius);
        Assert.Equal(echoGap, BoltLaunch.CylinderDistance(echo, Bodies.Her, new CellFrame(Cell, new AcFrame(LeverAt, Quaternion.Identity)), Bodies.It), 0.002f);
    }

    [Fact]
    public void Without_the_bodies_sizes_or_the_lever_in_the_table_the_feed_cannot_measure()
    {
        var h = new ActionHarness(offline: true);
        h.State.Self.Guid = Self;
        h.State.Objects.Set(Make(Self, HumanSetup, new CellFrame(Cell, new AcFrame(LeverAt with { Y = -123f, Z = 0f }, Quaternion.Identity))));
        var feed = new SessionDoorFeed(new View(h));
        var body = new CellFrame(Cell, new AcFrame(new Vector3(86f, -123f, 0f), Quaternion.Identity));

        Assert.Null(feed.LeverGap(Lever, body)); // no shot check, so no sizes

        h.Api.UseShots(new Bodies());
        Assert.Null(feed.LeverGap(Lever, body)); // the lever is not in the object table
    }

    /// <summary>Her place as the echo had it: on the line from the lever through her body, at the horizontal distance where ACE's measure is <paramref name="gap"/>.</summary>
    private static CellFrame EchoAt(Vector3 body, float gap)
    {
        var dz = LeverAt.Z - body.Z;
        var centre = gap + Bodies.Her.Radius + Bodies.It.Radius;
        var level = MathF.Sqrt((centre * centre) - (dz * dz));
        var toward = Vector2.Normalize(new Vector2(body.X - LeverAt.X, body.Y - LeverAt.Y));
        return new CellFrame(Cell, new AcFrame(new Vector3(LeverAt.X + (toward.X * level), LeverAt.Y + (toward.Y * level), body.Z), Quaternion.Identity));
    }

    private static WorldObject Make(uint guid, uint setup, CellFrame at)
    {
        var weenie = new WeenieDesc { Header = WeenieHeaderFlags.None, Name = "body", WeenieClassId = 1, IconId = 0x06000001, ItemType = 0, ObjectDescriptionFlags = 0 };
        var physics = new PhysicsDesc { Flags = PhysicsDescFlags.None, State = PhysicsState.None, Timestamps = new PhysicsTimestamps(1, 1, 1, 1, 1, 1, 1, 1, 1), SetupId = setup };
        return new WorldObject(new CreateObjectMsg(guid, ModelData.Empty, physics, weenie), isSelf: guid == Self, createdAt: 0) { Position = at };
    }

    /// <summary>The two bodies' sizes, as <see cref="ShotCheck"/> reads them from their Setups.</summary>
    private sealed class Bodies : IShotCheck
    {
        /// <summary>Setup 0x02000001 in the dats: Radius 0.6788225, Height 1.835 (<c>PhysicsSetup.Load</c>); Dora has no scale (no PropertyFloat 39 on her biota, SELECT on ace_shard).</summary>
        public static readonly ShotBody Her = new(1.835f, 0f, 0.6788225f);

        /// <summary>Setup 0x020001E5 in the dats: Radius 0, Height 0.</summary>
        public static readonly ShotBody It = new(0f, 0f, 0f);

        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) => new(ShotAnswer.NotChecked, "not asked");

        public ShotBody? Body(WorldObject o) => o.Physics.SetupId switch
        {
            HumanSetup => Her,
            LeverSetup => It,
            _ => null,
        };
    }

    private sealed class View(ActionHarness h) : IGameSessionView
    {
        public GameState State => h.State;

        public IEventBus Events => h.R.Bus;

        public IActionApi Actions => h.Api;

        public PlayerTools Tools => null!;

        public SessionClock Clock => h.R.Clock;

        public ActionLog ActionLog => h.ActionLog;

        public LinkStats Link => default;
    }
}
