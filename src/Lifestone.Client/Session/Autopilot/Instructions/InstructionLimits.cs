namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>
/// The queue's engineering limits (docs/instructions.md section 9). Each is the owner's decided default (section 14, default 6), Lifestone's own number and not a game fact; each
/// carries its <c>TODO(m7-&lt;name&gt;)</c> so a later tuning finds it. One place, read by the runner, the instruction parser and the MCP.
/// </summary>
public static class InstructionLimits
{
    /// <summary><c>TODO(m7-queue-cap)</c>: the most entries the queue holds; a submission that would pass it is refused <c>queue-full</c>, a whole group or nothing.</summary>
    public const int QueueCap = 32;

    /// <summary><c>TODO(m7-policy-cap)</c>: the most pins, and the most keeps, the policy holds (<see cref="OrderPolicy"/>); a pin or keep past it is refused <c>policy-full</c>, and the order book bounds each list by it.</summary>
    public const int PolicyCap = 32;

    /// <summary>
    /// <c>TODO(m7-item-life)</c>: the life of every entry that joins the queue when its writer names none (M7 slice S4: an instruction item's, an old desk kind's and the chat's alike): an entry still queued or held past it ends
    /// <c>expired</c>. An envelope's take-by bounds only its time in the inbox.
    /// </summary>
    public static readonly TimeSpan DefaultItemLife = TimeSpan.FromHours(6);

    /// <summary><c>TODO(m7-item-life)</c>: the longest life an item may ask for (<c>life_s</c>).</summary>
    public static readonly TimeSpan MaxItemLife = TimeSpan.FromDays(7);

    /// <summary><c>TODO(m7-history)</c>: the ended entries the queue remembers, newest kept.</summary>
    public const int HistoryCap = 64;

    /// <summary><c>TODO(m7-book-coalesce-ms)</c>: the shortest gap between two writes of the order book (owner decision 6: 1 s).</summary>
    public static readonly TimeSpan BookCoalesce = TimeSpan.FromSeconds(1);

    /// <summary><c>TODO(m7-cut-retries)</c>: how often a goal item cut while taken is taken again (the one named recovery, docs/instructions.md section 4).</summary>
    public const int CutRetries = 1;

    /// <summary>
    /// <c>TODO(m7-lease-progress-s)</c>: the fight time on a hunt's ground between two saves of its progress (<see cref="OrderLeases"/>); a kill, a warning or an end asked saves at once. It bounds the fight time a crash can lose. It is also the
    /// least fight time between two progress lines in chat: a kill alone is saved silently.
    /// </summary>
    public static readonly TimeSpan LeaseProgressStep = TimeSpan.FromSeconds(60);

    /// <summary><c>TODO(m7-desk-reopen-s)</c>: how long after a desk fault the desk opens again (owner decision 6: 30 s).</summary>
    public static readonly TimeSpan DeskReopenDelay = TimeSpan.FromSeconds(30);

    /// <summary><c>TODO(m7-desk-reopens)</c>: the reopens a process gets after a desk fault (owner decision 8: once); the next fault closes the desk for the process.</summary>
    public const int DeskReopens = 1;
}
