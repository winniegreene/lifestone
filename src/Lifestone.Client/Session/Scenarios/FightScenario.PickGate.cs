using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Scenarios;

public sealed partial class FightScenario
{
    /// <summary>
    /// The picker's choice once D92's preference is applied (M5 7 F21, the owner): a drain as an attack is cast only when it would help more than Heal Self (<see cref="DrainAttackBeatsHealSelf"/>); the drain the model scores under
    /// it is never cast, so the picker decides again without that level.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="guid">The target.</param>
    /// <param name="pick">The picker's choice.</param>
    private FightPick DrainJudgedPick(IGameSessionView session, double clock, uint guid, FightPick pick)
    {
        while (pick.Kind == FightMoveKind.DrainHealth && !DrainAttackBeatsHealSelf(session, guid, pick.Level))
        {
            _snap.OfferDrain(pick.Level, false);
            pick = Picker.Decide(in _snap, clock);
        }

        return pick;
    }

    /// <summary>The spell of Drain Health Other as an attack at <paramref name="level"/>.</summary>
    private static uint DrainAttackSpellId(int level) => DrainPicker.Ids[level - 1];
}
