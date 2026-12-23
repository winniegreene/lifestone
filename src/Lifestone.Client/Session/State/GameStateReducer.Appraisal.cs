using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

/// <summary>
/// The appraisal model (M4 3.2 s2): GameEvent 0x00C9 IdentifyObjectResponse, the answer to GameAction 0x00C8 Identify, kept per guid in <see cref="GameState.Appraisals"/> (a bounded cache) and announced as
/// <see cref="AppraisalReceived"/>.
/// </summary>
/// <remarks>
/// <para>Nothing is unsolicited (spec 5.6): ACE answers each 0x00C8 with one 0x00C9, 1 to 10 ms later (capture.md C3), for a guid it cannot find too (flags 0, success 0), so the model keeps every answer and the
/// <see cref="Actions.Trackers.IdentifyTracker"/> reads it back by guid. A success of false is a result: the tables are kept and the profiles are simply not there (ACE withholds them, <c>AppraiseInfo.cs:334-345, 556-597</c>).
/// Retail's handler of the 0x00C9 is not read; the candidate is <c>CM_Item::DispatchUI_AppraiseDone</c> 11.6096 0x006A9400 (net.md: its unpacker is <c>AppraisalProfile::UnPack</c> 11.6096 0x005B4A30 and its consumer <c>gmExaminationUI::RecvNotice_SetAppraiseInfo</c> 11.6096 0x004B6E20), so the model
/// re-expresses the behaviour, not a function: <c>TODO(m4-retail-handler-00c9)</c>.</para>
/// </remarks>
internal sealed partial class GameStateReducer
{
    /// <summary>GE 0x00C9: the appraisal of an object. See the class remarks.</summary>
    public void OnIdentifyResponse(in InboundContext context, in GameEventHeader header, IdentifyResponseMsg message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var self = _state.Self;
        var appraisal = _state.Appraisals.Add(message, _clock.Now, self.Inventory.Equipped.Any(e => e.Guid == message.Guid) ? self.Qualities.Enchantments : null);
        NoteDoorLock(appraisal);
        ReleaseUnknownHeld(appraisal);
        Changed();
        if (_log.IsEnabled(LogSeverity.Debug))
        {
            _log.Debug(
                SessionLog.Category,
                "appraisal received",
                new LogField("guid", appraisal.Guid),
                new LogField("success", appraisal.Success),
                new LogField("flags", (uint)appraisal.Flags),
                new LogField("sequence", appraisal.Sequence));
        }

        Publish(new AppraisalReceived(appraisal.Guid, appraisal.Success, appraisal.Flags, appraisal.Sequence));
    }

    /// <summary>
    /// A held entry with no world object that the server says it does not know (ACE's empty 0x00C9 for a guid it cannot find, <see cref="Appraisal.IsNotFound"/>) is stale: the item is not the player's. It is released as a
    /// 0x0024 would, so the pack counts again (the gear verify's recovery asks for exactly this answer).
    /// </summary>
    private void ReleaseUnknownHeld(Appraisal appraisal)
    {
        var inventory = _state.Self.Inventory;
        if (!appraisal.IsNotFound || !inventory.IsKnown || !inventory.Contains(appraisal.Guid) || _state.Objects.Contains(appraisal.Guid))
        {
            return;
        }

        _log.Warn(
            ObjectsLogCategory,
            "a held entry has no world object and the server knows no such item: released",
            new LogField("guid", appraisal.Guid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)));
        Leave(appraisal.Guid, InventoryChangeKind.Removed, GameEventTypes.IdentifyObjectResponse);
    }

    /// <summary>
    /// M6 8 C (D117): a door's appraisal carries its lock. ACE marks <c>PropertyBool.Locked</c> an assessment property (<c>PropertyBool.cs:15-16</c>) and appraises a door with its bool table (<c>AppraiseInfo.cs:354</c>): a locked
    /// door sends Locked true, an unlocked default-locked one sends false (<c>:158-164</c>), another unlocked door sends none, which a successful answer makes "not locked" (ACE's <c>IsLocked</c> is false without it). The answer
    /// is kept on the door as <see cref="WorldObject.Locked"/> (read from <c>appraised</c>); a later 0x02D2 overwrites it, so ACE's re-lock about 30 s after a use (<c>Door.cs:210-228</c>) reaches the model.
    /// </summary>
    private void NoteDoorLock(Appraisal appraisal)
    {
        if (!appraisal.Success || !_state.Objects.TryGet(appraisal.Guid, out var door) || (door.DescriptionFlags & Movement.Wayfinding.DoorCrossings.DoorFlag) == 0)
        {
            return; // not a door, or the server withheld the tables
        }

        door.Locked = appraisal.Bool(LockedProperty) ?? false;
        door.LockedFrom = "appraised";
    }
}
