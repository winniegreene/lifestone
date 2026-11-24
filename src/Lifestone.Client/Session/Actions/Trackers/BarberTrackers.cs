using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.State;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// <see cref="IActionApi.FinishBarber"/> (the barber window's Apply): GameAction 0x0311 FinishBarber, retail <c>CM_Character::Event_FinishBarber</c> (11.6096 0x006A2CE0). ACE applies a
/// valid request and broadcasts F625 ObjDescEvent (<c>Player_Character.cs</c> 580), so the action is <see cref="ActionOutcomeKind.Confirmed"/> when a later F625 gives the player a model
/// that carries the request (<see cref="CarriesRequest"/>); an invalid request is dropped without an answer (487-492) and times out after
/// <see cref="ActionPolicyBarber.FinishSeconds"/> s. Refused at once outside the world, before a StartBarber this world entry (ACE ignores a FinishBarber without
/// <c>BarberActive</c>, 406) and after a FinishBarber already went out for the start (ACE clears <c>BarberActive</c> at every one it reads, 490 and 594). Lane Query.
/// </summary>
internal sealed class FinishBarberTracker(ActionHandle handle, BarberIds appearance) : ActionTracker(handle, ActionLane.Query, ActionPolicyBarber.FinishSeconds)
{
    private ushort _stampAtSend;
    private bool _sent;
    private int _otherLooks;

    /// <inheritdoc/>
    internal override string WouldSend => $"GameAction 0x0311 FinishBarber setup=0x{appearance.SetupId:X8}";

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api)
    {
        if (WorldTrackers.NotInWorld(api) is { } notInWorld)
        {
            return notInWorld;
        }

        return api.State.BarberStart switch
        {
            null => "the server has not opened the barber (no StartBarber 0x0075 this world entry)",
            { Finished: true } => "ACE closed the barber at the last FinishBarber (Player_Character.cs 490, 594); a new StartBarber 0x0075 is needed",
            _ => null,
        };
    }

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _stampAtSend = api.State.Self.Stamps.ObjDesc;
        _sent = true;
        session!.SendFinishBarber(BarberAppearance.FromWords(appearance.ToWords()));
        api.ApplyLocal(SessionNotices.BarberFinished, (uint)api.State.BarberStart!.Revision);
        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        var stamp = api.State.Self.Stamps.ObjDesc;
        if (!_sent || Resolution is not null || stamp == _stampAtSend)
        {
            return;
        }

        _stampAtSend = stamp;
        var heritage = api.State.Self.Qualities.TryGetInt(188, out var h) ? (uint)h : 0u;
        if (api.State.Objects.TryGet(api.State.Self.Guid, out var self) && CarriesRequest(self.Model, appearance, heritage))
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "the player's new look carries the request (F625 ObjDescEvent)"));
            return;
        }

        _otherLooks++;
    }

    /// <inheritdoc/>
    internal override void OnTimedOut(ActionApi api) =>
        api.Log.Warn(
            SessionLog.Category,
            _otherLooks == 0
                ? "finish barber: no F625 came; ACE refused the request silently (Player_Character.cs 487-492)"
                : "finish barber: F625s came, but none carries the requested head and hair palette; ACE refused the request silently (Player_Character.cs 487-492)",
            new LogField("other_looks", _otherLooks),
            new LogField("words", appearance.ToString()));

    /// <summary>
    /// Whether <paramref name="model"/> carries <paramref name="requested"/> as ACE draws an applied request (<c>WorldObject.AddBaseModelData</c>, <c>WorldObject_Networking.cs</c>
    /// 984-1011): the hair palette among the subpalettes, and the head object as a part change unless the heritage draws its body style instead
    /// (<see cref="BarberSetups.HasBodyStyle"/>). An unrelated F625 (a wield, an unwield) carries the old look and does not confirm.
    /// </summary>
    internal static bool CarriesRequest(ModelData model, in BarberIds requested, uint heritage)
    {
        ArgumentNullException.ThrowIfNull(model);
        var hair = requested.HairPalette;
        if (hair != 0 && !model.SubPalettes.Any(p => p.PaletteId == hair))
        {
            return false;
        }

        var head = requested.HeadObject;
        return head == 0 || BarberSetups.HasBodyStyle(heritage) || model.AnimPartChanges.Any(p => p.GfxObjId == head);
    }
}

/// <summary>The barber action's timeout (a Lifestone choice under owner decision D49: retail has no equivalent).</summary>
internal static class ActionPolicyBarber
{
    /// <summary>A FinishBarber: ACE answers inside the same action with one F625, so a short wait suffices (the house query's 5 s).</summary>
    internal const double FinishSeconds = 5;
}
