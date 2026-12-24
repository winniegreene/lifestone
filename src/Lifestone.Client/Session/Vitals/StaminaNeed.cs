namespace Lifestone.Client.Session.Vitals;

/// <summary>Whether a fighter's stamina lasts (<see cref="StaminaNeed.Decide"/>).</summary>
public enum StaminaCall
{
    /// <summary>It lasts until the creature falls, or nothing is missing, or what is held would be half wasted.</summary>
    Enough,

    /// <summary>The swings it pays for do not finish the creature, and what is held fits whole.</summary>
    Short,

    /// <summary>The next swing leaves none.</summary>
    Spent,
}

/// <summary>What <see cref="StaminaNeed.Decide"/> reads.</summary>
/// <param name="Stamina">His stamina now.</param>
/// <param name="StaminaMax">The most he can have.</param>
/// <param name="SwingCost">What a swing takes of it.</param>
/// <param name="SwingSeconds">The seconds of a swing.</param>
/// <param name="Swings">The mean swings until the creature falls, or NaN when that is not known.</param>
/// <param name="AttacksPerSecond">The attacks on him a second, hits and evades: each takes one point.</param>
/// <param name="Gift">What the drink or the kit he would use gives back.</param>
/// <param name="GiftSeconds">The seconds until it does.</param>
public readonly record struct StaminaNeedInput(uint Stamina, uint StaminaMax, double SwingCost, double SwingSeconds, double Swings, double AttacksPerSecond, double Gift, double GiftSeconds);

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

        var finishes = i.Stamina > i.Swings * (i.SwingCost + (i.AttacksPerSecond * i.SwingSeconds)); // false while the swings are not known
        if (finishes)
        {
            return StaminaCall.Enough;
        }

        if (i.Stamina <= i.SwingCost + (i.AttacksPerSecond * (i.SwingSeconds + i.GiftSeconds)))
        {
            return StaminaCall.Spent;
        }

        return !double.IsNaN(i.Swings) && i.StaminaMax - i.Stamina >= i.Gift ? StaminaCall.Short : StaminaCall.Enough;
    }
}
