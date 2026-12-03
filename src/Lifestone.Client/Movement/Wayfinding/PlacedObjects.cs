using Lifestone.Client.Physics;
using Lifestone.Data.World;
using PhysicsState = Lifestone.Data.Physics.PhysicsState;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>A door as ACE makes it from its weenie (<c>Door.SetEphemeralValues</c>, <c>Door.cs:37-66</c> @95ef426d).</summary>
/// <param name="Locked">Whether ACE locks it at start: PropertyBool Locked (3) or DefaultLocked (35).</param>
/// <param name="DefaultOpen">PropertyBool DefaultOpen (34): it stands open, and its reset opens it again.</param>
/// <param name="Usable">False when its ItemUseable (PropertyInt 16) is No (1): only a linked lever opens it.</param>
/// <param name="ResetSeconds">Seconds after the last use at which ACE resets it (PropertyFloat ResetInterval 11, else 30).</param>
/// <param name="UseRadius">How near the server must hold her before a Use acts, in metres (PropertyFloat UseRadius 54, else 0.6; <c>WorldObject.IsWithinUseRadiusOf</c>).</param>
public sealed record PlacedDoor(bool Locked, bool DefaultOpen, bool Usable, float ResetSeconds, float UseRadius);

/// <summary>A server object ACE places on a landblock (a <c>landblock_instance</c> row) as an offline walk's world stands it (<see cref="PlacedObjects"/>).</summary>
/// <param name="Guid">The row's guid.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Name">Its name (PropertyString 1), for the logs.</param>
/// <param name="At">Where it stands; an outdoor row's cell is the one its origin lies in.</param>
/// <param name="SetupId">Its Setup (PropertyDataId 1).</param>
/// <param name="Scale">Its scale (PropertyFloat DefaultScale 39, else 1).</param>
/// <param name="PhysicsState">The physics state ACE sends in its CreateObject (<see cref="PlacedObjects.StateOf"/>).</param>
/// <param name="Door">The door it is, or null for any other object.</param>
public sealed record PlacedObject(uint Guid, uint Wcid, string Name, CellFrame At, uint SetupId, float Scale, uint PhysicsState, PlacedDoor? Door)
{
    /// <summary>The object as the server-object host takes a CreateObject: never a creature, and the Door description bit on a door.</summary>
    public ServerObjectDescription Description => new(Guid, SetupId, Scale, PhysicsState, IsCreature: false, IsSelf: false, DescriptionFlags: Door is null ? 0u : DoorCrossings.DoorFlag);
}

/// <summary>
/// Which placed server objects stand in an offline walk's world, and how ACE makes them (docs/session.md section 217.4). The rows come from the pinned world SQL
/// (<c>MapWorld.Placed</c>); the server-object host then gives collision to those whose Setup has a shape, as it does live.
/// </summary>
public static class PlacedObjects
{
    /// <summary>WeenieType Portal 7 and Door 19 (ACE.Entity/Enum/WeenieType.cs @95ef426d).</summary>
    public const int PortalType = 7, DoorType = 19;

    /// <summary>PropertyInt PhysicsState (93) and ItemUseable (16).</summary>
    public const int PhysicsStateProperty = 93, ItemUseableProperty = 16;

    /// <summary>PropertyBool Locked (3), DefaultOpen (34) and DefaultLocked (35).</summary>
    public const int LockedProperty = 3, DefaultOpenProperty = 34, DefaultLockedProperty = 35;

    /// <summary>PropertyFloat ResetInterval (11) and UseRadius (54).</summary>
    public const int ResetIntervalProperty = 11, UseRadiusProperty = 54;

    /// <summary>The use radius ACE takes for an object with none, in metres (<c>WorldObject.IsWithinUseRadiusOf</c>, <c>WorldObject_Use.cs:47-55</c> @95ef426d).</summary>
    public const float DefaultUseRadius = 0.6f;

    /// <summary>
    /// The state of an object with no PropertyInt PhysicsState: <c>PhysicsGlobals.DefaultState</c> (<c>Physics/PhysicsGlobals.cs:25</c> @95ef426d), EdgeSlide, LightingOn, Gravity and ReportCollisions.
    /// </summary>
    public const uint DefaultState = (uint)PhysicsState.DefaultForNewObject;

