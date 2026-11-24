using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.World;
using Lifestone.Net.Types;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>
/// The body of a creature the creature layer does not count (M6 4 W2, <c>m6-npc-in-door-lane</c>): an NPC or a vendor, which the player's physics meets as a solid body
/// (<c>CPhysicsObj::FindObjCollisions</c>, 11.6096 0x0050FB20, as <see cref="Lifestone.Client.Physics.ServerObjectPhysicsHost"/> ports it) but the planner never saw, since the
/// confirmer checks the fixed world only (docs/wayfinding.md "The confirmer").
/// </summary>
/// <param name="Guid">The object's id.</param>
/// <param name="Name">Its name, for the log.</param>
/// <param name="Centre">Its centre in global metres (<see cref="NavPoint.Global"/>).</param>
/// <param name="Radius">Its own radius: its Setup's radius times its scale, as the physics object's (<c>PhysicsObj.Radius</c>).</param>
/// <param name="Z">Its feet's z.</param>
/// <param name="Outdoor">True when it stands in an outdoor cell (on the lattice); false for a body in a room (the room graph's, <see cref="NpcBodies.SeenIndoor"/>).</param>
/// <param name="Height">How tall it stands over its feet: its Setup's height times its scale (<see cref="SetupShapes.Height"/>); NaN when not read (<see cref="NpcBodies.SharesHeight"/> then takes the band <see cref="NpcBodies.HeightBandMetres"/>).</param>
public readonly record struct NavBody(uint Guid, string Name, Vector2 Centre, float Radius, float Z, bool Outdoor, float Height = float.NaN);

/// <summary>A body in a room as the room graph keeps it off (<see cref="RoomGraph.Bodies"/>): its disc (the walker's radius plus its own, less the graze <see cref="NpcBodies.MeetSlackMetres"/>) from its feet up to its height.</summary>
/// <param name="Guid">The object's id.</param>
/// <param name="Name">Its name, for the log.</param>
/// <param name="Centre">Its centre, global metres.</param>
/// <param name="Z">Its feet's z in its landblock's frame.</param>
/// <param name="Radius">The disc's radius in metres: no step of a plan passes nearer its centre at its heights.</param>
/// <param name="Height">How tall it stands (<see cref="NavBody.Height"/>), NaN when not read.</param>
public readonly record struct RoomBody(uint Guid, string Name, Vector2 Centre, float Z, float Radius, float Height = float.NaN)
{
    /// <summary>
    /// Whether the straight step from <paramref name="a"/> at <paramref name="za"/> to <paramref name="b"/> at <paramref name="zb"/> (global metres) passes through <paramref name="body"/>'s disc where the walker and the body
    /// share a height (<see cref="NpcBodies.SharesHeight"/>). A step that starts inside the disc meets it only when it goes nearer the centre.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="a">The step's start.</param>
    /// <param name="za">Its height.</param>
    /// <param name="b">The step's end.</param>
    /// <param name="zb">Its height.</param>
    public static bool Meets(in RoomBody body, Vector2 a, float za, Vector2 b, float zb)
    {
        if (!NpcBodies.SharesHeight(body.Centre, body.Z, body.Height, body.Radius, a, za, b, zb))
        {
            return false;
        }

        var start = Vector2.Distance(a, body.Centre);
        var nearest = NpcBodies.SegmentDistance(body.Centre, a, b);
        return start <= body.Radius ? nearest < start - 0.01f : nearest < body.Radius;
    }
}

/// <summary>A source of the bodies of the creatures the creature layer leaves out (the NPCs and vendors the client sees).</summary>
public interface INavBodyFeed
{
    /// <summary>Clears <paramref name="into"/> and fills it with every body within <paramref name="maxMetres"/> of <paramref name="from"/> (global metres).</summary>
    void Fill(Vector2 from, float maxMetres, List<NavBody> into);

    /// <summary>
    /// M6 sprint (<c>m6-vendor-reach</c>): the live place of the object <paramref name="guid"/>, as the client holds it (its object table's position: what the client draws), whether or not it is a body on the plan (a hostile
    /// creature, a chest), so an object goal's arrival is measured to where the object is now (<c>NavRunner.CheckArrival</c>). False when it is not in view; a feed that does not say returns false and the goal's planned point stands.
    /// </summary>
    /// <param name="guid">The object's id.</param>
    /// <param name="at">Its cell and frame.</param>
    bool TryPlace(uint guid, out CellFrame at)
    {
        at = default;
        return false;
    }
}

