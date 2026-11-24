using System.Globalization;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// M7 S5 (decision E13, owner decision 2 of the design): the gate an order's step ground must pass, read from the ladder: the kill task's gate of the ground (<see cref="RungOwner.KillTaskGate"/>), else the trial gate of the rung whose
/// band holds the ground's least level, else none with the reason. The quest order's refusal reads it live at the home take; an ordered hunt reads it at its take and at each way out as a warning, never a refusal (<see cref="RungOwner.OrderedHuntRefusal"/>). Pure: every answer comes from the ladder file and the ground's profile (its entry
/// portal's <see cref="GroundEntry.MinLevel"/>, the world database's PropertyInt 86 as the profile records it), never from a number typed here.
/// </summary>
public static class OrderGate
{
    /// <summary>The gate <paramref name="ground"/> must pass, or null with the reason in <paramref name="none"/>.</summary>
    /// <param name="ladder">The ladder.</param>
    /// <param name="ground">The ground's key.</param>
    /// <param name="none">Why no gate holds the ground, or null when one does.</param>
    public static RungGate? Of(Ladder ladder, string ground, out string? none)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(ground);
        if (RungOwner.KillTaskGate(ladder, ground) is { } named)
        {
            none = null;
            return named; // a rung names the ground (its own or an alternate): that rung's gate, or the last before it
        }

        var namer = ladder.Rungs.FirstOrDefault(r => string.Equals(r.GroundKey, ground, StringComparison.Ordinal) || r.Alternates.Any(a => string.Equals(a.GroundKey, ground, StringComparison.Ordinal)));
        var first = namer is null ? $"no rung of the ladder {ladder.Key} names {ground}" : $"the rung {namer.Key} names {ground} and no gate stands at or before it";
        if (GroundCatalog.TryGet(ground) is not { } profile)
        {
            none = $"{first}, and {ground} has no ground profile, so its least level cannot be read";
            return null;
        }

        if (profile.Entry is not { } entry)
        {
            none = $"{first}, and {ground}'s profile has no entry portal, so its least level cannot be read";
            return null;
        }

        if (entry.MinLevel is not { } min)
        {
            none = string.Create(CultureInfo.InvariantCulture, $"{first}, and the entry portal {entry.Wcid} of {ground} names no least level (its profile's min_level is null)");
            return null;
        }

        if (ladder.Rungs.FirstOrDefault(r => r.Band.Holds(min)) is not { } rung)
        {
            none = string.Create(CultureInfo.InvariantCulture, $"{first}, and no rung's band holds the least level {min} of {ground}'s entry portal {entry.Wcid}");
            return null;
        }

        if (RungOwner.TrialGate(ladder, rung) is { } gate)
        {
            none = null;
            return gate; // owner decision 2: the trial gate of the rung whose band holds the entry's least level
        }

        none = string.Create(CultureInfo.InvariantCulture, $"{first}, and the rung {rung.Key} (band {rung.Band.From} to {rung.Band.To}) holds the least level {min} of {ground}'s entry portal {entry.Wcid}, but no gate stands at or before it");
        return null;
    }
}
