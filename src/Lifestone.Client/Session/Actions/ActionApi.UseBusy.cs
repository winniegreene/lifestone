using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Actions;

/// <summary>
/// <see cref="UseBusyReason"/>: ACE's own busy state for a Use, with a pick-up's chain timed by ACE's <c>EnqueuePickupDone</c> rather than the Inventory lane's hold (docs/session.md section 147.3).
/// </summary>
internal sealed partial class ActionApi
{
    private const string PickUpReturnText = "her last pick-up's return motion is still running (ACE's EnqueuePickupDone)";

    private static readonly uint[] PickUpMotions = [MotionCommands.Pickup, MotionCommands.Pickup5, MotionCommands.Pickup10, MotionCommands.Pickup15, MotionCommands.Pickup20];

    private uint _pickUpReturnTable;
    private double _pickUpReturnSeconds;
    private bool _pickUpReturnTold;

    /// <inheritdoc/>
    public string? UseBusyReason
    {
        get
        {
            // Index loops and constant strings, as ActionBusyReason: the loot step asks every frame while an open waits.
            for (var i = 0; i < _inFlight.Count; i++)
            {
                if (_inFlight[i].State == TrackerState.InFlight && BusyLaneText(_inFlight[i].Lane, held: false) is { } inFlight)
                {
                    return inFlight;
                }
            }

            var now = Clock.Now;
            for (var i = 0; i < _laneHolds.Count; i++)
            {
                var hold = _laneHolds[i];
                if (!hold.HoldsLane || BusyLaneText(hold.Lane, held: true) is not { } held)
                {
                    continue;
                }

                if (hold is PickUpTracker pick && !double.IsNaN(pick.ChainStartAt) && PickUpReturnSeconds() is { } ace)
                {
                    if (now < pick.ChainStartAt + ace + ActionPolicy.BusyChainMarginSeconds)
                    {
                        return PickUpReturnText;
                    }

                    continue;
                }

                return held;
            }

            return null;
        }
    }

    /// <summary>
    /// The seconds ACE keeps her busy after a pick-up's return stance: <c>EnqueuePickupDone</c> waits <c>MotionTable.GetAnimationLength(pickupMotion)</c>, the link from her table's default style and its default motion to the reach
    /// (Player_Inventory.cs:765-787, MotionTable.cs:53-59 @95ef426d), the longest of the five reaches <c>GetPickupMotion</c> picks from by height (0.733 s for the human table 0x09000001 over the dats). Null while her table is unknown
    /// (the lane's own hold then counts; <c>TODO(m6-loot-open-pickup-length)</c> logs once).
    /// </summary>
    internal double? PickUpReturnSeconds()
    {
        if (_handsLoad is not { IsCompletedSuccessfully: true } load || load.Result.Table is not { } table || Animations is not { } animations)
        {
            if (!_pickUpReturnTold)
            {
                _pickUpReturnTold = true;
                Log.Warn(SessionLog.Category, "TODO(m6-loot-open-pickup-length): her motion table is not known yet, so a Use waits out a pick-up's whole Inventory-lane hold, not only ACE's EnqueuePickupDone");
            }

            return null;
        }

        if (_pickUpReturnTable != table.Id)
        {
            var longest = 0.0;
            foreach (var motion in PickUpMotions)
            {
                longest = Math.Max(longest, CastGesturePlanner.AceAnimationLength(table, animations, table.DefaultStyle, motion));
            }

            _pickUpReturnTable = table.Id;
            _pickUpReturnSeconds = longest;
            Log.Info(SessionLog.Category, string.Create(CultureInfo.InvariantCulture, $"a pick-up keeps her busy {longest:0.000} s after its return stance (ACE's EnqueuePickupDone over her motion table 0x{table.Id:X8}, the longest reach)"));
        }

        return _pickUpReturnSeconds > 0 ? _pickUpReturnSeconds : null;
    }
}