/// <summary>
/// The NPCs' bodies from the client's object table (M6 4 W2): every creature (ItemType bit 0x10) that is placed, not the player or another player (0x8), not
/// ethereal (PhysicsState 0x4: the physics lets the body through), not known dead, and that <see cref="HostileCreatureFeed.IsHostile"/> leaves out (not attackable,
/// or a vendor, 0x200): the Scrivener of Item Magic before Holtburg's scriveners' door is one; and, by the ruling of 2026-11-21 (<see cref="IsBody"/>), every other solid object that is no portal and no
/// door and whose Setup the physics meets at walking height: a lifestone, a bind stone, a town sign, a well, a chest, a statue (<see cref="ObjectRadiusOf"/> sizes it by that shape). A creature's radius is its Setup's radius (retail <c>CSetup::radius</c>,
/// <see cref="HostileCreatureFeed.SetupRadii"/>) times its scale, and beyond a person's width only what its collision shape blocks (<see cref="BodyRadius"/>, M6 item 14); <see cref="NavCreatures.UnknownCreatureRadiusMetres"/> when there is no lookup or no Setup id (logged once).
/// A creature whose Setup the lookup cannot read (not in the dats, or of no radius) is not a body (M6 4 f3, logged once by name, <c>npc-setup-unread</c>): the player's physics has no shape for it either,
/// so the walker never meets it. Live (M6 4 round 1, Holtburg): the "Bottle" in 0xA9B40155 is a creature to the client (ACE weenie 40526 <c>ace40526-bottle</c>, ItemType 16, WeenieType 10,
/// PropertyBool 83 NpcLooksLikeObject, which the wire does not carry), with Setup 0x02001A57, which the lookup could not read; it was counted a body of 1 m.
/// Allocates nothing once the list has grown.
/// </summary>
/// <param name="objects">The session's object table.</param>
/// <param name="self">The player's id.</param>
/// <param name="log">The log, or null.</param>
/// <param name="setupRadius">A Setup's radius by its id (<see cref="HostileCreatureFeed.SetupRadii"/>); null for none (every body then assumes 1 m, logged once).</param>
public sealed class NpcBodyFeed(WorldObjectTable objects, uint self, ILogSink? log = null, Func<uint, float?>? setupRadius = null) : INavBodyFeed
{
    private readonly WorldObjectTable _objects = objects ?? throw new ArgumentNullException(nameof(objects));
    private bool _radiusLogged;
    private bool _unreadLogged;

    /// <summary>
    /// The ObjectDescriptionFlags bits of a lifestone (<c>BF_LIFESTONE</c> 0x4000) and of an allegiance bind stone (<c>BF_BINDSTONE</c> 0x8000000), as <see cref="Lifestone.Client.Avatars.WorldContentCensus"/> reads them: solid fixed
    /// objects the server places, which the player's physics meets (<see cref="Lifestone.Client.Physics.ServerObjectPhysicsHost"/>: "creatures stop at each other, the player, doors and lifestones") and which are no creature.
    /// </summary>
    public const uint StoneFlags = 0x4000 | 0x8000000;

    /// <summary>The ObjectDescriptionFlags bit of a portal (<c>BF_PORTAL</c> 0x40000, as <see cref="Lifestone.Client.Avatars.WorldContentCensus"/> reads it): a portal is the portal keep-off's (<see cref="PortalKeepOff"/>), never a body.</summary>
    public const uint PortalFlag = 0x40000;

    /// <summary>The ObjectDescriptionFlags bit of a door (<c>BF_DOOR</c> 0x1000): a door is the door crossings' (<see cref="DoorCrossings"/>: stop, Use, wait for it to turn Ethereal), never a body.</summary>
    public const uint DoorFlag = 0x1000;

