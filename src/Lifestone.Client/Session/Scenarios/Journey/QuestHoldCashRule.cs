using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>What keeps her in the quest's dungeon.</summary>
public enum QuestHoldReason
{
    /// <summary>Nothing: the hand-in reaches the level and the cash condition is met, off, unread or ended.</summary>
    None = 0,

    /// <summary>The hand-in would leave her short of the ladder's level (<see cref="QuestHoldRead"/>).</summary>
    Experience = 1,

    /// <summary>The level is met, and her coin with the loot's payout does not pay the next rung's way in (<see cref="GateCashRead"/>).</summary>
    Cash = 2,
}

/// <summary>
/// The quest hold's second condition (her settings file's <c>[QuestCash]</c>; docs/session.md section 80, "A hunt in the quest's dungeon"): besides the experience, the hold lasts until her coin and the payout of the loot she carries pay the
/// next rung's way in. It ends by name when her pack reaches the trip's burden line. One rule for every quest with a hold. Pure.
/// </summary>
public static class QuestHoldCashRule
{
    /// <summary>
    /// The share of her capacity the quest's loot may fill while the coin still falls short (the owner, 2026-12-11: she goes over her burden for the coin she needs; no recall or trip is called by it). ACE slows her past 100% by
    /// 2 minus the load (EncumbranceSystem.GetBurdenMod, Physics/Common/EncumbranceSystem.cs): 150% runs at half speed, 200% stops her.
    /// </summary>
    public const int CashLoadPercent = 150;

    // The same observation drives the hold, optional targets, detours and the loot plan.
    internal readonly record struct Status(QuestHoldRead Experience, GateCashRead? Cash, bool PackFull)
    {
        internal bool NeedsCash => !PackFull && Cash is { Holds: true };
        internal QuestHoldReason Reason => Experience.Holds ? QuestHoldReason.Experience
            : NeedsCash ? QuestHoldReason.Cash : QuestHoldReason.None;
        internal bool Enough => Reason == QuestHoldReason.None;
        internal int LootLoadPercent => NeedsCash ? CashLoadPercent : 100;
    }

    /// <summary>What holds her now: the experience first, else the cash while the quest has a cash line, the read is there and the pack is not full.</summary>
    /// <param name="on">True when the settings file has a cash line for the quest.</param>
    /// <param name="experience">The experience read.</param>
    /// <param name="cash">The cash read, or null when none could be made.</param>
    /// <param name="packFull">True when her load is at <see cref="CashLoadPercent"/> of her capacity.</param>
    public static QuestHoldReason Reason(bool on, QuestHoldRead experience, GateCashRead? cash, bool packFull) =>
        new Status(experience, on ? cash : null, packFull).Reason;
}
