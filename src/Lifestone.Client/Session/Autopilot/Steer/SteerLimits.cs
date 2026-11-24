using System.Globalization;
using Lifestone.Client.Session.Autopilot.Instructions;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>
/// The steer desk's engineering limits that the owner has not set yet (docs/instructions.md section 9, M7 slice S2). Each is Lifestone's own number, not a
/// game fact, and each carries its <c>TODO(m7-&lt;name&gt;)</c>. The desk names every one of them in one warning line when it opens (<see cref="Undecided"/>), so a
/// run never uses them silently. The owner's decided values (section 14, default 6: the log flush, the digest cap and the rest) live beside the code that uses them.
/// </summary>
public static class SteerLimits
{
    /// <summary><c>TODO(m7-queue-next-cap)</c>: how many queued entries <c>status.queue.next</c> lists (the whole queue is the <c>queue</c> sheet).</summary>
    public const int QueueNext = 5;

    /// <summary><c>TODO(m7-sheet-page)</c>: the rows a <c>chat</c>, <c>actions</c> or <c>nearby</c> sheet gives when no <c>limit</c> is asked.</summary>
    public const int SheetRows = 100;

    /// <summary>
    /// <c>TODO(m7-sheet-rows-max)</c>: the most rows a <c>chat</c> or <c>actions</c> sheet gives, whatever <c>limit</c> asks (a reader pages on with <c>since</c>): a full 1,024-entry actions
    /// page measured about 3 ms to build, past section 9's 2 ms for a sheet, and 500 rows stay inside it (<c>SteerDeskTests</c>, 2026-11-22).
    /// </summary>
    public const int SheetRowsMax = 500;

    /// <summary><c>TODO(m7-nearby-cap)</c>: the most rows a <c>nearby</c> sheet gives, whatever <c>limit</c> asks.</summary>
    public const int NearbyRowsMax = 200;

    /// <summary><c>TODO(m7-nearby-s)</c>: the fewest seconds between two <c>nearby</c> sheets; one asked sooner is refused by name (<c>too-soon</c>). The first ask is never refused.</summary>
    public const double NearbyMinSeconds = 1;

    /// <summary>The one warning line the desk writes when it opens: every limit above, <see cref="InstructionLimits.LeaseProgressStep"/> and <see cref="InstructionLimits.PolicyCap"/>, by its TODO name and value.</summary>
    public static string Undecided() => string.Create(
        CultureInfo.InvariantCulture,
        $"autopilot steer: limits the owner has not set yet: TODO(m7-queue-next-cap) queue.next={QueueNext}; TODO(m7-sheet-page) rows={SheetRows}; TODO(m7-sheet-rows-max) chat and actions rows at most {SheetRowsMax}; TODO(m7-nearby-cap) nearby rows at most {NearbyRowsMax}; TODO(m7-nearby-s) one nearby sheet every {NearbyMinSeconds:0.##} s; TODO(m7-lease-progress-s) a hunt's progress saved every {InstructionLimits.LeaseProgressStep.TotalSeconds:0.##} s of fight; TODO(m7-policy-cap) at most {InstructionLimits.PolicyCap} pins and {InstructionLimits.PolicyCap} keeps");
}
