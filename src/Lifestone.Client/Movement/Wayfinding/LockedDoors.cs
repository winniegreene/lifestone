using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>A key and the weenie class it is known by.</summary>
/// <param name="Wcid">The key's weenie class.</param>
/// <param name="Name">Its name, for the logs.</param>
public sealed record DoorKey(uint Wcid, string Name);

/// <summary>
/// A door ACE places locked, as a quest file names it (its <c>locked_doors</c>, docs/session.md section 58): where it stands and the key that fits its lock. A walk opens it with the key when she holds it, and goes round it
/// when she does not (<see cref="LockedDoors"/>).
/// </summary>
/// <param name="Guid">The door's id.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Name">Its name, for the logs.</param>
/// <param name="At">Where it stands and which way its front looks.</param>
/// <param name="Key">The key that fits its lock, or null when the quest gives none.</param>
public sealed record LockedDoor(uint Guid, uint Wcid, string Name, CellFrame At, DoorKey? Key);

/// <summary>The doorways of a landblock's rooms that locked doors shut to a walk.</summary>
public static class LockedDoors
{
    /// <summary>
    /// The passages the shut and locked <paramref name="doors"/> bar in <paramref name="rooms"/>, each from the room on the door's front into the room behind it. The way out from behind stays open: ACE opens a locked door
    /// for a user behind it (<see cref="DoorCrossings.Behind"/>). A door in no doorway of the rooms bars nothing.
    /// </summary>
    /// <param name="rooms">The landblock's rooms.</param>
    /// <param name="doors">The doors she can open with nothing she holds.</param>
    public static IReadOnlyList<(uint From, uint To)> Shut(RoomGraph rooms, IReadOnlyList<NavDoor> doors)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        ArgumentNullException.ThrowIfNull(doors);
        var shut = new List<(uint From, uint To)>();
        foreach (var crossing in DoorCrossings.RoomPortals(doors, rooms))
        {
            if (DoorCrossings.RoomBeyond(rooms, crossing) is not { } beyond)
            {
                continue;
            }

            var sill = crossing.SillPoint.Global;
            if (!DoorCrossings.Behind(crossing.Door.At, sill - crossing.Outward))
            {
                shut.Add((crossing.CellId, beyond));
            }

            if (!DoorCrossings.Behind(crossing.Door.At, sill + crossing.Outward))
            {
                shut.Add((beyond, crossing.CellId));
            }
        }

        return shut;
    }
}
