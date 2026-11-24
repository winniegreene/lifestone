using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

// Retail-gap S07 (allegiance): the allegiance tab's three actions (docs/retail-ui.md section 23.18.1).

/// <summary>
/// <see cref="IActionApi.RequestAllegianceUpdate"/>: GameAction 0x001F AllegianceUpdateRequest {u32 on} (retail <c>CM_Allegiance::Event_UpdateRequest</c>, 11.6096 0x006A81C0; 1 when the
/// allegiance tab shows, 0 when it hides). ACE ignores the word and always answers 0x0020 then 0x01C8 (<c>GameActionAllegianceUpdateRequest.cs</c>). Confirmed when
/// <see cref="GameState.AllegianceRevision"/> rises after the send; lane Query (rate-limited, never refused for the rate), <see cref="ActionPolicyAllegiance.UpdateSeconds"/>.
/// </summary>
internal sealed class AllegianceUpdateRequestTracker(ActionHandle handle, bool on) : ActionTracker(handle, ActionLane.Query, ActionPolicyAllegiance.UpdateSeconds)
{
    private long _revisionAtSend = -1;

    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x001F AllegianceUpdateRequest " + (on ? "1" : "0");

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _revisionAtSend = api.State.AllegianceRevision;
        session!.SendAllegianceUpdateRequest(on);
        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (_revisionAtSend >= 0 && api.State.AllegianceRevision > _revisionAtSend && Resolution is null)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "the allegiance profile arrived"));
        }
    }
}

/// <summary>
/// <see cref="IActionApi.SwearAllegiance"/>: GameAction 0x001D SwearAllegiance {u32 target} (retail <c>CM_Allegiance::Event_SwearAllegiance</c>, 11.6096 0x006A80F0): the allegiance tab's Swear dialog's Yes.
/// </summary>
/// <remarks>
/// ACE (<c>Player_Allegiance.cs</c> <c>SwearAllegiance</c>) moves the player to within 2.0 m of the target (<c>Allegiance_MaxSwearDistance</c>, line 291), then asks the target with a type-1 question
/// (30 s, <c>ConfirmationManager.confirmationTimeout</c>); on its Yes it sends a new 0x0020. Confirmed when a later profile shows the target as the player's patron. Every refusal ACE has is a chat line
/// or nothing ("You cannot swear allegiance to yourself.", the vassal cap of 11, "is not accepting allegiance requests.", "is busy.", "has declined your offer of allegiance.", "did not respond
/// to your offer of allegiance.", WeenieError 0x040B AlreadySworn as a chat line, and nothing at all for an offline target), so a refused swear ends as a
/// <see cref="ActionOutcomeKind.TimedOut"/> after <see cref="ActionPolicyAllegiance.SwearSeconds"/>; the tracker never reads chat text. Lane Use. Never retried.
/// </remarks>
internal sealed class SwearAllegianceTracker(ActionHandle handle, uint target) : ActionTracker(handle, ActionLane.Use, ActionPolicyAllegiance.SwearSeconds)
{
    private long _revisionAtSend = -1;

    /// <inheritdoc/>
    internal override string WouldSend => $"GameAction 0x001D SwearAllegiance 0x{target:X8}";

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api) ?? (target == 0 ? Refuse(ActionReason.TargetGone, "no target to swear to") : null);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _revisionAtSend = api.State.AllegianceRevision;
        session!.SendSwearAllegiance(target);
        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (_revisionAtSend >= 0 && api.State.AllegianceRevision > _revisionAtSend && Resolution is null
            && api.State.Allegiance?.PatronOf(api.State.Self.Guid)?.Guid == target)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "the profile shows the target as the patron"));
        }
    }

    /// <inheritdoc/>
    internal override void OnTimedOut(ActionApi api) =>
        api.Log.Warn(SessionLog.Category, $"SwearAllegiance 0x{target:X8}: no profile with the target as patron within {ActionPolicyAllegiance.SwearSeconds} s (ACE refuses by chat line, or the target declined, did not answer, or is offline)");
}

/// <summary>
/// <see cref="IActionApi.BreakAllegiance"/>: GameAction 0x001E BreakAllegiance {u32 target} (retail <c>CM_Allegiance::Event_BreakAllegiance</c>, 11.6096 0x006A78E0): the Break dialog's Yes
/// (the patron) and the Kick dialog's Yes (a vassal). ACE (<c>Player_Allegiance.cs</c> <c>BreakAllegiance</c>, <c>IsBreakable</c>) breaks the link and sends both sides a new 0x0020. Confirmed when a
/// later profile no longer links the target to the player; lane Use, <see cref="ActionPolicyAllegiance.BreakSeconds"/>. A target that is neither the patron nor a vassal gets nothing (a timeout).
/// </summary>
internal sealed class BreakAllegianceTracker(ActionHandle handle, uint target) : ActionTracker(handle, ActionLane.Use, ActionPolicyAllegiance.BreakSeconds)
{
    private long _revisionAtSend = -1;
    private bool _linkedAtSend;

    /// <inheritdoc/>
    internal override string WouldSend => $"GameAction 0x001E BreakAllegiance 0x{target:X8}";

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api) ?? (target == 0 ? Refuse(ActionReason.TargetGone, "no member to break with") : null);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _revisionAtSend = api.State.AllegianceRevision;
        _linkedAtSend = Linked(api);
        session!.SendBreakAllegiance(target);
        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (_revisionAtSend < 0 || api.State.AllegianceRevision <= _revisionAtSend || Resolution is not null)
        {
            return;
        }

        // A target that was not linked when sent stays to its timeout: ACE's IsBreakable refuses it silently, and the tab's own requests raise the revision anyway.
        if (_linkedAtSend && !Linked(api))
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "the profile no longer links the member to the player"));
        }
    }

    /// <inheritdoc/>
    internal override void OnTimedOut(ActionApi api) =>
        api.Log.Warn(SessionLog.Category, $"BreakAllegiance 0x{target:X8}: {(_linkedAtSend ? "the profile still links the member" : "the member was neither the patron nor a vassal when sent")} after {ActionPolicyAllegiance.BreakSeconds} s");

    private bool Linked(ActionApi api)
    {
        var self = api.State.Self.Guid;
        return api.State.Allegiance is { } profile && (profile.PatronOf(self)?.Guid == target || profile.PatronOf(target)?.Guid == self);
    }
}

/// <summary>The allegiance actions' time limits.</summary>
internal static class ActionPolicyAllegiance
{
    /// <summary>An update request: one 0x0020 back.</summary>
    internal const double UpdateSeconds = 5;

    /// <summary>
    /// A swear: ACE's question waits 30 s (<c>ConfirmationManager.confirmationTimeout</c>, <c>ConfirmationManager.cs</c> 20); the 10 more cover the move to within 2.0 m of the target first
    /// (a policy margin, not a game number).
    /// </summary>
    internal const double SwearSeconds = 30 + 10;

    /// <summary>A break: ACE answers inside the action.</summary>
    internal const double BreakSeconds = 10;
}
