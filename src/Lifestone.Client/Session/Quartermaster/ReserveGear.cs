using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>One eligibility rule for Koji and the villa, applied after the gear keep has chosen what to retain.</summary>
internal sealed class ReserveGear
{
    private static readonly ConditionalWeakTable<GameState, ReserveGear> Sessions = new();
    internal static ReserveGear For(GameState state) => Sessions.GetOrCreateValue(state);
    internal bool TravelLight { get; set; } = true;

    internal static bool MayStore(GameState state, WorldObject item, GearKeepPiece? piece, bool great)
    {
        if (piece is not { Held: true, NeverLetGo: false } || state.Self.Inventory.TryGetEquipped(item.Guid, out _) ||
            item.WielderId is > 0 || QuestUseHolds.For(state).Materials.QuestOf(item.Weenie.WeenieClassId) != null ||
            Quests.MageMilestones.Reserves.Contains(item.Weenie.WeenieClassId) || (state.Policy.WarLadder && GrowingEquipment.KeepsCloak(state, item)) ||
            !state.Appraisals.TryGet(item.Guid, out var a) || !a.Success || GearScore.Attuned(a) || GearScore.Bonded(a) ||
            VendorStock.Retained(item, a)) return false;
        if (great) return true;
        return For(state).TravelLight && piece.Reason != GearKeepReason.Worn &&
            (item.ItemType & 0x6) != 0 && item.Weenie.Burden is > 0;
    }
}
