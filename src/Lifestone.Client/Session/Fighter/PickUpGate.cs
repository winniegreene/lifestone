using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Fighter;

/// <summary>
/// M6 sprint (<c>m6-loot-close-after-pickup</c>; run 12, <c>cache/m6/sprint/run12/step3-levelup.log</c>, 2026-11-21 UTC): the one read every closer of a ground container makes before its close: is a pick-up of an item the container
/// shows still unanswered? At 20:06:15.333 the fight sent pick-up #5358 (the Lightning K'nath Essence 0x8000CD00); an Armored Tusker's swing put the corpse off at 15.982 and its close #5359 was confirmed at 16.013; ACE then answered
/// the pick-up "Source item not found!" at 16.814 (on screen), because it looks the item up again in the container she views when the pick-up's chain runs (<see cref="IActionApi.PickUpUnanswered"/>). No retail player saw that
/// message. Run 4 met it on a trip's stop and run 12 met it again at 20:58:24 to 20:58:29 (the Fire Opal 0x8000DDA1, close #8078 before the pick-up's answer).
/// </summary>
/// <remarks>
/// The rule: a close of a ground container waits while a pick-up of one of its items is unanswered, bounded by <see cref="CorpseLooter.DrainSeconds"/> (a little over the pick-up's own 25 s timeout, so the wait always ends). ACE holds
/// her busy for the whole chain anyway (<c>Player.IsBusy</c>, Player_Inventory.cs 759-782 and 806-816 @95ef426d: a cast, a drink or a Use sent inside it is answered "You're too busy!"), so the wait costs nothing ACE would give.
/// </remarks>
public static class PickUpGate
{
    // Both ground and quest loot can be interrupted. Withdraw only an unsent request.
    // A sent pickup still needs its container open until the server answers.
    internal static bool HoldClose(IGameSessionView session, uint corpse, CorpseLooter? looter, bool putOff, out uint item)
    {
        if (putOff && looter is { PickUpUnanswered: true })
        {
            looter.WithdrawQueued(session.Actions, "the corpse is put off and closed");
        }

        item = From(session.Actions, session.State, corpse);
        return item != 0 || looter is { PickUpUnanswered: true };
    }

    /// <summary>The item of a pick-up still unanswered whose item <paramref name="container"/>'s open view shows, or 0 (none, or the container is not the one she views). Allocates nothing.</summary>
    /// <param name="actions">The Action API (its lanes).</param>
    /// <param name="state">The read model (the view).</param>
    /// <param name="container">The ground container about to be closed.</param>
    public static uint From(IActionApi actions, GameState state, uint container)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(state);
        if (container == 0 || state.Containers.Viewed is not { } view || view.Guid != container)
        {
            return 0;
        }

        var item = actions.PickUpUnanswered;
        return item != 0 && view.Contains(item) ? item : 0;
    }
}
