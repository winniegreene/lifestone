using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// The corpse open waits behind the action in hand (<c>--fight-loot-open-queue</c>, docs/session.md section 147.3): ACE answers a Use "You're too busy!" while her last pick-up's return motion or a cast runs
/// (Player_Use.cs:199-203 @95ef426d), so the open is held until <see cref="IActionApi.UseBusyReason"/> reads her free, bounded, and sent once.
/// </summary>
public sealed partial class FightScenario
{
    /// <summary>The busy answers met after a queued open that get one more open (<see cref="LootStep.QueuedBusyRetries"/>).</summary>
    public const int LootQueuedBusyRetries = LootStep.QueuedBusyRetries;

    /// <summary>The verdict's queue fields, present once an open waited: <c>loot_opens_queued=</c> the opens held behind an action, <c>loot_open_queued_s=</c> their summed wait, <c>loot_open_queue_capped=</c> the ones sent at the bound.</summary>
    private string LootQueueFields() => _loot is not { OpensQueued: > 0 } loot
        ? string.Empty
        : string.Create(CultureInfo.InvariantCulture, $" loot_opens_queued={loot.OpensQueued} loot_open_queued_s={loot.OpenQueuedSeconds:0.#}{(loot.OpenQueueCapped > 0 ? $" loot_open_queue_capped={loot.OpenQueueCapped}" : string.Empty)}");

    private sealed partial class LootStep
    {
        /// <summary>The most seconds an open waits behind the action in hand before it is sent anyway (<c>recovery=open-after-queue-cap</c>): the step's own bound on an open's answer. Lifestone's own.</summary>
        public const double OpenQueueSeconds = ActionSeconds;

        /// <summary>With the queue on, the busy answers met all the same that are answered with one more open (<c>recovery=open-after-busy</c>); the next leaves the corpse.</summary>
        public const int QueuedBusyRetries = 1;

        private string _queuedBehind = string.Empty;

        /// <summary>The opens held behind an action in hand.</summary>
        public int OpensQueued { get; private set; }

        /// <summary>The seconds those opens waited, summed.</summary>
        public double OpenQueuedSeconds { get; private set; }

        /// <summary>The opens sent at <see cref="OpenQueueSeconds"/> with the action still in hand.</summary>
        public int OpenQueueCapped { get; private set; }

        /// <summary>The new opens a run of busy answers gets before the corpse is left: <see cref="QueuedBusyRetries"/> with the queue on, else <see cref="BusyRetries"/>.</summary>
        private int OpenBusyRetries => owner._options.LootOpenQueue ? QueuedBusyRetries : BusyRetries;

        /// <summary>Check before the open: with the queue on and an action of hers still in hand, the open waits (<see cref="Stage.OpenQueued"/>) and true; else false and the caller sends it now.</summary>
        private bool QueueOpen(IGameSessionView session, bool aceWalk)
        {
            if (!owner._options.LootOpenQueue || session.Actions.UseBusyReason is not { } why)
            {
                return false;
            }

            _aceWalk = aceWalk;
            _stage = Stage.OpenQueued;
            _stageStart = session.Clock.Now;
            _queuedBehind = why;
            OpensQueued++;
            log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: the open of '{_corpseName}' 0x{_corpse:X8} waits behind the action in hand: {why} (ACE answers a Use while she is busy with \"You're too busy!\", Player_Use.cs:199-203 @95ef426d); at most {OpenQueueSeconds:0} s"));
            return true;
        }

        /// <summary>
        /// The open's wait: a corpse gone from the world meanwhile is given up as decayed; once the Action API reads her free the open is sent; past <see cref="OpenQueueSeconds"/> it is sent anyway, named, and ACE's answer judges it.
        /// </summary>
        private bool OpenQueued(IGameSessionView session, double clock)
        {
            if (!session.State.Objects.TryGet(_corpse, out _))
            {
                OpenQueuedSeconds += Math.Max(0, clock - _stageStart);
                Decay(_kill, clock, "it is gone from the world (while its open waited behind the action in hand)");
                Finish(session, false);
                return true;
            }

            var waited = Math.Max(0, clock - _stageStart);
            if (session.Actions.UseBusyReason is not { } why)
            {
                OpenQueuedSeconds += waited;
                log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: the open of '{_corpseName}' 0x{_corpse:X8} is sent: the action in hand ended {waited:0.00} s after the open was asked ({_queuedBehind})"));
                SendOpen(session, _aceWalk);
                return true;
            }

            if (waited <= OpenQueueSeconds)
            {
                return true;
            }

            OpenQueuedSeconds += waited;
            OpenQueueCapped++;
            log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: the open of '{_corpseName}' 0x{_corpse:X8} waited {waited:0.0} s behind the action in hand, past its {OpenQueueSeconds:0} s: {why} (out: {session.Actions.PendingText}); sent anyway, ACE's answer judges it (recovery=open-after-queue-cap)"));
            SendOpen(session, _aceWalk);
            return true;
        }
    }
}
