using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Fighter;

/// <summary>
/// The pieces a swap took out of a character's hands, one list for a session: the swap that puts them back may be another one than took them off. A piece is aside while it lies in a pack and its hand holds nothing or a caster,
/// so a swap that was cut stays open, and it closes by itself when the hand is filled again, by whatever fills it.
/// </summary>
internal sealed class HandsAside
{
    private const EquipMask MainHand = (EquipMask)RoleHands.MainHand;

    private static readonly ConditionalWeakTable<GameState, HandsAside> BySession = [];

    private readonly List<(uint Guid, EquipMask Location)> _pieces = [];

    /// <summary>The list of the session's character.</summary>
    public static HandsAside Of(GameState state) => BySession.GetOrCreateValue(state);

    /// <summary>True when a swap is open: a piece it took off has not come back.</summary>
    public static bool Open(GameState state)
    {
        if (!BySession.TryGetValue(state, out var aside))
        {
            return false;
        }

        foreach (var (guid, location) in aside._pieces)
        {
            if (aside.IsAside(state, guid, location))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when <paramref name="guid"/> is a piece of the hands that a swap put away and that has not come back.</summary>
    public static bool Holds(GameState state, uint guid)
    {
        if (!BySession.TryGetValue(state, out var aside))
        {
            return false;
        }

        foreach (var (piece, location) in aside._pieces)
        {
            if (piece == guid)
            {
                return aside.IsAside(state, piece, location);
            }
        }

        return false;
    }

    /// <summary>The pieces as they were noted, the main hand's before the off hand's and the ammunition last.</summary>
    public IReadOnlyList<(uint Guid, EquipMask Location)> Pieces => _pieces;

    /// <summary>Notes what the hands hold now but for a caster. A hand that is empty keeps the piece an earlier swap left aside.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="hands">The hands, which know their caster.</param>
    public void Note(GameState state, SwapHands hands)
    {
        _pieces.RemoveAll(p => !IsAside(state, p.Guid, p.Location));
        foreach (var worn in state.Self.Inventory.Equipped)
        {
            var location = (EquipMask)worn.Location & (MainHand | EquipMask.Shield | EquipMask.MissileAmmo);
            if (location == EquipMask.None || (state.Objects.TryGet(worn.Guid, out var o) && hands.IsCaster(o)))
            {
                continue;
            }

            _pieces.RemoveAll(p => SameHand(p.Location, location));
            _pieces.Add((worn.Guid, location));
        }

        _pieces.Sort(static (a, b) => Order(a.Location).CompareTo(Order(b.Location)));
    }

    /// <summary>Forgets every piece: what the hands hold now is what they are to hold.</summary>
    public void Clear() => _pieces.Clear();

    /// <summary>True when both slots are the same hand's: one item at a time holds the main hand, whatever its slot (ACE Creature_Equipment.cs 166 <c>GetEquippedMainHand</c> @95ef426d).</summary>
    public static bool SameHand(EquipMask a, EquipMask b) => (a & b) != 0 || ((a & MainHand) != 0 && (b & MainHand) != 0);

    private static int Order(EquipMask location) => (location & MainHand) != 0 ? 0 : (location & EquipMask.Shield) != 0 ? 1 : 2;

    private bool IsAside(GameState state, uint guid, EquipMask location)
    {
        var inventory = state.Self.Inventory;
        if (!inventory.Contains(guid) || inventory.Find(guid).Kind == InventoryPlaceKind.Equipped)
        {
            return false;
        }

        foreach (var worn in inventory.Equipped)
        {
            if (SameHand((EquipMask)worn.Location, location) && !(state.Objects.TryGet(worn.Guid, out var o) && (o.ItemType & SelfEquipJudge.CasterType) != 0))
            {
                return false;
            }
        }

        return true;
    }
}
