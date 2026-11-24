using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// <see cref="IActionApi.OpenSalvagePanel"/>, and <see cref="IActionApi.Use"/> of a held salvage tool: local, nothing on the wire.
/// Retail's <c>ItemHolder::UseObject</c> (11.6096 0x005898B0) asks <c>DetermineUseResult</c> (0x00589290), which answers 6 for a salvage tool the player
/// holds; <c>CPlayerSystem::UsingItem</c> (0x00563D10) then sends the UI notice <c>SendNotice_OpenSalvagePanel</c> (0x006AD4F0) and no GameAction. ACE
/// agrees: a Use of the Ust does nothing (<c>CraftTool.ActOnUse</c>). The tracker publishes <see cref="SalvagePanelOpened"/> through the Action API
/// (recorded as notice <see cref="ActionNotices.SalvagePanelOpened"/>, so a replay opens the window again).
/// </summary>
internal sealed class SalvagePanelTracker(ActionHandle handle, uint tool) : ActionTracker(handle, ActionLane.Immediate, double.PositiveInfinity)
{
    /// <inheritdoc/>
    internal override bool NeedsSession => false;

    /// <inheritdoc/>
    internal override string WouldSend => "nothing (the salvage tool opens the salvage panel; CPlayerSystem::UsingItem 0x00563D10, DetermineUseResult 6)";

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api)
    {
        if (tool == 0)
        {
            return "no salvage tool";
        }

        if (!api.State.Self.Inventory.Contains(tool))
        {
            return "the salvage tool " + ActionText.Hex(tool) + " is not held by the player";
        }

        return SalvageRules.IsSalvageToolUse(api.State, tool) ? null : "the object " + ActionText.Hex(tool) + " is not a salvage tool (DetermineUseResult would not answer 6)";
    }

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        api.PublishSalvagePanelOpened(tool, Handle.Source);
        return new ActionOutcome(ActionOutcomeKind.Local, 0, "the salvage panel opened for " + ActionText.Hex(tool));
    }
}

