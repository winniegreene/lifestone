using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Scenarios;

public sealed partial class FightScenario
{
    /// <summary>
    /// The picker's choice once D92's preference is applied (M5 7 F21, the owner): a drain as an attack is cast only when it would help more than Heal Self (<see cref="DrainAttackBeatsHealSelf"/>); the drain the model scores under
    /// it is never cast, so the picker decides again without the drains.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="guid">The target.</param>
    /// <param name="pick">The picker's choice.</param>
    private FightPick DrainJudgedPick(IGameSessionView session, double clock, uint guid, FightPick pick)
    {
        if (pick.Kind != FightMoveKind.DrainHealth || DrainAttackBeatsHealSelf(session, guid, pick.Level))
        {
            return pick;
        }

        (_snap.DrainVI, _snap.DrainVII) = (false, false);
        return Picker.Decide(in _snap, clock);
    }

    /// <summary>The spell of Drain Health Other as an attack at <paramref name="level"/> (6 or 7); the picker offers the drain as an attack at VI and VII only, <see cref="FightPicker.Decide"/>).</summary>
    private static uint DrainAttackSpellId(int level) => level == 7 ? DrainPicker.LevelVII : DrainPicker.LevelVI;
}
