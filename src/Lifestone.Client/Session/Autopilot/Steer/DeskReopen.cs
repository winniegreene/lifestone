using Lifestone.Client.Session.Autopilot.Instructions;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>
/// The desk's reopen after a fault (M7 slice S4, docs/instructions.md section 4's desk-fault row, owner decision 8; the checklist's B28 and E17): a desk closed by a fault is due to open again once
/// <see cref="DelaySeconds"/> have passed since the fault, and the process gets <see cref="Reopens"/> of them; the fault after them closes the desk for good. Pure: the host gives it the session's clock
/// (<c>session.Clock.Now</c>), and a clock that steps back (a fresh session restarts it) makes a waiting reopen due at once rather than stretching the wait.
/// </summary>
/// <remarks>M7 slice S4 (the review, host-threads#6): a fault whose spool thread did not stop within the host's bound also closes the desk for good, whatever reopens are left: two spool threads must never work one inbox.</remarks>
public sealed class DeskReopen
{
    private double? _faultedAt;
    private bool _threadLeft;

    /// <summary>A reopen rule.</summary>
    /// <param name="delaySeconds">How long after a fault the desk opens again (finite, 0 or more).</param>
    /// <param name="reopens">The reopens a process gets (0 or more).</param>
    public DeskReopen(double delaySeconds, int reopens)
    {
        if (!double.IsFinite(delaySeconds) || delaySeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(delaySeconds), delaySeconds, "the reopen's delay is a finite number of seconds, 0 or more");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(reopens);
        (DelaySeconds, Reopens) = (delaySeconds, reopens);
    }

    /// <summary>The host's rule: <see cref="InstructionLimits.DeskReopenDelay"/> (<c>TODO(m7-desk-reopen-s)</c>) and <see cref="InstructionLimits.DeskReopens"/> (<c>TODO(m7-desk-reopens)</c>).</summary>
    public static DeskReopen FromLimits() => new(InstructionLimits.DeskReopenDelay.TotalSeconds, InstructionLimits.DeskReopens);

    /// <summary>How long after a fault the desk opens again, in seconds.</summary>
    public double DelaySeconds { get; }

    /// <summary>The reopens a process gets.</summary>
    public int Reopens { get; }

    /// <summary>The faults so far.</summary>
    public int Faults { get; private set; }

    /// <summary>True once a fault came after every reopen was used, or a faulted desk's spool thread did not stop (the desk is closed for the process).</summary>
    public bool ClosedForGood => Faults > Reopens || _threadLeft;

    /// <summary>True once a fault's spool thread did not stop within the host's bound (it closed the desk for good).</summary>
    public bool ThreadLeft => _threadLeft;

    /// <summary>
    /// The desk closed on a fault at <paramref name="now"/> (the session's clock, seconds): it waits for its reopen, or is closed for good when the process has no reopen left or its spool thread did not stop.
    /// </summary>
    /// <param name="now">The session's clock.</param>
    /// <param name="threadStopped">False when the faulted desk's spool thread did not stop within the host's bound: no reopen may start a second thread beside it.</param>
    public void Faulted(double now, bool threadStopped = true)
    {
        Faults++;
        _threadLeft |= !threadStopped;
        _faultedAt = ClosedForGood ? null : now;
    }

    /// <summary>True when a fault waits for its reopen and the delay has passed since it (or the clock stepped back).</summary>
    /// <param name="now">The session's clock.</param>
    public bool Due(double now) => _faultedAt is { } at && (now - at >= DelaySeconds || now < at);

    /// <summary>The host opened the desk again: the fault's reopen is spent. Throws when no fault waits for one (a reopen nothing asked for is a host fault).</summary>
    public void Reopened()
    {
        if (_faultedAt is null)
        {
            throw new InvalidOperationException(_threadLeft ? "the desk is closed for good: its spool thread did not stop" : ClosedForGood ? "the desk is closed for good: no reopen is left" : "no desk fault waits for a reopen");
        }

        _faultedAt = null;
    }
}
