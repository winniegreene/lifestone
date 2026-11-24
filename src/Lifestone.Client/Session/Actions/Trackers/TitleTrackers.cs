using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// <see cref="IActionApi.SetDisplayTitle"/> (retail-gap S15): GameAction 0x002C SetDisplayCharacterTitle {u32 title}, as retail's <c>CM_Social::Event_SetDisplayCharacterTitle</c>
/// (11.6096 0x006A6680) sends it from the titles tab's button (<c>gmCharacterTitleUI::ListenToElementMessage</c>, 0x0049A9B0). ACE's <c>Player.HandleActionSetTitle</c> calls
/// <c>AddTitle(title, true)</c>, which answers GameEvent 0x002B (title, 1) for a held title that is not the display title (@95ef426d <c>WorldObjects/Player_Character.cs</c> 326-370),
/// so the action is <see cref="ActionOutcomeKind.Confirmed"/> when <see cref="GameState.Titles"/> rose and shows the title as the display title; <see cref="ActionPolicyTitles.SetDisplaySeconds"/> s.
/// <para>Refused at once outside the world, for title 0, before the title table arrived, for the display title already (retail's button is ghosted; ACE answers nothing) and for a title the
/// table does not hold: ACE's <c>AddTitle</c> GRANTS any defined title it is named (a cheat), and retail's list holds only the table's titles, so it is never sent. Lane Query.</para>
/// </summary>
internal sealed class SetDisplayTitleTracker(ActionHandle handle, uint titleId) : ActionTracker(handle, ActionLane.Query, ActionPolicyTitles.SetDisplaySeconds)
{
    private long _revisionAtSend = -1;

    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x002C SetDisplayCharacterTitle title=" + titleId;

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api)
    {
        if (WorldTrackers.NotInWorld(api) is { } notInWorld)
        {
            return notInWorld;
        }

        if (titleId == 0)
        {
            return "title 0 is no title (retail's list draws no row for it)";
        }

        var titles = api.State.Titles;
        if (!titles.IsKnown)
        {
            return "no CharacterTitle 0x0029 yet: the player's titles are not known";
        }

        if (!titles.Holds(titleId))
        {
            return "the player holds no title " + titleId + " (retail's list holds only the table's titles; ACE would grant it: Player_Character.cs AddTitle 326-358)";
        }

        return titles.DisplayTitle == titleId ? "title " + titleId + " is the display title already (retail's button is ghosted; ACE answers nothing)" : null;
    }

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _revisionAtSend = api.State.Titles.Revision;
        session!.SendSetDisplayCharacterTitle(titleId);
        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        var titles = api.State.Titles;
        if (_revisionAtSend >= 0 && Resolution is null && titles.Revision > _revisionAtSend && titles.DisplayTitle == titleId)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "title " + titleId + " is the display title"));
        }
    }
}

/// <summary>The title action's timeout (a Lifestone choice under owner decision D49: retail has no equivalent).</summary>
internal static class ActionPolicyTitles
{
    /// <summary>A set: ACE answers inside the same action with one GameEvent 0x002B, so a short wait suffices (the contract abandon's 5 s).</summary>
    internal const double SetDisplaySeconds = 5;
}
