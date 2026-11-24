using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// <see cref="IActionApi.RemoveSpell"/> (retail gap S09): GameAction 0x01A8 {spell}, as retail's <c>CM_Magic::Event_RemoveSpell</c> sends it (11.6096 0x006A4040) and ACE's <c>GameActionMagicRemoveSpellId</c> reads it.
/// ACE answers a known spell with GameEvent 0x01A8, which the reducer applies on its own; the action completes as <see cref="ActionOutcomeKind.Sent"/> when it is sent. Lane Immediate.
/// </summary>
internal sealed class RemoveSpellTracker(ActionHandle handle, uint spellId) : ActionTracker(handle, ActionLane.Immediate, double.PositiveInfinity)
{
    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x01A8 RemoveSpell spell=" + spellId;

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        session!.SendRemoveSpell(spellId);
        return new ActionOutcome(ActionOutcomeKind.Sent, 0, "spell " + spellId + " sent for removal; the server answers with GameEvent 0x01A8 when the character knew it");
    }
}

/// <summary>
/// <see cref="IActionApi.SetSpellbookFilters"/> (retail gap S09): GameAction 0x0286 {filters}, as retail's <c>CM_Character::Event_SpellbookFilterEvent</c> sends it (11.6096 0x006A2850). ACE answers nothing; the read model's word
/// changes at the send, as retail's player module takes it in <c>gmSpellbookUI::UpdateFilter</c> (0x0048B8C0). Lane Immediate.
/// </summary>
internal sealed class SpellbookFiltersTracker(ActionHandle handle, uint filters) : ActionTracker(handle, ActionLane.Immediate, double.PositiveInfinity)
{
    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x0286 SpellbookFilter filters=0x" + filters.ToString("X", System.Globalization.CultureInfo.InvariantCulture);

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        session!.SendSpellbookFilter(filters);
        api.Reducer.ApplySpellbookFilters(filters);
        return new ActionOutcome(ActionOutcomeKind.Sent, 0, "filters 0x" + filters.ToString("X", System.Globalization.CultureInfo.InvariantCulture));
    }
}

/// <summary>
/// <see cref="IActionApi.SetDesiredComponentLevel"/> (retail gap S09): GameAction 0x0224 {wcid, amount}, as retail's <c>CM_Character::Event_SetDesiredComponentLevel</c> sends it (11.6096 0x006A3170). ACE answers nothing; the read
/// model's table changes at the send (<c>PlayerModule::SetDesiredCompLevel</c> 0x005D5A90). Lane Immediate.
/// </summary>
internal sealed class DesiredComponentLevelTracker(ActionHandle handle, uint wcid, int amount) : ActionTracker(handle, ActionLane.Immediate, double.PositiveInfinity)
{
    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x0224 SetDesiredComponentLevel wcid=" + wcid + " amount=" + amount;

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        session!.SendSetDesiredComponentLevel(wcid, amount);
        api.Reducer.ApplyDesiredComponentLevel(wcid, amount);
        return new ActionOutcome(ActionOutcomeKind.Sent, 0, "component " + wcid + " buy rate " + amount);
    }
}
