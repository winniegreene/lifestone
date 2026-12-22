using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>One fresh target, with the same attack pricing and spell levels as a planned fight.</summary>
internal readonly record struct ForecastAttack(Func<uint, SpellInfo?> Spell, Func<uint, bool> Knows,
    DebuffRows Rows, double Chance, int Cap) : CombatAttack.IBook
{
    internal uint LifeInitPlusRanks { get; init; }
    internal Func<SpellInfo, string?>? ShortOf { get; init; }
    internal double BoltCycle { get; init; } = double.NaN;
    internal double OpenerCycle { get; init; } = double.NaN;

    // The simulator has a transfer reserve and a changing mana bar. The planner starts at full bars.
    internal Func<SpellInfo, uint>? Floor { get; init; }

    public SpellInfo? Available(uint id, uint mana) =>
        Knows(id) && Spell(id) is { } spell && mana >= (Floor?.Invoke(spell) ?? GearCasts.ManaCeiling(spell, 0))
        && ShortOf?.Invoke(spell) is null ? spell : null;

    internal static double Rating(CasterWar? caster, uint wcid, string element, double fallback) =>
        caster is null || element == BoltElement.Unknown ? fallback : WarBoltPick.BoltFactor(caster, wcid, element);
}
