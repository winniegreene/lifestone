using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// A gate's missing scrolls are bought at the first town stop that pays for them, and the rung is decided at home before the way back
/// (<c>--autopilot-gate-scrolls-first</c>, on by default; docs/session.md sections 149 and 194, <c>m6-gate-scrolls-first</c>). Pure: every input is given.
/// The counters name a gate's scroll due only when the whole purse pays it (<see cref="LogisticsCounters.LearnDue"/>), so "due" here means "payable now".
/// </summary>
public static class GateScrollRule
{
    /// <summary>The rule's name in the log lines.</summary>
    public const string Token = "m6-gate-scrolls-first";

    /// <summary>The option that turns the rule off.</summary>
    public const string Option = "--autopilot-gate-scrolls-first";

    /// <summary>The rung a trip's gate scroll is for, or null: the verdict's own learn when it is one, else the counters' learn due behind another trip.</summary>
    /// <param name="verdict">The trigger's verdict.</param>
    /// <param name="learnDue">The counters' learn due (<see cref="LogisticsCounters.LearnDue"/>), read when the verdict is a trip for another cause; null when none.</param>
    public static string? GateOf(LogisticsVerdict verdict, LearnNeed? learnDue) =>
        !verdict.IsTrip ? null : verdict.Cause == LogisticsCause.Learn ? verdict.Learn?.Gate : learnDue?.Gate;

    /// <summary>
    /// True when a trip the minimum stint or the buff bot's hour would hold goes now: the option is on and a gate's scroll is due. The trip loop's hold and the fight's lull still hold it.
    /// </summary>
    /// <param name="on">The option.</param>
    /// <param name="gate">The rung whose gate wants the scroll (<see cref="GateOf"/>), or null.</param>
    /// <param name="why">The reading, in words.</param>
    public static bool Unholds(bool on, string? gate, out string why)
    {
        if (gate is null)
        {
            why = "no gate's scroll is due";
            return false;
        }

        if (!on)
        {
            why = $"the {gate} gate's scroll is due, and {Option}=off: the trip's holds stand";
            return false;
        }

        why = $"the {gate} gate's scroll is due and the purse pays it: a gate's scroll is bought at the first town stop, ahead of the minimum stint and the buff bot's hour ({Token})";
        return true;
    }

    /// <summary>
    /// Whether the way out from home asks the counters for a trip (<c>m6-trip-before-way-out</c>): when a fight began since the last trip ended; when the start-up audit held a stock line for the purse and no trip
    /// has ended since (a sale at home may have made the coin); or, with the option on, when a gate's scroll is due and no trip was made from the way out for that gate at this level (once, so a scroll the trip
    /// could not buy never loops).
    /// </summary>
    /// <param name="on">The option.</param>
    /// <param name="gate">The rung whose gate wants the scroll, or null.</param>
    /// <param name="fightSinceTrip">True when a fight began since the last trip ended.</param>
    /// <param name="heldForCoin">True when the start-up audit held a stock line for the purse and no trip has ended since.</param>
    /// <param name="askedAtThisLevel">True when the way out already made a trip for this gate at this level.</param>
    /// <param name="why">The reading, in words.</param>
    public static bool AtWayOut(bool on, string? gate, bool fightSinceTrip, bool heldForCoin, bool askedAtThisLevel, out string why)
    {
        if (fightSinceTrip)
        {
            why = "a fight began since the last trip ended (m6-trip-before-way-out)";
            return true;
        }

        if (heldForCoin)
        {
            why = "the start-up audit held a line for the purse, and no trip has ended since (m6-trip-before-way-out)";
            return true;
        }

        if (gate is null || !on)
        {
            why = gate is null ? "no fight since the last trip, no line held for the purse, and no gate's scroll is due" : $"no fight since the last trip; the {gate} gate's scroll is due, and {Option}=off";
            return false;
        }

        if (askedAtThisLevel)
        {
            why = $"the {gate} gate's scroll is due, and the way out made its trip at this level already: she leaves, and the field's trigger asks again ({Token})";
            return false;
        }

        why = $"the {gate} gate's scroll is due and the purse pays it: it is bought before the way out, not on a later trip ({Token})";
        return true;
    }

    /// <summary>
    /// Whether the trip at home reads the rung again after the buff bot's stop and her pass, before the way back: the option is on and the first read was held by a gate (<c>gate-held:&lt;rung&gt;</c>), so the
    /// lines the pass cast and the scrolls the visit read may open it. A read held by the band or by vitae is not read again: nothing at home changes it.
    /// </summary>
    /// <param name="on">The option.</param>
    /// <param name="firstReason">The first read's reason (<c>RungOwner</c>'s named reason), or null when it moved her or was not read.</param>
    /// <param name="why">The reading, in words.</param>
    public static bool ReadAgainAfterPass(bool on, string? firstReason, out string why)
    {
        if (firstReason is null || !firstReason.StartsWith("gate-held:", StringComparison.Ordinal))
        {
            why = firstReason is null ? "the first read moved her or was not made" : $"the first read was {firstReason}, which nothing at home changes";
            return false;
        }

        if (!on)
        {
            why = $"the first read was {firstReason}, and {Option}=off";
            return false;
        }

        why = $"the first read was {firstReason}, before the bot's stop and her pass: the gate is read again on what the pass cast, before any way back ({Token})";
        return true;
    }

    /// <summary>
    /// Whether her own pass runs at the trip's home before the read again (<see cref="ReadAgainAfterPass"/>): the read again is due and a pass begun now would cast a line (<paramref name="casts"/> over 0, or -1 in
    /// doubt: the pass reads its own lines). A pass already run in the trip (beside the bot's round, or after a failed stop) leaves nothing to cast, so none runs twice.
    /// </summary>
    /// <param name="on">The option.</param>
    /// <param name="firstReason">The first read's reason, or null.</param>
    /// <param name="casts">The lines a home pass begun now would cast (<c>BuffCycle.PassCastsNow</c>), -1 in doubt.</param>
    /// <param name="why">The reading, in words.</param>
    public static bool PassBeforeReadAgain(bool on, string? firstReason, int casts, out string why)
    {
        if (!ReadAgainAfterPass(on, firstReason, out var again))
        {
            why = $"no read again ({again}), so no pass for it ({Token})";
            return false;
        }

        if (casts == 0)
        {
            why = $"the first read was {firstReason}, and a pass begun now would cast nothing (a pass ran in the trip, or every line stands): the read again reads the lines as they stand ({Token})";
            return false;
        }

        why = casts < 0
            ? $"the first read was {firstReason}, and the lines a pass would cast cannot be read: her pass runs here and reads them itself, then the rung is read again ({Token})"
            : $"the first read was {firstReason}, and no pass ran in the trip ({casts} line(s) to cast): her pass runs here, then the rung is read again on what it cast ({Token})";
        return true;
    }
}