    /// <summary>
    /// Whether <paramref name="o"/> is a body as the feed counts one: placed, solid (not Ethereal), not the player or another player, and either a living creature that is not hostile or that a fight-back left standing (docs/session.md
    /// section 196.5), or any other object that is no
    /// portal and no door (<see cref="PortalFlag"/>, <see cref="DoorFlag"/>). Whether such an object is a body on the plan is then its shape's: <see cref="Fill"/> keeps it only when its Setup has a collision shape at walking
    /// height (<see cref="SetupShapes.ObjectShapeRadius"/>), as the player's physics meets it.
    /// <para>M6 sprint (run 6, 2026-11-20 03:16:39 UTC, the video's 5:38:25): Lifestone Recall lands on the tied lifestone's own point (ACE WorldObject_Magic.cs 1087-1095 @95ef426d,
    /// <c>LinkedLifestone</c>, which Lifestone Tie sets to the lifestone's location, 974), so every trip home starts inside Holtburg's lifestone 0x7A9B404F; the planner did not know the lifestone (no creature),
    /// planned the walk to Archmage Cindrue straight out of it to the north-east, and the body pressed along the stone (two touches, two stuck rungs) into Alcott, who stands 3.0 m from its centre. The stone touched
    /// the walker on 9 of the run's 27 arrivals there. A start inside a body's disc may leave it, moving outward (<see cref="NavScars.SetBodies"/>), so the walk out of the stone stays planned.</para>
    /// <para>M6 sprint (the owner's correction of 2026-11-21: she must never be unaware of people, signs or trees): every solid object, not only the stones. ACE stops a moving body at any object that is not Ethereal
    /// (<c>PhysicsObj.FindObjCollisions</c>, Source/ACE.Server/Physics/PhysicsObj.cs:381-412 @95ef426d: only Ethereal lets it through; IgnoreCollisions is the object's own moves, and Lifestone's
    /// <see cref="Lifestone.Client.Physics.ServerObjectPhysicsHost"/> gives the player's physics every object whose Setup has a shape). The census (docs/session.md section 130; read-only SELECTs on the world database,
    /// every Setup read from the dats): of the objects the world places, 1,309 Generic (the town signs Uziz, Samsur, Dryreach, the Agent of the Arcanum statues, signposts), 1,582 Switch (wells, fountains, kegs, levers),
    /// 2,933 Chest, 298 Book (the LIFESTONES SIGN, Settlement Portals boards) and the bind stones (InGameStatKeeper 27547) are solid, and the planner knew none of them. Runs 1-12 and ladders 45-67: 774 touches where the physics
    /// pushed her off (bumps at running speed, rarely a stop), of them the well in Dryreach 30, the Agent of the Arcanum 35 and the town signs 16.</para>
    /// </summary>
    /// <param name="o">The object.</param>
    /// <param name="self">The player's id.</param>
    /// <param name="keptClear">The walks' board (<see cref="WalkAwareness.IsKeptClear"/>): a hostile creature still standing when a fight-back ended is a body too; null: none is.</param>
    public static bool IsBody(WorldObject o, uint self, WalkAwareness? keptClear = null)
    {
        ArgumentNullException.ThrowIfNull(o);
        if (o.Guid == self || o.IsSelf || o.Position is null || (o.DescriptionFlags & WorldObjectTable.PlayerFlag) != 0 || (o.State & PhysicsState.Ethereal) != 0)
        {
            return false;
        }

        return IsCreature(o)
            ? o.Health is not <= 0f && o.Motion is not { Forward: WorldObjectTable.DeadMotionLowWord } && (!HostileCreatureFeed.IsHostile(o, self) || keptClear?.IsKeptClear(o.Guid) == true)
            : (o.DescriptionFlags & (PortalFlag | DoorFlag)) == 0;
    }

    private static bool IsCreature(WorldObject o) => (o.ItemType & HostileCreatureFeed.CreatureItemType) != 0;

    /// <inheritdoc/>
    public void Fill(Vector2 from, float maxMetres, List<NavBody> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        float max2 = maxMetres * maxMetres;
        foreach (var o in _objects.All)
        {
            if (!IsBody(o, self, _objects.WalkAwareness))
            {
                continue;
            }

            var at = o.Position!.Value;
            var centre = NavMap.FromCellFrame(at).Global;
            if (Vector2.DistanceSquared(centre, from) > max2)
            {
                continue;
            }

            if (RadiusOf(o) is not { } radius)
            {
                continue;
            }

            into.Add(new NavBody(o.Guid, o.Name, centre, radius, at.Origin.Z, LandDefs.IsOutdoorCell(at.CellId), HeightOf(o)));
        }
    }