    /// <summary>
    /// The PropertyBools that override a bit of the state (<c>WorldObject.CalculatedPhysicsState</c>, <c>WorldObject_Networking.cs:523</c> @95ef426d; each property's getter in <c>WorldObject_Properties.cs</c>
    /// reads the PropertyBool). The state's other bits (Static, Hidden and the rest) are read from the PhysicsState alone.
    /// </summary>
    public static readonly IReadOnlyList<(int Property, uint Bit)> StateBools =
    [
        (11, (uint)PhysicsState.IgnoreCollisions),
        (12, (uint)PhysicsState.ReportCollisions),
        (13, (uint)PhysicsState.Ethereal),
        (14, (uint)PhysicsState.Gravity),
        (15, (uint)PhysicsState.LightingOn),
        (16, (uint)PhysicsState.ScriptedCollision),
        (17, (uint)PhysicsState.Inelastic),
        (38, (uint)PhysicsState.Frozen),
        (41, (uint)PhysicsState.ReportCollisionsAsEnvironment),
        (42, (uint)PhysicsState.EdgeSlide),
        (71, (uint)PhysicsState.NoDraw),
    ];

    /// <summary>The PropertyBools a placed object is read with: <see cref="StateBools"/> and the door's three.</summary>
    public static IEnumerable<int> BoolsRead => StateBools.Select(b => b.Property).Append(LockedProperty).Append(DefaultOpenProperty).Append(DefaultLockedProperty);

    /// <summary>
    /// Whether ACE makes a weenie of <paramref name="weenieType"/> a creature: Cow 15, Creature 10, Vendor 12, Pet 69 and CombatPet 71 (<c>WorldObjectFactory.CreateWorldObject</c>,
    /// <c>Factories/WorldObjectFactory.cs:49-57,127-129</c> @95ef426d). Creatures stand out of the walk's world: the walk's creature rules judge them.
    /// </summary>
    public static bool IsCreature(int weenieType) => weenieType is 10 or 12 or 15 or 69 or 71;

    /// <summary>
    /// The physics state ACE sends for a placed object (<c>WorldObject.CalculatedPhysicsState</c>): <paramref name="physicsState"/> (PropertyInt 93, else <see cref="DefaultState"/>), each bit of
    /// <see cref="StateBools"/> set or cleared by its PropertyBool where the weenie has one; and a door whose DefaultOpen is set stands Ethereal (<c>Door.SetEphemeralValues</c>).
    /// </summary>
    /// <param name="physicsState">The weenie's PropertyInt PhysicsState, or null.</param>
    /// <param name="property">The weenie's PropertyBool by id, or null where it has none.</param>
    /// <param name="door">True for a Door.</param>
    public static uint StateOf(int? physicsState, Func<int, bool?> property, bool door)
    {
        ArgumentNullException.ThrowIfNull(property);
        var state = physicsState is { } s ? (uint)s : DefaultState;
        foreach (var (id, bit) in StateBools)
        {
            if (property(id) is { } on)
            {
                state = on ? state | bit : state & ~bit;
            }
        }

        if (door && property(DefaultOpenProperty) == true)
        {
            state |= (uint)PhysicsState.Ethereal;
        }

        return state;
    }

    /// <summary>
    /// Whether a placed object stands in the walk's world: not a creature (<see cref="IsCreature"/>), not a portal (a portal takes her on touch, which the walk judges by
    /// <see cref="OfflineWalkRequest.TouchAt"/> and keeps off by its keep-off rules), and solid, its state without Ethereal; a door stands either way, as a door that may shut.
    /// </summary>
    /// <param name="weenieType">The weenie's type.</param>
    /// <param name="state">Its state (<see cref="StateOf"/>).</param>
    public static bool Stands(int weenieType, uint state) =>
        !IsCreature(weenieType) && weenieType != PortalType && (weenieType == DoorType || (state & (uint)PhysicsState.Ethereal) == 0);

    /// <summary>The door ACE makes of a Door weenie (<c>Door.SetEphemeralValues</c>).</summary>
    /// <param name="property">The weenie's PropertyBool by id, or null where it has none.</param>
    /// <param name="itemUseable">Its PropertyInt ItemUseable, or null.</param>
    /// <param name="resetInterval">Its PropertyFloat ResetInterval, or null.</param>
    /// <param name="useRadius">Its PropertyFloat UseRadius, or null.</param>
    public static PlacedDoor DoorOf(Func<int, bool?> property, int? itemUseable, float? resetInterval, float? useRadius)
    {
        ArgumentNullException.ThrowIfNull(property);
        return new PlacedDoor(
            property(LockedProperty) == true || property(DefaultLockedProperty) == true,
            property(DefaultOpenProperty) == true,
            itemUseable is not { } u || (uint)u != DoorCrossings.UsableNo,
            resetInterval ?? DoorLevers.DefaultResetSeconds,
            useRadius ?? DefaultUseRadius);
    }
}
