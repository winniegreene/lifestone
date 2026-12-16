namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The next rung first (<c>--autopilot-gate-first</c>, off by default; docs/autopilot-rules.md, "The next rung first"; docs/session.md section 195.4). Two rules for every rung, read in town between stations:
/// the next rung's gate scrolls are bought and read before any ladder errand (<see cref="TripDue"/>), and a ladder errand runs only while she cannot enter the next rung (<see cref="ErrandAllowed"/>). Pure: every input is given.
/// </summary>
public static class GateFirstRule
{
    /// <summary>The rule's name in the log lines.</summary>
    public const string Token = "m6-gate-first";

    /// <summary>The option that turns the rule on.</summary>
    public const string Option = "--autopilot-gate-first";

    /// <summary>
    /// Whether the cycle's check at home makes the gate's trip before it asks a ladder errand: the option is on, she is at home, the read of the rung is held by a gate (<c>gate-held:&lt;rung&gt;</c>), the counters name a
    /// scroll of that gate that the purse pays (now, or after the sale of what she carries), and no trip was made for that gate at this level (once a gate a level, so a scroll the trip could not buy never loops).
    /// </summary>
    /// <param name="on">The option.</param>
    /// <param name="atHome">True when she stands at home.</param>
    /// <param name="reason">The rung read's reason (<c>RungOwner</c>'s named reason).</param>
    /// <param name="scrollGate">The rung whose gate the payable scroll is for, or null when the counters name none.</param>
    /// <param name="askedAtThisLevel">True when a trip was made for this gate at this level already.</param>
    /// <param name="why">The reading, in words.</param>
    public static bool TripDue(bool on, bool atHome, string? reason, string? scrollGate, bool askedAtThisLevel, out string why)
    {
        if (!on)
        {
            why = $"{Option}=off";
            return false;
        }

        if (!atHome)
        {
            why = "she is not at home";
            return false;
        }

        if (reason is null || !reason.StartsWith(HeldPrefix, StringComparison.Ordinal))
        {
            why = $"the next rung is not held by a gate ({reason ?? "the rung was not read"})";
            return false;
        }

        var held = reason[HeldPrefix.Length..];
        if (scrollGate is null)
        {
            why = $"the {held} gate is held, and no scroll of it is payable: the purse and the sale of what she carries do not pay the gate's scrolls";
            return false;
        }

        if (!string.Equals(scrollGate, held, StringComparison.Ordinal))
        {
            why = $"the {held} gate is held, and the payable scroll is the {scrollGate} gate's";
            return false;
        }

        if (askedAtThisLevel)
        {
            why = $"the {held} gate's scrolls were asked at this level already: the errand's own rule decides now";
            return false;
        }

        why = $"the {held} gate is held only by scrolls she can learn and pay for (after the sale of what she carries): they are bought and read in town before any ladder errand ({Token})";
        return true;
    }

    /// <summary>
    /// Whether a ladder errand may run now: with the option off always; with it on, only while she cannot enter the next rung (<paramref name="nextRungOpen"/> false: her level is under its band, or its gate is still held
    /// after <see cref="TripDue"/>). With the next rung open the errand is skipped and she changes rung; a skipped errand whose window is still open is asked again at a later check.
    /// </summary>
    /// <param name="on">The option.</param>
    /// <param name="nextRungOpen">True when the rung read moves her to another rung's ground.</param>
    /// <param name="why">The reading, in words.</param>
    public static bool ErrandAllowed(bool on, bool nextRungOpen, out string why)
    {
        if (!on)
        {
            why = $"{Option}=off";
            return true;
        }

        if (nextRungOpen)
        {
            why = $"the next rung is open to her, so she changes rung and no ladder errand is run before it; the errand is asked again at a later check while its window stays open ({Token})";
            return false;
        }

        why = "the next rung is shut (her level is under its band, or its gate is held): the errand runs";
        return true;
    }

    private const string HeldPrefix = "gate-held:";
}
