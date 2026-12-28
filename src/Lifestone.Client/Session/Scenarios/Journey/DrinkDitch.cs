using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M6 sprint (<c>m6-drinks-ditched</c>; <see cref="StaminaDance"/>; the ruling of 2026-11-14, by the owner: while the stamina dance covers her mana no potion is bought or kept, and those held are sold): the one read of that rule. Every part
/// that buys a drink, detours for one or calls a trip for one asks it, on her live state. Before it, two parts read other things: the rung change's town stock bought the tinctures back to their trip lines on every way out after the
/// visit's budget had sold them (run 11, 2026-11-21 14:46:20 and 15:42:10 UTC; run 6, 33 detours to Dryreach, 1,666 s), and the logistics counters read the resupply's memory of the dance, which is empty in a new session until a
/// resupply runs, so the start audit called a trip for a Mana Potion line (run 8, 2026-11-20 18:34:30 UTC). docs/session.md section 143.
/// <para><b>The rule</b> (<see cref="Now"/>): <see cref="StaminaDance.Covers"/> on her live state, with the SpellTable the caller holds, else the session's (<see cref="SaleDesk.Spells"/>, which the job states at its first step). No
/// copy of the answer is kept for a decision: <see cref="PackRoomMemory.DrinksDitched"/> is the resupply's last reading, for its own log. When the dance stops covering her (a lower level, a skill lost, a level the pack no longer pays, a
/// new character) the next read says so, and the drink lines stand as the profile has them.</para>
/// <para><b>The wares</b> (<see cref="IsDrink"/>): every drink she uses (<see cref="PackBudgetRule.DrinkBurdens"/>): the lines the counters suspend, the town stock does not buy and the budget sells.</para>
/// </summary>
internal static class DrinkDitch
{
    /// <summary>The rule's tag in the log.</summary>
    public const string Tag = "m6-drinks-ditched";

    /// <summary>The reading for a role that casts nothing in the field.</summary>
    public const string NoDance = "this character casts nothing in the field, so no dance covers its mana (" + Tag + ")";

    /// <summary>The words when no SpellTable is stated: the dance cannot be read, so nothing is ditched.</summary>
    public const string NotStated = "the SpellTable is not stated this session (no job or station has stated it): the dance is not read, so the drinks stay (" + Tag + ")";

    /// <summary>True while the stamina dance covers her mana (see the class); <paramref name="why"/> says it with its numbers, either way.</summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="spells">The SpellTable the caller holds; null or empty: the session's (<see cref="SaleDesk.Spells"/>).</param>
    /// <param name="why">The reading, in words.</param>
    public static bool Now(GameState state, IReadOnlyDictionary<uint, SpellInfo>? spells, out string why)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!state.Policy.Role.CastsInTheField)
        {
            why = NoDance;
            return false;
        }

        var table = TableOf(state, spells);
        if (table.Count == 0)
        {
            why = NotStated;
            return false;
        }

        return StaminaDance.Covers(state, table, out why);
    }

    /// <summary>The SpellTable the rule reads: the caller's when it holds one, else the session's (empty when none is stated).</summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="spells">The caller's SpellTable, or null.</param>
    public static IReadOnlyDictionary<uint, SpellInfo> TableOf(GameState state, IReadOnlyDictionary<uint, SpellInfo>? spells) => spells is { Count: > 0 } ? spells : SaleDesk.For(state).Spells;

    /// <summary>True for a ware the rule ditches: a drink she uses.</summary>
    /// <param name="wcid">The weenie class id.</param>
    public static bool IsDrink(uint wcid) => PackBudgetRule.DrinkBurdens.ContainsKey(wcid);
}
