using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Fighter;

/// <summary>
/// M6 14 recall unblock (m6-recall-preempt; live 2026-11-14 17:27:19 to 17:32:21 UTC, the climber's death in the Tusker Quarters): a way out (Lifestone Recall for an emergency, a retreat, an urgent or ordinary trip home) and an
/// emergency drink or heal go before the loot. An open ground container (a corpse's view) is closed first with <see cref="IActionApi.CloseContainer"/> and the server's answer checked (its 0052: the view no longer shows it), so the
/// Use lane its open held is free at once (<c>OpenContainerTracker.HoldsLane</c> ends with the view) and the way out never waits it out.
/// </summary>
/// <remarks>
/// Check, act, check: before, the read model's view names the open container; act, the close goes; after, its outcome and the view are read again and named. A close the server did not answer within
/// <see cref="ActionPolicy.CloseContainerSeconds"/> (the tracker's timeout), or a view still open after it, is named and the caller goes on anyway (ACE's own answer judges what it sends next). The same container is not closed
/// again for <see cref="RetrySeconds"/>: one close a container, never a loop.
/// </remarks>
/// <param name="actions">The Action API.</param>
/// <param name="state">The read model.</param>
/// <param name="log">The log.</param>
/// <param name="category">The log's category.</param>
/// <param name="who">Who closes, for the log.</param>
/// <param name="pickUpWaitSeconds">M6 sprint (<c>m6-loot-close-after-pickup</c>): the most the close waits for a pick-up of the container's item to be answered (a way out passes its own busy bound, <see cref="RecallHome.BusyWaitSeconds"/>).</param>
internal sealed class OpenContainerPreempt(IActionApi actions, GameState state, ILogSink log, string category, string who, double pickUpWaitSeconds = CorpseLooter.DrainSeconds)
{
    /// <summary>The seconds after a close's answer during which the same container is not closed again (Lifestone's own: twice the close's own timeout).</summary>
    internal const double RetrySeconds = 2 * ActionPolicy.CloseContainerSeconds;

    private ActionHandle? _close;
    private uint _closing;
    private uint _lastClosed;
    private double _lastClosedAt = double.NegativeInfinity;
    private uint _pickWaited;
    private double _pickWaitSince = double.NaN;

    /// <summary>The closes this preempt sent.</summary>
    public int Closes { get; private set; }

    /// <summary>M6 sprint (<c>m6-loot-close-after-pickup</c>): the closes that waited for a pick-up of the container's item to be answered first (<see cref="PickUpGate"/>).</summary>
    public int PickUpWaits { get; private set; }

    /// <summary>The closes whose check after found the view closed.</summary>
    public int Closed { get; private set; }

    /// <summary>M6 sprint (<c>m6-loot-close-after-pickup</c>): the clock the last wait for a pick-up began at since the last <see cref="Reset"/>, or NaN: a caller's own busy bound counts from it, so the two waits never add up.</summary>
    public double PickUpWaitBegan { get; private set; } = double.NaN;

