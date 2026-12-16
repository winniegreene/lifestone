namespace Lifestone.Client.Session.Autopilot;

/// <summary>What the rule tells the autopilot to do next about her body.</summary>
public enum BodyMove : byte
{
    /// <summary>The recovery is closed; nothing is owed.</summary>
    Done,

    /// <summary>Go for the owed body now.</summary>
    TryNow,

    /// <summary>Work the vitae off, then try again.</summary>
    Burn,

    /// <summary>The body cannot be got back; the run ends.</summary>
    Stop,
}

/// <summary>What happens in a recovery that the rule is asked about.</summary>
public enum BodyEvent : byte
{
    /// <summary>She died.</summary>
    Death,

    /// <summary>A try at the owed body ended.</summary>
    TryEnded,

    /// <summary>The burn is over: the vitae is gone, or the rot is near.</summary>
    BurnOver,
}

/// <summary>How a try at the body ended, in the death station's own words.</summary>
public enum BodyTryEnd : byte
{
    /// <summary>Not a try ending (a death or a burn's end).</summary>
    None,

    /// <summary>The body was opened and its items taken (<c>corpse_recovered=yes</c> or <c>partial</c>).</summary>
    Recovered,

    /// <summary>Nothing was owed (<c>none-needed</c>).</summary>
    NothingOwed,

    /// <summary>The body holds only coin, which the coin rule does not fetch.</summary>
    CoinOnly,

    /// <summary>The trip was given up with a named <c>trip_abort</c>; the body is still there.</summary>
    Aborted,

    /// <summary>The body was not at its place.</summary>
    NotFound,

    /// <summary>The session clock calls it rotted; ACE may still hold it.</summary>
    Rotted,

    /// <summary>The station's recoveries were spent (<c>corpse_lost</c>).</summary>
    CorpseLost,
}

/// <summary>One question to <see cref="BodyRecovery.Next"/>.</summary>
/// <param name="Event">What happened.</param>
/// <param name="End">How the try ended, for <see cref="BodyEvent.TryEnded"/>.</param>
/// <param name="Open">True when a recovery is open (a body is owed).</param>
/// <param name="TryRunning">True when a try is running, for <see cref="BodyEvent.Death"/>: the death ends that try.</param>
/// <param name="Tries">Tries that have ended without the owed body: 0 to 2.</param>
/// <param name="Queued">Newer bodies that owe items and wait behind the owed one.</param>
/// <param name="BurnHeld">True when a rung below exists to hunt while the vitae wears off; false on the first rung, where she hunts where the ladder puts her.</param>
public readonly record struct BodyAsk(BodyEvent Event, BodyTryEnd End, bool Open, bool TryRunning, int Tries, int Queued, bool BurnHeld);

/// <summary>The rule's answer: the move and the record that goes with it.</summary>
/// <param name="Move">What to do.</param>
/// <param name="Tries">Failed tries on the owed body after this answer.</param>
/// <param name="Queued">Bodies waiting behind the owed one after this answer.</param>
/// <param name="Hold">For <see cref="BodyMove.Burn"/>: true when the rung below is held while the vitae wears off.</param>
public readonly record struct BodyAnswer(BodyMove Move, int Tries, int Queued, bool Hold);

/// <summary>
/// The owner's rule for her body after a death (docs/milestones/m6-finalization.md row F-0183): go for it first; if the try fails, work the vitae off and try once more; stop only when two tries
/// have not got it back, never for a count of deaths. The older body is owed first because it rots first; a newer one queues behind it, and a body left behind counts as lost. Pure: the autopilot keeps the record.
/// </summary>
public static class BodyRecovery
{
    /// <summary>Tries at one body: at once, then after the vitae.</summary>
    public const int MaxTries = 2;

    /// <summary>What to do next about the owed body.</summary>
    public static BodyAnswer Next(in BodyAsk a)
    {
        switch (a.Event)
        {
            case BodyEvent.Death when !a.Open:
                return new(BodyMove.TryNow, 0, 0, false);
            case BodyEvent.Death when a.TryRunning:
                return Failed(a.Tries, a.Queued + 1, a.BurnHeld);
            case BodyEvent.Death:
                return new(BodyMove.Burn, a.Tries, a.Queued + 1, a.BurnHeld);
            case BodyEvent.BurnOver:
                return new(BodyMove.TryNow, a.Tries, a.Queued, false);
            default:
                break;
        }

        if (a.End is BodyTryEnd.Recovered or BodyTryEnd.NothingOwed or BodyTryEnd.CoinOnly)
        {
            return a.Queued > 0 ? new(BodyMove.TryNow, 0, a.Queued - 1, false) : new(BodyMove.Done, 0, 0, false);
        }

        return Failed(a.Tries, a.Queued, a.BurnHeld);
    }

    /// <summary>
    /// The line for one answer of the rule, with its inputs. A value not read at that point is <c>unknown</c>.
    /// </summary>
    /// <param name="would">The rule's move.</param>
    /// <param name="today">What the code does: fetch, deferred, restart, corpse-lost, counted or forget.</param>
    /// <param name="recovery">The recovery's number in this run.</param>
    /// <param name="guid">The owed body's guid, or 0.</param>
    /// <param name="tries">Tries that have ended without the body, after this answer.</param>
    /// <param name="deaths">Deaths counted at this point.</param>
    /// <param name="owed">What the body holds for her: items, coin or none.</param>
    /// <param name="vitaeMultiplierPercent">Her vitae multiplier in percent, or null when not read.</param>
    /// <param name="rotLeftSeconds">The seconds before ACE rots the body on the session clock, or null when not read.</param>
    /// <param name="why">The try's own words (corpse_recovered and trip_abort).</param>
    public static string ReportLine(BodyMove would, string today, int recovery, uint guid, int tries, int deaths, string owed, long? vitaeMultiplierPercent, double? rotLeftSeconds, string why)
    {
        var name = would switch { BodyMove.TryNow => "try-now", BodyMove.Burn => "burn", BodyMove.Stop => "stop", _ => "done" };
        var vitae = vitaeMultiplierPercent is { } v ? v.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%" : "unknown";
        var rot = rotLeftSeconds is { } r ? r.ToString("0", System.Globalization.CultureInfo.InvariantCulture) : "unknown";
        var tryNumber = Math.Min(MaxTries, tries + 1);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"death recovery: on: move={name} today={today} recovery={recovery} body=0x{guid:X8} try={tryNumber}/{MaxTries} deaths={deaths} owed={owed} vitae={vitae} rot_left_s={rot} why={why}");
    }

    private static BodyAnswer Failed(int tries, int queued, bool held) =>
        tries + 1 >= MaxTries ? new(BodyMove.Stop, tries + 1, queued, false) : new(BodyMove.Burn, tries + 1, queued, held);
}
