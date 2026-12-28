using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The supply lines of a ground as the character's role has a use for them (docs/hazzard.md, "What he carries"). A role that casts in the field takes the ground's own lists. One that casts its own buffs alone takes the components those
/// buffs burn, at the buff plan's count (<see cref="ComponentNeeds.KeepOf"/>), the buff bot's fee from its level on, and its own kits and drinks (<see cref="RemedyLines"/>).
/// </summary>
public static class SupplyLines
{
    /// <summary>The lines bought in the home town.</summary>
    public static IReadOnlyList<StockLine> Home(GameState state, HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ground);
        return state.Policy.Role.CastsInTheField
            ? ground.Supplies.Stock
            : [.. ground.Supplies.Stock.Select(l => KeepOf(state, ground, l.Wcid, l.Keep) is var keep && keep == l.Keep ? l : l with { Keep = keep, TripUnder = 0, StopUnder = 0 }).Where(l => l.Keep > 0), .. RemedyLines.Of(state, ground)?.Lines ?? []];
    }

    /// <summary>The lines bought in another town on the way out. A component of his own buffs calls no stop there: it rides along with the fee.</summary>
    public static IReadOnlyList<TownStockLine> Town(GameState state, HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ground);
        return state.Policy.Role.CastsInTheField
            ? ground.TownStock
            : [.. ground.TownStock.Select(l => KeepOf(state, ground, l.Wcid, l.Keep) is var keep && keep == l.Keep ? l : l with { Keep = keep, TripUnder = 0 }).Where(l => l.Keep > 0)];
    }

    /// <summary>True when a line of either list buys <paramref name="wcid"/>, so that a sale of it would loop with the buy.</summary>
    public static bool Buys(GameState state, HuntingGround ground, uint wcid) => Home(state, ground).Any(l => l.Wcid == wcid) || Town(state, ground).Any(l => l.Wcid == wcid);

    /// <summary>The keep of a ground's line for a role that casts its own buffs alone: 0 for what they do not burn, and for the mana potion he has no use for.</summary>
    private static int KeepOf(GameState state, HuntingGround ground, uint wcid, int keep) =>
        LogisticsCounters.IsNotCast(wcid, state.Policy.Role, state.Self.Qualities.Level) ? (TripDesk.For(state).Standing(ground)?.Needs ?? ComponentNeeds.Shared).KeepOf(wcid)
            : wcid == ManaPotionRule.Wcid && !ManaPotionRule.Carries(state) ? 0 : keep;
}
