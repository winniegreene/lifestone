namespace Lifestone.Client.Session.Vitals;

/// <summary>Which drink a wait is for (<see cref="DrinkWaits.Seconds"/>).</summary>
public enum DrinkWait
{
    /// <summary>The fight's emergency health drink.</summary>
    Emergency,

    /// <summary>A health drink on the move, before the next may be sent.</summary>
    OnTheMove,

    /// <summary>A mana drink's answer and the mana's rise: a fight-back's, a quest step's and the one before a recall.</summary>
    ManaAnswer,

    /// <summary>The mana dance's potion.</summary>
    ManaDance,
}

/// <summary>
/// How long she waits for a drink to land, and how many mana drinks a stand may take. A drink from the magic stance ends 2.5 s after its send, 3.5 s behind a cast (ACE holds the body busy until the motion ends, live log);
/// each wait is Lifestone's own bound over that. It is here, beside the drinks (<see cref="ManaDrinks"/>, <see cref="HealthDrinks"/>), because health and mana drinks share it.
/// </summary>
public static class DrinkWaits
{
    /// <summary>The mana drinks one fight-back, one quest step's kill or defence, or one way out before a recall may take (each is checked by the next read of the mana).</summary>
    public const int ManaDrinksBound = 8;

    /// <summary>The seconds the wait for <paramref name="kind"/> lasts.</summary>
    /// <param name="kind">Which drink.</param>
    public static double Seconds(DrinkWait kind) => kind switch
    {
        DrinkWait.Emergency => 4,
        DrinkWait.OnTheMove => 5,
        DrinkWait.ManaAnswer => 6,
        DrinkWait.ManaDance => 10,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "a drink with no wait named"),
    };
}