    /// <summary>
    /// One frame. True while the close is out (the caller sends nothing yet); false when no ground container is open, or the close was answered and checked (or given up by name): the caller goes on.
    /// </summary>
    /// <param name="what">What waits for the close, for the log (e.g. "Lifestone Recall", "the Health Tonic").</param>
    /// <param name="now">The session clock.</param>
    public bool Step(string what, double now)
    {
        if (_close is { } close)
        {
            if (!close.IsCompleted)
            {
                return true; // bounded by the close's own timeout (ActionPolicy.CloseContainerSeconds)
            }

            var still = state.Containers.ViewedGuid == _closing;
            var outcome = close.Outcome is { } o ? o.Kind + (o.Detail is null ? string.Empty : ": " + o.Detail) : "no outcome";
            if (still)
            {
                log.Warn(category, string.Create(CultureInfo.InvariantCulture, $"{who}: preempt: check after: the close #{close.Id} of 0x{_closing:X8} ended {outcome}, and the view still shows it: {what} goes anyway (ACE's own answer judges it; m6-recall-preempt)"));
            }
            else
            {
                Closed++;
                log.Info(category, string.Create(CultureInfo.InvariantCulture, $"{who}: preempt: check after: the close #{close.Id} of 0x{_closing:X8} ended {outcome}; the view is closed, the Use lane its open held is free: {what} goes now (m6-recall-preempt)"));
            }

            (_lastClosed, _lastClosedAt) = (_closing, now);
            (_close, _closing) = (null, 0);
            return false;
        }

        var open = state.Containers.ViewedGuid;
        if (open == 0 || (open == _lastClosed && now - _lastClosedAt < RetrySeconds))
        {
            return false;
        }

        if (PickUpHolds(open, what, now))
        {
            return true; // M6 sprint (m6-loot-close-after-pickup): a pick-up of its item lands first; ACE holds her busy until then anyway
        }

        log.Info(category, $"{who}: preempt: check before: the ground container 0x{open:X8} is open (busy: {actions.BusyReason ?? "nothing"}): it is closed first, then {what} goes; a way out goes before the loot (m6-recall-preempt)");
        _close = actions.CloseContainer(open, ActionSource.Automation);
        _closing = open;
        Closes++;
        if (_close.IsCompleted)
        {
            return Step(what, now); // refused or answered at once: checked now
        }

        return true;
    }

    /// <summary>
    /// M6 sprint (<c>m6-loot-close-after-pickup</c>): check before the close: a pick-up of an item <paramref name="open"/> shows is unanswered (<see cref="PickUpGate.From"/>): true while the close waits for its answer, at most
    /// <see cref="CorpseLooter.DrainSeconds"/>; one line when the wait begins, one when it ends (answered, or the bound passed and the close goes anyway).
    /// </summary>
    private bool PickUpHolds(uint open, string what, double now)
    {
        var item = PickUpGate.From(actions, state, open);
        if (item != 0 && (double.IsNaN(_pickWaitSince) || now - _pickWaitSince < pickUpWaitSeconds))
        {
            if (double.IsNaN(_pickWaitSince))
            {
                (_pickWaitSince, _pickWaited) = (now, item);
                PickUpWaitBegan = double.IsNaN(PickUpWaitBegan) ? now : PickUpWaitBegan;
                PickUpWaits++;
                log.Info(category, string.Create(CultureInfo.InvariantCulture, $"{who}: preempt: check before: the pick-up of 0x{item:X8} from the open 0x{open:X8} is not answered yet: the close waits for its answer (up to {pickUpWaitSeconds:0} s), then {what} goes; a close before it would make ACE answer \"Source item not found!\" (m6-loot-close-after-pickup)"));
            }

            return true;
        }

        if (!double.IsNaN(_pickWaitSince))
        {
            if (item != 0)
            {
                log.Warn(category, string.Create(CultureInfo.InvariantCulture, $"{who}: preempt: check after: the pick-up of 0x{item:X8} from 0x{open:X8} is still not answered {now - _pickWaitSince:0.#} s after the wait began: the close goes now (m6-loot-close-after-pickup)"));
            }
            else
            {
                log.Info(category, string.Create(CultureInfo.InvariantCulture, $"{who}: preempt: check after: the pick-up of 0x{_pickWaited:X8} was answered {now - _pickWaitSince:0.#} s after the wait began ({(state.Self.Inventory.Find(_pickWaited).Held ? "it is in her pack" : "it is not in her pack")}): the close goes now (m6-loot-close-after-pickup)"));
            }

            (_pickWaitSince, _pickWaited) = (double.NaN, 0);
        }

        return false;
    }

    /// <summary>Forgets a close in hand (a new recall, a new emergency): the next <see cref="Step"/> reads the view afresh.</summary>
    public void Reset() => (_close, _closing, _lastClosed, _lastClosedAt, _pickWaitSince, _pickWaited, PickUpWaitBegan) = (null, 0, 0, double.NegativeInfinity, double.NaN, 0, double.NaN);
}