    /// <inheritdoc/>
    public bool TryPlace(uint guid, out CellFrame at)
    {
        if (guid != 0 && _objects.TryGet(guid, out var o) && o.Position is { } p && p.CellId != 0)
        {
            at = p;
            return true;
        }

        at = default;
        return false;
    }

    /// <summary>
    /// A person's body: the human Setup 0x02000001's radius (retail <c>CSetup::radius</c> 0.68 m at scale 1, <c>HoltburgScrivenerWalkDatTests</c> reads it from the dats), the widest a townsperson is. A body no wider is
    /// sized as before; a wider one is not trusted to its model's bounds.
    /// </summary>
    public const float PersonRadiusMetres = 0.68f;

    /// <summary>
    /// M6 item 14 (<c>m6-forge-in-smithy-lane</c>, live 2026-11-12 01:02 UTC): a body's radius on the plan. The Setup's radius is the model's bounds: right for a person, far too wide for an object the server types a creature
    /// (Holtburg's Salvaging Forge, ACE weenie 30461: Setup radius 2.07 m at scale 1.4, a disc of 3.38 m that closed the lane to the smithy's door, which the walker's own physics passes 3.3 m from its centre). So: no wider than
    /// its bounds (<paramref name="bounds"/>), and beyond a person's width (<see cref="PersonRadiusMetres"/>) only as wide as what its collision shape blocks at walking height (<paramref name="shape"/>:
    /// <see cref="SetupShapes.ShapeRadius"/> times the scale). With no shape read (a lookup that carries none, or a Setup whose collision is its parts' geometry) the body is a person's width: the walker's physics, which
    /// holds the object's real shape, meets what the disc leaves out, and a disc too wide closes a lane for good where one too narrow costs a re-plan. A standing person is walked round exactly as before: nothing on the wire
    /// tells a fixed object from an NPC who never moves, so every such creature stays a body.
    /// </summary>
    /// <param name="bounds">The Setup's radius times the object's scale.</param>
    /// <param name="shape">The collision shape's radius at walking height times the scale, or null when not read.</param>
    public static float BodyRadius(float bounds, float? shape) => MathF.Min(bounds, MathF.Max(PersonRadiusMetres, shape ?? 0f));

    /// <summary>
    /// M6 sprint (solid objects, 2026-11-21): an object's radius on the plan, or null when it is no body. An object that is no creature is as wide as what the player's physics meets at walking height: its physics BSP's
    /// reach when its Setup has one, else its cylinders' and spheres' (<see cref="SetupShapes.ObjectShapeRadius"/>), times its scale, never wider than its bounds; no shape there (an awning, a lamp over the street, a
    /// decal, no Setup) is no body. A lookup that reads no shapes (a test's lambda) sizes it by its bounds. No person's floor: a signpost is 0.24 m, not a person.
    /// </summary>
    private float? ObjectRadiusOf(WorldObject o)
    {
        var physics = o.Created.Physics;
        if (setupRadius is null || physics.SetupId is not { } id || id == 0 || setupRadius(id) is not { } bounds || bounds <= 0f)
        {
            return null; // no Setup the lookup reads: the player's physics has no shape for it either (ServerObjectPhysicsHost)
        }

        var scale = physics.Scale is { } s and > 0f ? s : 1f;
        if (SetupShapes.Of(setupRadius) is not { } shapes)
        {
            return bounds * scale;
        }

        if (shapes.ObjectShapeRadius(id) is not { } shape)
        {
            return null;
        }

        var radius = MathF.Min(bounds, shape) * scale;
        if (_objectKinds.Add(o.Weenie.WeenieClassId))
        {
            log?.Info("wayfinding", "a solid object is a body on the plan (m6-solid-objects)", new LogField("object", o.Name), new LogField("class", o.Weenie.WeenieClassId), new LogField("setup", string.Create(CultureInfo.InvariantCulture, $"0x{id:X8}")), new LogField("radius_m", radius.ToString("0.00", CultureInfo.InvariantCulture)));
        }

        return radius;
    }

    private readonly HashSet<uint> _objectKinds = [];

    /// <summary>The body's height over its feet: its Setup's height (<see cref="SetupShapes.Height"/>) times its scale, or NaN when the lookup reads no shapes or the Setup gives none.</summary>
    private float HeightOf(WorldObject o)
    {
        var physics = o.Created.Physics;
        return physics.SetupId is { } id and not 0 && SetupShapes.Of(setupRadius)?.Height(id) is { } height
            ? height * (physics.Scale is { } s and > 0f ? s : 1f)
            : float.NaN;
    }

