using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Vitals;

/// <summary>One question to <see cref="VitalsPolicy.DanceRevitalize"/>: whether the dance casts Revitalize Self now, and at which level.</summary>
/// <param name="Mana">The mana held.</param>
/// <param name="Reserve">The mana kept in hand after it (the next bolt's, the next buff line's, or a press's try floor).</param>
/// <param name="Stamina">The stamina held.</param>
/// <param name="StaminaMax">The stamina's maximum.</param>
/// <param name="StaminaFloor">D88's stamina floor (<see cref="ManaOrder.StaminaFloorOf"/>; 0: none): under it the next press needs the stamina now.</param>
/// <param name="Needed">True when the asker's step needs her stamina back now whatever she is missing (the mana order's rest step: Revitalize Self comes before any rest).</param>
public readonly record struct RevitalizeAsk(uint Mana, uint Reserve, uint Stamina, uint StaminaMax, uint StaminaFloor = 0, bool Needed = false);

public static partial class VitalsPolicy
{
    /// <summary>
    /// The one answer to "Revitalize Self now, and at which level" for every dance: the fight's hook before a bolt, its mana order, its stamina step, the rest point, the vitals policy, the buff pass and the rating
    /// (docs/autopilot-rules.md, "Her mana dance in a fight is Revitalize Self, then Stamina to Mana Self"; docs/session.md section 121). The best level is the highest of <paramref name="levels"/> (lowest first) whose
    /// base mana the mana pays with the reserve in hand and whose top roll (its boost row's <see cref="BoostRow.Max"/>) fits her bar. It is cast when that top roll fits the stamina she is missing
    /// (<see cref="RefillFit.WholeRoll"/>), when the stamina is under D88's floor or the asker needs it now (<see cref="RefillFit.PressNeedsIt"/>); else it waits (-1, <see cref="RefillFit.Waits"/>). ACE cuts a boost at the
    /// vital's maximum and charges the whole cost (<c>HandleCastSpell_Boost</c>, <c>WorldObject_Magic.cs</c> 474 @95ef426d), so a roll that does not fit wastes the rest. A lower level that fits sooner is not taken: it restores
    /// fewer points a second and a mana point. When no payable level's top roll fits her bar, or a level has no boost row, the highest payable goes (<see cref="RefillFit.NoneFitsTheBar"/>). Allocation-free.
    /// </summary>
    /// <param name="levels">The levels the asker may cast, lowest first.</param>
    /// <param name="ask">The question.</param>
    /// <param name="fit">Why.</param>
    public static int DanceRevitalize(ReadOnlySpan<RevitalizeLevel> levels, in RevitalizeAsk ask, out RefillFit fit)
    {
        var highest = HighestPayable(levels, ask.Mana, ask.Reserve);
        if (highest < 0)
        {
            fit = RefillFit.None;
            return -1;
        }

        var best = -1;
        var top = 0;
        for (var i = highest; i >= 0; i--)
        {
            if (ask.Mana < levels[i].BaseMana + (ulong)ask.Reserve)
            {
                continue;
            }

            if (BuffStatMods.BoostOf(levels[i].SpellId) is not { } row)
            {
                fit = RefillFit.NoneFitsTheBar;
                return highest;
            }

            if (row.Max <= ask.StaminaMax)
            {
                (best, top) = (i, row.Max);
                break;
            }
        }

        if (best < 0)
        {
            fit = RefillFit.NoneFitsTheBar;
            return highest;
        }

        var missing = ask.StaminaMax > ask.Stamina ? ask.StaminaMax - ask.Stamina : 0;
        if (top <= missing)
        {
            fit = RefillFit.WholeRoll;
            return best;
        }

        if (ask.Needed || (ask.StaminaFloor > 0 && ask.Stamina < ask.StaminaFloor))
        {
            fit = RefillFit.PressNeedsIt;
            return best;
        }

        fit = RefillFit.Waits;
        return -1;
    }

    /// <summary>The highest of <paramref name="levels"/> (lowest first) whose base mana <paramref name="mana"/> pays with <paramref name="reserve"/> still in hand; -1 when none.</summary>
    private static int HighestPayable(ReadOnlySpan<RevitalizeLevel> levels, uint mana, uint reserve)
    {
        for (var i = levels.Length - 1; i >= 0; i--)
        {
            if (mana >= levels[i].BaseMana + (ulong)reserve)
            {
                return i;
            }
        }

        return -1;
    }
}
