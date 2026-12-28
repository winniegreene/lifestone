namespace Lifestone.Client.Session.Vitals;

/// <summary>Whether a fighter's stamina lasts (<see cref="StaminaNeed.Decide"/>).</summary>
public enum StaminaCall
{
    /// <summary>It pays for the next swing and has some left, or it lasts until the creature falls, or nothing of it is missing.</summary>
    Enough,

    /// <summary>The next swing leaves none.</summary>
    Spent,
}

/// <summary>What <see cref="StaminaNeed.Decide"/> reads.</summary>
/// <param name="Stamina">His stamina now.</param>
/// <param name="StaminaMax">The most he can have.</param>
/// <param name="SwingCost">What a swing takes of it.</param>
/// <param name="SwingSeconds">The seconds of a swing.</param>
/// <param name="Swings">The mean swings until the creature falls, or NaN when that is not known.</param>
/// <param name="TakenPerSecond">What the attacks on him take of it a second (<see cref="SwingDefence.StaminaTaken"/>).</param>
/// <param name="GiftSeconds">The seconds until the drink or the kit he would use gives some back.</param>
public readonly record struct StaminaNeedInput(uint Stamina, uint StaminaMax, double SwingCost, double SwingSeconds, double Swings, double TakenPerSecond, double GiftSeconds);

/// <summary>
/// When a fighter restores his stamina in a fight. Without stamina ACE reads his power bar and his melee defence as 0 (<c>Player.PowerLevel</c>, <c>Creature.GetEffectiveDefenseSkill</c> @95ef426d), so
/// he restores it before it is gone. See docs/hazzard.md, "How he stays alive".
/// </summary>
public static class StaminaNeed
{
    /// <summary>Whether to restore it now.</summary>
    /// <param name="i">The state.</param>
    public static StaminaCall Decide(in StaminaNeedInput i)
    {
        if (i.Stamina >= i.StaminaMax)
        {
            return StaminaCall.Enough;
        }

        var finishes = i.Stamina > i.Swings * (i.SwingCost + (i.TakenPerSecond * i.SwingSeconds)); // false while the swings are not known
        return !finishes && i.Stamina <= i.SwingCost + (i.TakenPerSecond * (i.SwingSeconds + i.GiftSeconds)) ? StaminaCall.Spent : StaminaCall.Enough;
    }
}