    /// <summary>The body's radius, or null when it is no body: a lookup was given and cannot read the object's Setup (the physics has no shape for it).</summary>
    private float? RadiusOf(WorldObject o)
    {
        if (!IsCreature(o))
        {
            return ObjectRadiusOf(o);
        }

        var physics = o.Created.Physics;
        if (setupRadius is not null && physics.SetupId is { } id and not 0)
        {
            if (setupRadius(id) is { } radius and > 0f)
            {
                var scale = physics.Scale is { } s and > 0f ? s : 1f;
                return BodyRadius(radius * scale, SetupShapes.Of(setupRadius)?.ShapeRadius(id) * scale);
            }

            if (!_unreadLogged)
            {
                _unreadLogged = true;
                log?.Warn("wayfinding", "npc-setup-unread: a creature's Setup is not in the dats or has no radius; the physics has no shape for it, so it is not a body on the plan (a prop the server types a creature)", new LogField("npc", o.Name), new LogField("guid", o.Guid), new LogField("setup", id));
            }

            return null;
        }

        if (!_radiusLogged)
        {
            _radiusLogged = true;
            log?.Warn("wayfinding", "an NPC's Setup radius could not be read (no lookup, no Setup id, or not in the dats); its body's disc assumes 1 m", new LogField("npc", o.Name), new LogField("setup", physics.SetupId ?? 0), new LogField("assumed_m", NavCreatures.UnknownCreatureRadiusMetres));
        }

        return NavCreatures.UnknownCreatureRadiusMetres;
    }
}

/// <summary>
/// A run's NPC bodies on the plan (M6 4 W2, <c>m6-npc-in-door-lane</c>; docs/wayfinding.md "The creature layer"). At each plan the runner reads the bodies
/// (<see cref="Refresh"/>), stamps those within <see cref="RouteMetres"/> of the way as blocked discs (<see cref="NavScars.SetBodies"/>: the walker's radius
/// plus the body's own, <see cref="DiscRadius"/>), and checks the planned path against every body it read (<see cref="FirstMeeting"/>): a body met by a path planned
/// with it stamped stands where the plan cannot go round (a doorway lane, a gap narrower than the body and the disc). Left out: the request's own object (a walk to an
/// NPC still reaches it), a body whose disc holds the goal point (the walk ends at its stand), a body in a room (the room graph knows no bodies:
/// <c>TODO(m6-npc-indoor-bodies)</c>) and a body more than <see cref="HeightBandMetres"/> over or under the lattice's ground at its feet (a balcony over a
/// street). Not retail: the player walked round an NPC himself; every constant here is Lifestone's own. Game thread only; allocates nothing once warm.
/// </summary>
public sealed class NpcBodies
{
    /// <summary>A body within this of the way (the straight line to the goal, or a planned path) is stamped (the brief's "about 30 m of the route").</summary>
    public const float RouteMetres = 30f;

    /// <summary>A body whose feet are more than this over or under the lattice's ground at its centre stands on another level (a balcony): not on the lattice.</summary>
    public const float HeightBandMetres = 1.5f;

    /// <summary>
    /// How much of a disc's edge a path may graze before it meets the body: the Setup's bounding radius (0.68 m for the human Setup 0x02000001) is larger than
    /// the human cylinder the physics collides (0.48 m), so a path 0.2 m inside the disc still clears the body.
    /// </summary>
    public const float MeetSlackMetres = 0.2f;

    /// <summary>The wait before the one replan when a body stands in the way the plan cannot go round (the runner's <c>npc-in-lane</c>).</summary>
    public const double LaneWaitSeconds = 3.0;

    /// <summary>Plans a runner's plan may make for the bodies (the first, then with the bodies near the planned path, then once more).</summary>
    public const int MaxPlans = 3;

    private readonly List<NavBody> _fill = [];
    private readonly List<NavBody> _seen = [];
    private readonly List<NavBody> _indoor = [];
    private readonly List<NavBody> _stamped = [];
    private readonly List<(Vector2 Centre, float Radius)> _discs = [];
    private readonly List<RoomBody> _roomDiscs = [];
    private readonly List<(NavBody Body, float Gap)> _offLevel = [];