/// <summary>
/// <see cref="IActionApi.Salvage"/>: GameAction 0x027D CreateTinkeringTool {tool, the listed items}, the salvage window's Salvage button
/// (<c>gmSalvageUI::Salvage</c>, 11.6096 0x004CC430; <c>CM_Inventory::Event_CreateTinkeringTool</c> 0x006AC790).
/// </summary>
/// <remarks>
/// <para>ACE (<c>Player_Crafting.HandleSalvaging</c>, <c>WorldObjects/Player_Crafting.cs</c> 142-186) refuses the whole action with WeenieError 0x052A
/// NotASalvageTool or 0x04BD YouDoNotOwnThatSalvageTool; per item it skips silently one not in the packs, one without a material, workmanship or with
/// Retained, and answers 0x04C3 for one in a trade (skipped, the rest go on). It sends one GameEvent 0x02B4 per skill used, none when nothing was
/// salvaged or while Salvaging text is squelched, and no UseDone. Confirmed when a 0x02B4 arrives after the send (<see cref="GameState.SalvageRevision"/> rises),
/// or <see cref="ActionPolicySalvage.ResultGraceSeconds"/> after every sent item the player held has left the packs with no 0x02B4; ServerError 0x04C3 when every item drew it.</para>
/// <para>Lane Inventory (the items leave the packs and bags arrive), <see cref="ActionPolicySalvage.Seconds"/>. Never retried. Items the player no longer
/// holds are sent as listed (retail does) and logged.</para>
/// </remarks>
internal sealed class SalvageTracker(ActionHandle handle, uint tool, IReadOnlyList<uint> items)
    : ActionTracker(handle, ActionLane.Inventory, ActionPolicySalvage.Seconds)
{
    /// <summary>ACE's WeenieError NotASalvageTool.</summary>
    internal const uint NotASalvageTool = 0x052A;

    /// <summary>ACE's WeenieError YouDoNotOwnThatSalvageTool.</summary>
    internal const uint NotYourSalvageTool = 0x04BD;

    /// <summary>ACE's WeenieError for an item in a trade (it is skipped; the rest go on).</summary>
    internal const uint ItemInTrade = 0x04C3;

    /// <summary>The WeenieError the error table names an invalid salvage list.</summary>
    internal const uint InvalidList = 0x04C2;

    /// <summary>The timeout's detail (what ACE does silently).</summary>
    internal const string SilentDetail = "the server salvaged nothing it told of (ACE skips an item with no material or workmanship, a retained one and one not in the packs, and sends no result when nothing was salvaged)";

    private long _revisionAtSend = -1;
    private int _inTrade;
    private uint[] _heldAtSend = [];
    private double _goneAt = -1;

    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x027D CreateTinkeringTool tool=" + ActionText.Hex(tool) + " items=" + ActionText.Count(items.Count);

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api)
    {
        if (WorldTrackers.NotInWorld(api) is { } notInWorld)
        {
            return notInWorld;
        }

        if (tool == 0)
        {
            return "no salvage tool";
        }

        return items.Count == 0 ? "the salvage list is empty (retail's gmSalvageUI::Salvage sends nothing)" : null;
    }

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        foreach (var item in items)
        {
            if (!api.State.Self.Inventory.Contains(item))
            {
                api.Log.Info(SessionLog.Category, "salvage: a listed item the player no longer holds is sent as listed (retail does; ACE skips it)", new LogField("item", item));
            }
        }

        _revisionAtSend = api.State.SalvageRevision;
        _heldAtSend = [.. items.Where(i => api.State.Self.Inventory.Contains(i))];
        session!.SendCreateTinkeringTool(tool, items);
        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (_revisionAtSend < 0 || Resolution is not null)
        {
            return;
        }

        if (api.State.SalvageRevision > _revisionAtSend && api.State.LastSalvage is { } last)
        {
            var units = 0L;
            foreach (var line in last.Results)
            {
                units += line.Units;
            }

            Resolve(new ActionOutcome(
                ActionOutcomeKind.Confirmed,
                0,
                "salvaged: " + ActionText.Count(last.Results.Length) + " material(s), " + ActionText.Count(units) + " unit(s), skill " + last.Skill + (_inTrade > 0 ? "; " + _inTrade + " item(s) refused as in a trade (0x04C3)" : string.Empty)));
            return;
        }

        if (!AllSentItemsGone(api))
        {
            return;
        }

        // ACE sends no 0x02B4 while the character squelches Salvaging text (Player_Crafting.HandleSalvaging), yet the items are consumed: the state says so.
        var now = api.Clock.Now;
        if (_goneAt < 0)
        {
            _goneAt = now;
        }
        else if (now - _goneAt >= ActionPolicySalvage.ResultGraceSeconds)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "salvaged: every item sent left the packs (" + ActionText.Count(_heldAtSend.Length) + "), and no result event came (ACE sends none while Salvaging text is squelched)"));
        }
    }

    private bool AllSentItemsGone(ActionApi api)
    {
        if (_heldAtSend.Length == 0)
        {
            return false;
        }

        foreach (var item in _heldAtSend)
        {
            if (api.State.Self.Inventory.Contains(item))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    internal override bool OnChat(in ChatReceived e, ActionApi api)
    {
        var line = e.Line;
        if (line.Kind != ChatKind.WeenieError)
        {
            return false;
        }

        switch (line.ChatType)
        {
            case NotASalvageTool:
                Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, line.ChatType, "the server refused the salvage: NotASalvageTool (0x052A)"));
                return true;
            case NotYourSalvageTool:
                Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, line.ChatType, "the server refused the salvage: YouDoNotOwnThatSalvageTool (0x04BD)"));
                return true;
            case InvalidList:
                Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, line.ChatType, "the server refused the salvage list (0x04C2)"));
                return true;
            case ItemInTrade:
                _inTrade++;
                if (_inTrade >= items.Count)
                {
                    Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, line.ChatType, "the server refused every item as in a trade (0x04C3 YouCannotSalvageItemsInTrading)"));
                }

                return true;
            default:
                return false;
        }
    }

    /// <inheritdoc/>
    internal override void OnTimedOut(ActionApi api) =>
        api.Log.Warn(SessionLog.Category, "salvage: " + SilentDetail, new LogField("tool", tool), new LogField("items", items.Count));
}

/// <summary>The salvage action's time limit.</summary>
internal static class ActionPolicySalvage
{
    /// <summary>Lifestone's wait for one GameEvent 0x02B4 back (ACE answers inside the same action), as <see cref="ActionPolicyHouse.QuerySeconds"/>; not a game number.</summary>
    internal const double Seconds = 5;

    /// <summary>Lifestone's wait for a 0x02B4 after every sent item has left the packs, before the salvage is confirmed from the state alone (ACE sends the items' removals and the result in one action); not a game number.</summary>
    internal const double ResultGraceSeconds = 1;
}
