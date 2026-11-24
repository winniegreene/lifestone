using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-pick-priced</c>, <c>docs/session.md</c> section 163): the way out's price of the move the picker chose. The fight's gate (<c>FightScenario.WayOutHoldsBolt</c>) prices the bolt in hand before the picker; a
/// dearer move the picker then chooses in the bolt's place (F9's war option, Drain Health Other VI or VII as an attack, the opener's debuff) is asked here at its own ceiling, as a cast in the bolt's place
/// (<see cref="WayOutSpendKind.Bolt"/>), and a refused one is taken out of the snapshot so the picker decides again without it.
/// </summary>
public static class PickPrice
{
    /// <summary>The way out's answer to a cast in the bolt's place of up to <paramref name="cost"/> mana (<see cref="ManaWayOut.Spend"/>): the kill of the last attacker and a fight with no attacker on her go whatever they leave, as for the bolt.</summary>
    /// <param name="mana">The mana held.</param>
    /// <param name="cost">The most the cast costs (its base mana: Mana Conversion only lowers it).</param>
    /// <param name="line">The way out's line.</param>
    /// <param name="attackers">An attacker is on her.</param>
    /// <param name="killOfLast">The bolt's gate read the cast as the kill of the last attacker.</param>
    public static WayOutAnswer Answer(uint mana, uint cost, in WayOutLine line, bool attackers, bool killOfLast) =>
        ManaWayOut.Spend(new WayOutSpend(WayOutSpendKind.Bolt, mana, cost, line, attackers, attackers && killOfLast));

    /// <summary>
    /// Takes <paramref name="pick"/> out of <paramref name="s"/>, so the picker's next decision is made without it: F9's war option, or the drain as an attack at the pick's level (VII, then VI). False when the pick is no move
    /// this takes out (the bolt in hand, which its own gate priced; a debuff, which the opener prices where its level is chosen) or it is out already: the caller then stops deciding again.
    /// </summary>
    /// <param name="s">The snapshot the picker decides on.</param>
    /// <param name="pick">The refused pick.</param>
    public static bool TakeOut(ref FightSnapshot s, in FightPick pick)
    {
        switch (pick.Kind)
        {
            case FightMoveKind.War when s.WarName is not null:
                s.WarName = null;
                return true;

            case FightMoveKind.DrainHealth when pick.Level >= 7 && s.DrainVII:
                s.DrainVII = false;
                return true;

            case FightMoveKind.DrainHealth when pick.Level < 7 && s.DrainVI:
                s.DrainVI = false;
                return true;

            default:
                return false;
        }
    }
}