    /// <summary>The bodies the last <see cref="Refresh"/> kept (outdoor, on the lattice's level, neither the goal's object nor holding the goal).</summary>
    public IReadOnlyList<NavBody> Seen => _seen;

    /// <summary>
    /// M6 sprint (solid objects, 2026-11-21; closes <c>TODO(m6-npc-indoor-bodies)</c>): the bodies in rooms the last <see cref="Refresh"/> kept (neither the goal's object nor holding the goal). Every one is a wall of the room
    /// graph's plans (<see cref="StampRooms"/>, <see cref="RoomGraph.Bodies"/>), at its storey.
    /// </summary>
    public IReadOnlyList<NavBody> SeenIndoor => _indoor;

    /// <summary>The bodies stamped on the plan.</summary>
    public IReadOnlyList<NavBody> Stamped => _stamped;

    /// <summary>The bodies in rooms the last refresh kept (<see cref="SeenIndoor"/>).</summary>
    public int Indoor { get; private set; }

    /// <summary>The bodies the last refresh left out because their disc holds the goal point.</summary>
    public int AtGoal { get; private set; }

    /// <summary>The bodies the last refresh left out because they stand on another level than the lattice's ground.</summary>
    public int OffLevel { get; private set; }

    /// <summary>M6 sprint (live 2026-11-19 01:52 UTC, run 3: one body was left out as off its level on every plan of the walk that stood against the Scrivener of Item Magic, and the log could not say which): the bodies the last refresh left out as off level, with the gap in metres between their feet and the lattice's ground at their centre.</summary>
    public IReadOnlyList<(NavBody Body, float Gap)> OffLevelBodies => _offLevel;

    /// <summary>A body's disc: the walker's radius (<see cref="NavCreatures.PlayerRadiusMetres"/>) plus the body's own.</summary>
    /// <param name="bodyRadius">The body's own radius.</param>
    public static float DiscRadius(float bodyRadius) => NavCreatures.PlayerRadiusMetres + bodyRadius;

    /// <summary>
    /// The walker's height over her feet: retail <c>CSetup::height</c> of the human Setup 0x02000001, 1.84 m at scale 1 (<c>TownNetworkWalkDatTests.A_body_climbs_the_tower_past_the_townspeople_on_its_floor_under_the_spiral</c> reads it from the dats). Every player is that Setup.
    /// </summary>
    public const float WalkerHeightMetres = 1.84f;

    /// <summary>
    /// Whether the straight step from <paramref name="a"/> at <paramref name="za"/> to <paramref name="b"/> at <paramref name="zb"/> (global metres; the heights are the walker's feet) shares a height with a body whose feet stand
    /// at <paramref name="z"/>, over the part of the step within <paramref name="radius"/> of the body's <paramref name="centre"/> (the nearest point when the step stays outside): the walker, from her feet up
    /// <see cref="WalkerHeightMetres"/>, and the body, from its feet up <paramref name="height"/>, overlap. Retail and ACE collide the two bodies' shapes in three dimensions (<c>CPhysicsObj::FindObjCollisions</c>,
    /// 11.6096 0x0050FB20; ACE PhysicsObj.cs:381-412 @95ef426d), so a body on the floor under a ramp is passed over and a body on a balcony is walked under. With no height read (NaN) the band
    /// <see cref="HeightBandMetres"/> stands for both heights. The one rule for every meeting of a step with a body: the plan's (<see cref="FirstMeeting"/>), the room graph's (<see cref="RoomBody.Meets"/>) and the runner's look ahead.
    /// </summary>
    /// <param name="centre">The body's centre.</param>
    /// <param name="z">Its feet's height.</param>
    /// <param name="height">Its height over its feet, or NaN.</param>
    /// <param name="radius">The disc's radius: the part of the step it measures.</param>
    /// <param name="a">The step's start.</param>
    /// <param name="za">Its height.</param>
    /// <param name="b">The step's end.</param>
    /// <param name="zb">Its height.</param>
    public static bool SharesHeight(Vector2 centre, float z, float height, float radius, Vector2 a, float za, Vector2 b, float zb)
    {
        var ab = b - a;
        var length = ab.Length();
        float t0 = 0f, t1 = 0f;
        if (length > 1e-4f)
        {
            var along = Vector2.Dot(centre - a, ab) / length;
            var across2 = Vector2.DistanceSquared(centre, a) - (along * along);
            var half = across2 < radius * radius ? MathF.Sqrt((radius * radius) - across2) : 0f;
            t0 = Math.Clamp((along - half) / length, 0f, 1f);
            t1 = Math.Clamp((along + half) / length, 0f, 1f);
        }

        var z0 = za + ((zb - za) * t0);
        var z1 = za + ((zb - za) * t1);
        var above = float.IsNaN(height) ? HeightBandMetres : height;
        var below = float.IsNaN(height) ? HeightBandMetres : WalkerHeightMetres;
        return MathF.Min(z0, z1) < z + above && MathF.Max(z0, z1) > z - below;
    }

