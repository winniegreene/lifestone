using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Session.Vitals;

/// <summary>
/// The one rule for Mana Potions (the owner, 2026-12-14; docs/autopilot-rules.md, the Mana Potions section). Its only numbers are two settings of her settings file, read from the state (<see cref="OwnerFigures.Potions"/>):
/// <c>potions_max_level</c> and <c>potions_to_carry</c>. Every path asks it: the supply line, the drink in place of a rest, the drinking, the way out, the sale, the kit audit, the shortcut bar and the HUD.
/// <para>At or under the max level she carries the count; over it she carries, buys, keeps and drinks no Mana Potion, a held one is sold, and the ground's own rest rule stands.</para>
/// </summary>
public static class ManaPotionRule
{
    /// <summary>The Mana Potion's weenie class id (ace_world <c>weenie</c> 379, <c>manapotion</c>).</summary>
    public const uint Wcid = FighterKit.ManaPotionWcid;

    /// <summary>The Mana Potion's name.</summary>
    public const string Name = "Mana Potion";

    /// <summary>True when a character of <paramref name="level"/> carries Mana Potions under <paramref name="figures"/>. An unread level (0) is under every level.</summary>
    /// <param name="level">Her level.</param>
    /// <param name="figures">The settings.</param>
    public static bool Carries(int level, PotionFigures figures) => level <= figures.MaxLevel;

    /// <summary>
    /// True when she carries Mana Potions now: by her level and the settings, or because her kit holds them at any level (a fighter's, <see cref="GameState.KitHoldsManaPotions"/>). A role that casts nothing in the field
    /// carries none (<see cref="Mage.CharacterRole.CastsInTheField"/>).
    /// </summary>
    /// <param name="state">The read model.</param>
    public static bool Carries(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.KitHoldsManaPotions || (state.Policy.Role.CastsInTheField && Carries(state.Self.Qualities.Level, state.OwnerFigures.Potions));
    }

    /// <summary>The count she carries now: <c>potions_to_carry</c> while she carries, else 0.</summary>
    /// <param name="state">The read model.</param>
    public static int ToCarry(GameState state) => Carries(state) ? Math.Max(0, state.OwnerFigures.Potions.ToCarry) : 0;

    /// <summary>The keep of the supply line: <c>potions_to_carry</c>, at least 1. The line is the same whatever her level; <see cref="ToCarry(GameState)"/> says whether it stands.</summary>
    /// <param name="state">The read model, or null for the file's defaults.</param>
    public static int KeepOf(GameState? state) => state is null ? PotionFigures.Defaults.ToCarry : Math.Max(1, state.OwnerFigures.Potions.ToCarry);

    /// <summary>The supply line a ground whose vendor sells the potion carries: keep <c>potions_to_carry</c>, no trip line and no stop line (running low neither calls a trip nor stops a fight; the visits she makes top it up).</summary>
    /// <param name="state">The read model, or null for the file's defaults.</param>
    public static StockLine LineFor(GameState? state) => new(Wcid, Name, KeepOf(state), 0, 0);

    /// <summary>The ground's stock with the rule's line appended when a vendor of the ground sells the potion and the stock holds no such line.</summary>
    /// <param name="stock">The profile's own stock lines.</param>
    /// <param name="sells">True when a vendor of the ground sells the Mana Potion.</param>
    public static IReadOnlyList<StockLine> WithLine(IReadOnlyList<StockLine> stock, bool sells)
    {
        ArgumentNullException.ThrowIfNull(stock);
        return !sells || stock.Any(l => l.Wcid == Wcid) ? stock : [.. stock, LineFor(null)];
    }
}
