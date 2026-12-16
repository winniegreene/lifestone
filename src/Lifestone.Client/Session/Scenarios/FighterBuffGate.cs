using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// The vitals a fighter's buff pass needs, in one place. Two checks stand, one after the other: the journey's buff station will not start under <see cref="FighterBuffManaPercent"/> of mana (it restores first, through the journey's
/// keeper), and the buff scenario's own precondition (<see cref="Pass"/>) restores stamina and mana in peace before the caster swap. Under a journey the station's mana share is met when the scenario begins, so the scenario's mana floor
/// binds only for a run with no station: the headless fighter buff. The figures are Lifestone's own, not retail's.
/// </summary>
public static class FighterBuffGate
{
    /// <summary>The least mana share a fighter's buff station starts with (its pass casts 12 lines).</summary>
    public const double FighterBuffManaPercent = 50;

    /// <summary>The least stamina share a fighter's pass starts with: its Stamina to Mana Self draws on the stamina.</summary>
    public const int PreconditionStaminaPercent = 80;

    /// <summary>The least mana share the scenario's precondition restores before the swap.</summary>
    public const int PreconditionManaPercent = 30;

    /// <summary>What the scenario's precondition restores in peace before a fighter's pass.</summary>
    public static VitalsNeeds Pass { get; } = new(MinStaminaPercent: PreconditionStaminaPercent, MinManaPercent: PreconditionManaPercent);
}