    /// <summary>The distance from <paramref name="p"/> to the segment <paramref name="a"/>-<paramref name="b"/>.</summary>
    public static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var len2 = ab.LengthSquared();
        var t = len2 <= 1e-8f ? 0f : Math.Clamp(Vector2.Dot(p - a, ab) / len2, 0f, 1f);
        return Vector2.Distance(p, a + (ab * t));
    }

    /// <summary>
    /// Reads the bodies within <paramref name="maxMetres"/> of <paramref name="from"/> and keeps those on the plan: not <paramref name="ignore"/> (the goal's object),
    /// outdoors, not holding <paramref name="goal"/> in their disc, and, over <paramref name="map"/>, within <see cref="HeightBandMetres"/> of the ground at their
    /// centre. Clears the stamped list.
    /// </summary>
    public void Refresh(INavBodyFeed feed, Vector2 from, float maxMetres, uint ignore, Vector2 goal, NavMap? map)
    {
        Fill(feed, from, maxMetres);
        Rebuild(ignore, goal, map);
    }

    /// <summary>
    /// The thinking thread (docs/thinking-thread.md): the part of <see cref="Refresh"/> that reads the feed (the game's objects), on the game thread before a plan is handed over. <see cref="Rebuild"/> then
    /// works from what it read, on any thread.
    /// </summary>
    public void Fill(INavBodyFeed feed, Vector2 from, float maxMetres)
    {
        ArgumentNullException.ThrowIfNull(feed);
        feed.Fill(from, maxMetres, _fill);
    }

    /// <summary>
    /// The part of <see cref="Refresh"/> after the feed's read (<see cref="Fill"/>): the kept bodies from the bodies last read, the stamped list cleared. It reads nothing live (the map is lent while a plan
    /// on the thinking thread runs it), so the same read gives the same lists every time.
    /// </summary>
    public void Rebuild(uint ignore, Vector2 goal, NavMap? map)
    {
        _seen.Clear();
        _indoor.Clear();
        _stamped.Clear();
        _offLevel.Clear();
        Indoor = 0;
        AtGoal = 0;
        OffLevel = 0;
        foreach (var b in _fill)
        {
            if (b.Guid == ignore && ignore != 0)
            {
                continue;
            }

            if (Vector2.Distance(goal, b.Centre) <= DiscRadius(b.Radius))
            {
                AtGoal++;
                continue;
            }

            if (!b.Outdoor)
            {
                Indoor++;
                _indoor.Add(b);
                continue;
            }

            if (map is not null && map.TryGetNode(NavPoint.FromGlobal(b.Centre, b.Z), out var node) && MathF.Abs(node.Z - b.Z) > HeightBandMetres)
            {
                OffLevel++;
                _offLevel.Add((b, b.Z - node.Z));
                continue;
            }

            _seen.Add(b);
        }
    }

    /// <summary>Stamps the seen bodies within <see cref="RouteMetres"/> of the line <paramref name="a"/>-<paramref name="b"/>; returns how many it added.</summary>
    public int SelectNear(Vector2 a, Vector2 b)
    {
        var added = 0;
        foreach (var body in _seen)
        {
            if (!IsStamped(body.Guid) && SegmentDistance(body.Centre, a, b) <= RouteMetres)
            {
                _stamped.Add(body);
                added++;
            }
        }

        return added;
    }

    /// <summary>Stamps the seen bodies within <see cref="RouteMetres"/> of a segment of <paramref name="path"/>; returns how many it added.</summary>
    public int SelectNear(IReadOnlyList<NavWaypoint> path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var added = 0;
        foreach (var body in _seen)
        {
            if (IsStamped(body.Guid))
            {
                continue;
            }

            for (var i = 0; i + 1 < path.Count; i++)
            {
                if (SegmentDistance(body.Centre, NavMap.FromCellFrame(path[i].At).Global, NavMap.FromCellFrame(path[i + 1].At).Global) <= RouteMetres)
                {
                    _stamped.Add(body);
                    added++;
                    break;
                }
            }
        }

        return added;
    }

    /// <summary>M6 sprint (solid objects): whether the body <paramref name="guid"/> is one of the bodies in rooms the last refresh kept (the room graph's walls).</summary>
    public bool IsKeptIndoor(uint guid)
    {
        foreach (var b in _indoor)
        {
            if (b.Guid == guid)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the body <paramref name="guid"/> is stamped.</summary>
    public bool IsStamped(uint guid)
    {
        foreach (var b in _stamped)
        {
            if (b.Guid == guid)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gives <paramref name="scars"/> the stamped bodies' discs (<see cref="NavScars.SetBodies"/>).</summary>
    public void Stamp(NavScars scars)
    {
        ArgumentNullException.ThrowIfNull(scars);
        _discs.Clear();
        foreach (var b in _stamped)
        {
            _discs.Add((b.Centre, DiscRadius(b.Radius)));
        }

        scars.SetBodies(_discs);
    }

    /// <summary>
    /// M6 sprint (solid objects): gives <paramref name="rooms"/> the bodies in rooms (<see cref="SeenIndoor"/>) as walls of its plans (<see cref="RoomGraph.Bodies"/>): each disc the walker's radius plus the body's own, at
    /// its feet's height; or none when <paramref name="on"/> is false (the plan made without the bodies).
    /// </summary>
    /// <param name="rooms">The room graph, or null for a source without one.</param>
    /// <param name="on">False to clear its bodies.</param>
    public void StampRooms(RoomGraph? rooms, bool on = true)
    {
        if (rooms is null)
        {
            return;
        }

        _roomDiscs.Clear();
        if (on)
        {
            foreach (var b in _indoor)
            {
                _roomDiscs.Add(new RoomBody(b.Guid, b.Name, b.Centre, b.Z, DiscRadius(b.Radius) - MeetSlackMetres, b.Height));
            }
        }

        rooms.Bodies = _roomDiscs.Count == 0 ? [] : [.. _roomDiscs];
    }

    /// <summary>Forgets the bodies (a run without a feed, or a new run).</summary>
    public void Clear()
    {
        _fill.Clear();
        _seen.Clear();
        _indoor.Clear();
        _stamped.Clear();
        Indoor = 0;
        AtGoal = 0;
        OffLevel = 0;
    }

    /// <summary>
    /// The first seen body, in the order of the path, whose disc (less <see cref="MeetSlackMetres"/>) a segment of <paramref name="path"/> that starts outdoors
    /// passes through where the walker and the body share a height (<see cref="SharesHeight"/>), or null. A body whose disc holds <paramref name="start"/> is not met: the body stands beside it already, and the plan
    /// lets the route leave a disc the start is in.
    /// </summary>
    public NavBody? FirstMeeting(IReadOnlyList<NavWaypoint> path, Vector2 start)
    {
        ArgumentNullException.ThrowIfNull(path);
        for (var i = 0; i + 1 < path.Count; i++)
        {
            var a = NavMap.FromCellFrame(path[i].At).Global;
            var b = NavMap.FromCellFrame(path[i + 1].At).Global;
            var za = path[i].At.Origin.Z;
            var zb = path[i + 1].At.Origin.Z;
            foreach (var body in path[i].Indoor ? _indoor : _seen) // M6 sprint (solid objects): a leg in a room meets the bodies in rooms, a leg outdoors the bodies on the lattice
            {
                var disc = DiscRadius(body.Radius);
                if (Vector2.Distance(start, body.Centre) <= disc)
                {
                    continue;
                }

                if (SegmentDistance(body.Centre, a, b) < disc - MeetSlackMetres && SharesHeight(body.Centre, body.Z, body.Height, disc - MeetSlackMetres, a, za, b, zb))
                {
                    return body;
                }
            }
        }

        return null;
    }
}
