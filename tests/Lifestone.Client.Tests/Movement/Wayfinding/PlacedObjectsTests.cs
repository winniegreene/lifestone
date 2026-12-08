using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using PhysicsState = Lifestone.Data.Physics.PhysicsState;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The rules of the server's placed objects in an offline walk's world (<see cref="PlacedObjects"/>: the state ACE sends, what stands, the door ACE makes) and the doorway of a door that stands in none
/// (<see cref="DoorCrossings.Map(IReadOnlyList{NavDoor}, RoomGraph?, NavMap?, bool)"/>). No dats, no database: the weenies' rows are written out.
/// </summary>
public sealed class PlacedObjectsTests
{
    private const uint ReportCollisions = (uint)PhysicsState.ReportCollisions, Ethereal = (uint)PhysicsState.Ethereal, IgnoreCollisions = (uint)PhysicsState.IgnoreCollisions, Gravity = (uint)PhysicsState.Gravity;

    /// <summary>
    /// The state: the PropertyInt, else ACE's default; a PropertyBool sets or clears its bit; a door open by default stands Ethereal. The rows are the world's: the pedestal (wcid 16919: int 24, Ethereal 0,
    /// ReportCollisions 1), a chest (wcid 143: int 1048 = 0x418, Ethereal 0), a generator (wcid 7923: int 1044 = 0x414, no bool).
    /// </summary>
    [Theory]
    [InlineData(24, "12=1,13=0", true, ReportCollisions | IgnoreCollisions)]
    [InlineData(1048, "13=0", false, ReportCollisions | IgnoreCollisions | Gravity)]
    [InlineData(1044, "", false, Ethereal | IgnoreCollisions | Gravity)]
    [InlineData(1044, "13=0", false, IgnoreCollisions | Gravity)]
    [InlineData(null, "", false, (uint)PhysicsState.DefaultForNewObject)]
    [InlineData(8, "34=1", true, ReportCollisions | Ethereal)]
    [InlineData(8, "34=1", false, ReportCollisions)]
    [InlineData(8, "11=1,71=1", false, ReportCollisions | IgnoreCollisions | (uint)PhysicsState.NoDraw)]
    public void The_state_is_the_property_int_with_each_bool_over_its_bit(int? physicsState, string bools, bool door, uint expected) =>
        Assert.Equal(expected, PlacedObjects.StateOf(physicsState, Bools(bools), door));

    /// <summary>What stands: no creature (Creature 10, Vendor 12, Cow 15, Pet 69, CombatPet 71) and no portal (7); any other solid object; a door either way.</summary>
    [Theory]
    [InlineData(10, ReportCollisions, false)]
    [InlineData(12, ReportCollisions, false)]
    [InlineData(15, ReportCollisions, false)]
    [InlineData(69, ReportCollisions, false)]
    [InlineData(71, ReportCollisions, false)]
    [InlineData(7, ReportCollisions, false)]
    [InlineData(20, ReportCollisions | IgnoreCollisions | Gravity, true)]
    [InlineData(1, Ethereal | IgnoreCollisions | Gravity, false)]
    [InlineData(19, ReportCollisions, true)]
    [InlineData(19, ReportCollisions | Ethereal, true)]
    public void A_solid_object_stands_and_a_creature_a_portal_or_an_ethereal_one_does_not(int weenieType, uint state, bool stands) =>
        Assert.Equal(stands, PlacedObjects.Stands(weenieType, state));

    /// <summary>The door: locked by Locked or DefaultLocked, open by DefaultOpen, usable unless ItemUseable is No (1); ResetInterval else 30 s; UseRadius else 0.6 m.</summary>
    [Theory]
    [InlineData("", null, null, null, false, false, true, 30f, 0.6f)]
    [InlineData("", 32, 60f, 2f, false, false, true, 60f, 2f)]
    [InlineData("3=1", 32, null, null, true, false, true, 30f, 0.6f)]
    [InlineData("35=1", 32, null, null, true, false, true, 30f, 0.6f)]
    [InlineData("34=1,3=0", 32, null, null, false, true, true, 30f, 0.6f)]
    [InlineData("", 1, 300f, 2f, false, false, false, 300f, 2f)]
    public void A_door_is_what_ace_makes_of_its_weenie(string bools, int? usable, float? reset, float? radius, bool locked, bool open, bool canUse, float resetSeconds, float useRadius) =>
        Assert.Equal(new PlacedDoor(locked, open, canUse, resetSeconds, useRadius), PlacedObjects.DoorOf(Bools(bools), usable, reset, radius));

    /// <summary>
    /// A door outdoors with no doorway within its extent is its own doorway when she can Use it, with or without the lever rule; one she cannot Use is only with the lever rule; one in a room never.
    /// The rows are the two Pedestal Weak Spots (landblock_instance): Stonehold's 0x764D5029 at (83.3536, 78.9561, 78), turned w -0.046671, z -0.99891, and Kara's 0x7BA17021 at (66.4293, 70.4997, 132),
    /// turned w -0.999988, z 0.00491. The way through is the frame's +Y, the same way as the outward of the doorway lane 1.40 m behind each (the dats' tile): (-0.09, -1.00) out of 0x64D50131 and
    /// (0.01, 1.00) out of 0xBA170143.
    /// </summary>
    [Theory]
    [InlineData(0x764D5029u, 0x64D5001Cu, false, false, true)]
    [InlineData(0x764D5029u, 0x64D5001Cu, false, true, true)]
    [InlineData(0x764D5029u, 0x64D5001Cu, true, false, false)]
    [InlineData(0x764D5029u, 0x64D5001Cu, true, true, true)]
    [InlineData(0x764D5029u, 0x64D50131u, false, true, false)]
    [InlineData(0x7BA17021u, 0xBA170013u, false, false, true)]
    [InlineData(0x7BA17021u, 0xBA170013u, true, false, false)]
    [InlineData(0x7BA17021u, 0xBA170143u, false, false, false)]
    public void A_door_in_no_doorway_is_its_own_doorway_outdoors_when_she_can_use_it(uint guid, uint cell, bool unusable, bool gates, bool crossing)
    {
        var (origin, turn, outward) = guid == 0x764D5029u
            ? (new Vector3(83.3536f, 78.9561f, 78f), new Quaternion(0f, 0f, -0.99891f, -0.046671f), new Vector2(-0.0932f, -0.9956f))
            : (new Vector3(66.4293f, 70.4997f, 132f), new Quaternion(0f, 0f, 0.00491f, -0.999988f), new Vector2(0.0098f, 1f));
        var at = new CellFrame(cell, new AcFrame(origin, Quaternion.Normalize(turn)));
        var found = DoorCrossings.Map([new NavDoor(guid, at, 1.149f, Open: false, Locked: null, Unusable: unusable)], rooms: null, map: null, gates);
        Assert.Equal(crossing, found.Count == 1);
        if (crossing)
        {
            Assert.Equal(at.Origin, found[0].Sill);
            Assert.Equal(outward.X, found[0].Outward.X, 3);
            Assert.Equal(outward.Y, found[0].Outward.Y, 3);
        }
    }

    private static Func<int, bool?> Bools(string text)
    {
        var map = text.Length == 0 ? [] : text.Split(',').Select(p => p.Split('=')).ToDictionary(p => int.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), p => p[1] == "1");
        return id => map.TryGetValue(id, out var v) ? v : null;
    }
}
