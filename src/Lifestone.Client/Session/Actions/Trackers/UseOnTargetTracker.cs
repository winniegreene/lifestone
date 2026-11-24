using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// <see cref="IActionApi.UseOnTarget"/> (docs/retail-ui.md "Using one item on another"): GameAction 0x0035 UseWithTarget {source, target}, retail <c>CM_Inventory::Event_UseWithTargetEvent</c>
/// (11.6096 0x006AD3E0), for any tool on any target, as the UI's <c>ItemHolder::TargetAcquired</c> sends it. It says only how the server ended the use; the server's handler decides what the use did (a
/// kit heals, a key unlocks, a stone drains, a recipe crafts).
/// <para>ACE (@95ef426d <c>WorldObjects/Player_Use.cs:29-170</c>, <c>HandleActionUseWithTarget</c>) answers a source it cannot find in the player's inventory or equipment, or a target it cannot find, with a bare
/// UseDone, refuses a trade-window item with UseDone TradeItemBeingTraded, and every other path ends with one UseDone (the healer, key, lockpick, mana stone, gem and craft-tool overrides and
/// <c>RecipeManager.UseObjectOnTarget</c>); a craft whose chance is confirmed first sends its UseDone 0 at once and none after the Yes (<c>Managers/RecipeManager.cs:128-142</c>). So the UseDone completes it:
/// a non-zero code is a <see cref="ActionOutcomeKind.ServerError"/>, as is a WeenieError line heard before a UseDone 0; else it is confirmed with the last line heard as the detail.</para>
/// <para>Not the kit's <see cref="HealTracker"/>: that one confirms only a kit's Structure falling, so a key or a dye would read "nothing happened". Lane <see cref="ActionLane.Heal"/> (one use with a UseDone at a
/// time), as <see cref="RecipeTracker"/>.</para>
/// </summary>
internal sealed class UseOnTargetTracker(ActionHandle handle, uint sourceItem, uint target) : ActionTracker(handle, ActionLane.Heal, ActionPolicy.HealSeconds)
{
    private bool _useDoneSeen;
    private uint _errorCode;
    private string? _error;
    private string? _lastLine;

    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x0035 UseWithTarget " + ActionText.Hex(sourceItem) + " on " + ActionText.Hex(target);

    /// <inheritdoc/>
    internal override bool ConsumesUseDone => true;

    /// <inheritdoc/>
    /// <remarks>In the world, and the source held (ACE answers a source it cannot find with a bare UseDone and nothing else, <c>Player_Use.cs:42-49</c>). The target may be remote: ACE moves the player to it.</remarks>
    internal override string? Refusal(ActionApi api)
    {
        if (WorldTrackers.NotInWorld(api) is { } notInWorld)
        {
            return notInWorld;
        }

        return api.State.Self.Inventory.Find(sourceItem).Held ? null : Refuse(ActionReason.NotHeld, "the item " + ActionText.Hex(sourceItem) + " is not held by the player");
    }

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _useDoneSeen = false;
        _errorCode = 0;
        _error = null;
        _lastLine = null;
        session!.SendUseWithTarget(sourceItem, target);
        return null;
    }

    /// <inheritdoc/>
    internal override bool OnChat(in ChatReceived e, ActionApi api)
    {
        if (_useDoneSeen)
        {
            return false;
        }

        var line = e.Line;
        if (line.Kind == ChatKind.WeenieError && line.ChatType != 0)
        {
            _errorCode = line.ChatType;
            _error = WeenieErrorText.TryFormat(line.ChatType, line.Text, out _, out var text) ? text : line.Text;
        }
        else if (line.Kind is ChatKind.Transient or ChatKind.System)
        {
            _lastLine = line.Text;
        }

        return false; // an observer: the chat shows the same line
    }

    /// <inheritdoc/>
    internal override bool OnUseDone(in UseDone e)
    {
        if (_useDoneSeen)
        {
            return false;
        }

        _useDoneSeen = true;
        Resolve(Settle(e.WeenieError));
        return true;
    }

    private ActionOutcome Settle(uint code)
    {
        if (code != 0)
        {
            return new ActionOutcome(ActionOutcomeKind.ServerError, code, "the server refused the use (WeenieError 0x" + code.ToString("X4", CultureInfo.InvariantCulture) + (_error is null ? string.Empty : ": " + _error) + ")", ActionReasons.FromCode(code));
        }

        if (_error is not null)
        {
            return new ActionOutcome(ActionOutcomeKind.ServerError, _errorCode, "the server refused the use (" + _error + ")", ActionReasons.FromCode(_errorCode));
        }

        return new ActionOutcome(ActionOutcomeKind.Confirmed, 0, _lastLine is null ? "UseDone 0: the use ended" : "UseDone 0: " + _lastLine);
    }
}
